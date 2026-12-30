#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Audio;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.Audio;
using Content.Shared.CCVar;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private const string HubItem = "TestSpaceBlockHubItem";
    private const string HubStack = "TestSpaceBlockHubStack";

    [TestPrototypes]
    private const string HubPrototypes = $"""
        - type: entity
          id: {HubItem}
          parent: BaseItem
          name: test part

        - type: stack
          id: TestSpaceBlockParts
          name: stack-steel
          spawn: {HubStack}
          maxCount: 7

        - type: entity
          id: {HubStack}
          parent: {HubItem}
          name: test parts
          components:
          - type: Appearance
          - type: Stack
            stackType: TestSpaceBlockParts
            count: 3

        - type: entity
          id: TestSpaceBlockBag
          parent: BaseStorageItem
          components:
          - type: Clothing
            slots: [back]
          - type: Storage
            maxItemSize: Normal
            grid: ["0,0,4,4"]

        - type: entity
          id: TestSpaceBlockFan
          components:
          - type: AmbientSound
            range: 3
            sound:
              collection: MetalThud
          - type: AmbientFade
            reduction: 8
            fadeSeconds: 8
            recoverySeconds: 4
        """;

    private SpaceBlockHubComponent ConfigureHub(EntityUid hub, int capacity, int points)
    {
        if (SEntMan.HasComponent<HubIncomeComponent>(hub))
            SEntMan.RemoveComponent<HubIncomeComponent>(hub);
        var stock = SComp<SpaceBlockHubComponent>(hub);
        stock.Capacity = capacity;
        stock.Products = [];
        Server.System<SpaceBlockHubSystem>().SetPoints((hub, stock), points);
        return stock;
    }

    [Test]
    public async Task HubAcceptsOnlyWholeAffordableUnitsFromTeammates()
    {
        var ticker = Server.System<ServerGameTicker>();
        var hands = Server.System<SharedHandsSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        var transform = Server.System<SharedTransformSystem>();
        await Server.AddDummySession();
        await RunUntilSynced();
        EntityUid hub = default;
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var home = Match.Base(Local.Team);
            hub = home.Hub;
            var stock = ConfigureHub(hub, 19, 4);
            var user = Local.Body!.Value;
            var enemy = Enemy.Body!.Value;
            transform.SetCoordinates(user, new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX));
            transform.SetCoordinates(enemy, new EntityCoordinates(home.Grid, home.HubPosition - Vector2.UnitX));

            EntityUid Hold(EntityUid body, string id)
            {
                var item = SSpawnAtPosition(id, SComp<TransformComponent>(body).Coordinates);
                Assert.That(hands.TryPickup(body, item), Is.True);
                return item;
            }

            void Use(EntityUid body, EntityUid item) =>
                interaction.InteractUsing(body, item, hub, SComp<TransformComponent>(hub).Coordinates);

            var other = Hold(enemy, HubStack);
            SEntMan.AddComponent(other, new HubPointValueComponent { Points = 7 });
            Use(enemy, other);
            Assert.That(stock.Points, Is.EqualTo(4));
            Assert.That(SComp<StackComponent>(other).Count, Is.EqualTo(3));

            var parts = Hold(user, HubStack);
            SEntMan.AddComponent(parts, new HubPointValueComponent { Points = 7 });
            Use(user, parts);
            Assert.That(stock.Points, Is.EqualTo(18));
            Assert.That(SComp<StackComponent>(parts).Count, Is.EqualTo(1));
            Use(user, parts);
            Assert.That(stock.Points, Is.EqualTo(18));
            Assert.That(SComp<StackComponent>(parts).Count, Is.EqualTo(1));

            SEntMan.DeleteEntity(parts);
            Server.System<SpaceBlockHubSystem>().SetPoints((hub, stock), 4);
            var item = Hold(user, HubItem);
            Use(user, item);
            Assert.That(stock.Points, Is.EqualTo(4));
            Assert.That(SEntMan.IsQueuedForDeletion(item), Is.False);
            SEntMan.AddComponent(item, new HubPointValueComponent { Points = 5 });
            Use(user, item);
            Assert.That(stock.Points, Is.EqualTo(9));
            Assert.That(SEntMan.IsQueuedForDeletion(item), Is.True);
            Use(user, item);
            Assert.That(stock.Points, Is.EqualTo(9));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(SComp<SpaceBlockHubComponent>(hub).Points, Is.EqualTo(9)));
    }

    [Test]
    public async Task TeamFabrication()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        var ui = Server.System<SharedUserInterfaceSystem>();
        var hands = Server.System<SharedHandsSystem>();
        var hubs = Server.System<SpaceBlockHubSystem>();
        var key = SpaceBlockHubUiKey.Key;
        await Server.WaitPost(() => Server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, true));
        await Server.AddDummySession();
        await RunUntilSynced();
        EntityUid hub = default, body = default, bag = default, enemy = default;
        SpaceBlockHubComponent stock = default!;
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            CheckArena();
            body = Local.Body!.Value;
            var home = Match.Base(Local.Team);
            hub = home.Hub;
            stock = ConfigureHub(hub, 34, 27);
            ConfigureHub(Match.Base(Enemy.Team).Hub, 28, 17);
            // Include bad entries after map init to exercise revalidation at purchase time.
            stock.Products =
            [
                new() { Item = HubStack, Cost = 5 },
                new() { Item = HubStack, Count = 1, Cost = 2 },
                new() { Item = HubStack, Count = 5, Cost = 8 },
                new() { Item = HubItem, Cost = 7 },
                new() { Item = HubStack, Count = 0, Cost = 2 },
                new() { Item = HubStack, Count = -1, Cost = 2 },
                new() { Item = HubStack, Count = 8, Cost = 2 },
                new() { Item = HubItem, Count = 1, Cost = 2 },
                new() { Item = HubItem, Cost = 0 },
                new() { Item = HubItem, Cost = -1 },
                new() { Item = HubItem, Cost = 28 },
            ];
            enemy = Enemy.Body!.Value;
            transform.SetCoordinates(enemy, new EntityCoordinates(home.Grid, home.HubPosition - Vector2.UnitX));
            interaction.InteractHand(enemy, hub);
            Assert.That(ui.IsUiOpen(hub, key, enemy), Is.False);
            transform.SetCoordinates(body, new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX));
            interaction.InteractHand(body, hub);
            Assert.That(ui.IsUiOpen(hub, key, body), Is.True);
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var other = ToClientUid(enemy);
            Assert.That(CEntMan.HasComponent<SpaceBlockPlayerComponent>(other), Is.True);
            Assert.That(CEntMan.HasComponent<SpaceBlockStatusComponent>(other), Is.False);
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetUiState<SpaceBlockStock>(ToClientUid(hub), key, out var state), Is.True);
            Assert.That(state!.Points, Is.EqualTo(27));
            Assert.That(state.SecondsPerPoint, Is.Null);
        });

        async Task Order(int index)
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetOpenUi(ToClientUid(hub), key, out var menu), Is.True);
                menu!.SendMessage(new SpaceBlockOrder(index));
            });
            await RunTicksSync(5);
        }

        foreach (var invalid in new[] { -1, 4, 5, 6, 7, 8, 9, 10, 11 })
        {
            await Order(invalid);
            await Server.WaitAssertion(() =>
            {
                Assert.That(stock.Points, Is.EqualTo(27), $"Order {invalid}");
                Assert.That(hands.EnumerateHeld(body), Is.Empty, $"Order {invalid}");
            });
        }

        await Order(0);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stock.Points, Is.EqualTo(22));
            Assert.That(SComp<SpaceBlockHubComponent>(Match.Base(Enemy.Team).Hub).Points, Is.EqualTo(17));
            Assert.That(SComp<StackComponent>(hands.GetActiveItem(body)!.Value).Count, Is.EqualTo(3));
        });
        await Order(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stock.Points, Is.EqualTo(20));
            Assert.That(SComp<StackComponent>(hands.GetActiveItem(body)!.Value).Count, Is.EqualTo(4));
            var position = SComp<TransformComponent>(body).Coordinates;
            Assert.That(hands.TryPickupAnyHand(body, SSpawnAtPosition(HubItem, position)), Is.True);
            var inventory = Server.System<InventorySystem>();
            if (inventory.TryGetSlotEntity(body, "back", out var worn))
                SEntMan.DeleteEntity(worn.Value);
            bag = SSpawnAtPosition("TestSpaceBlockBag", position);
            Assert.That(inventory.TryEquip(body, bag, "back", force: true), Is.True);
        });
        int Stored() => SComp<StackComponent>(SComp<StorageComponent>(bag).Container.ContainedEntities.Single()).Count;
        await Order(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stock.Points, Is.EqualTo(12));
            var held = hands.GetActiveItem(body)!.Value;
            Assert.That(SComp<StackComponent>(held).Count, Is.EqualTo(7));
            Assert.That(Stored(), Is.EqualTo(2));
            SEntMan.DeleteEntity(held);
        });
        await Order(0);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(), Is.EqualTo(5));
            Assert.That(stock.Points, Is.EqualTo(7));
            Assert.That(hands.GetActiveItem(body), Is.Null);
        });
        await Order(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stock.Points, Is.Zero);
            Assert.That(Prototype(hands.GetActiveItem(body)!.Value), Is.EqualTo(HubItem));
            hubs.SetRate((hub, stock), 2);
            SEntMan.AddComponent(hub, new HubIncomeComponent { Interval = TimeSpan.FromSeconds(8) });
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetUiState<SpaceBlockStock>(ToClientUid(hub), key, out var state), Is.True);
            Assert.That(state!.Points, Is.Zero);
            Assert.That(state.SecondsPerPoint, Is.EqualTo(4));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => hubs.SetPoints((hub, stock), -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => hubs.SetPoints((hub, stock), stock.Capacity + 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => hubs.SetRate((hub, stock), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => hubs.SetRate((hub, stock), double.NaN));
            Assert.That(stock.Points, Is.Zero);
            Assert.That(stock.Rate, Is.EqualTo(2));
            hubs.SetPoints((hub, stock), stock.Capacity - 1);
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetUiState<SpaceBlockStock>(ToClientUid(hub), key, out var state), Is.True);
            Assert.That(state!.Points, Is.EqualTo(33));
        });
        await Server.WaitPost(() => SComp<HubIncomeComponent>(hub).NextGrant = TimeSpan.Zero);
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stock.Points, Is.EqualTo(34));
            SComp<HubIncomeComponent>(hub).NextGrant = TimeSpan.Zero;
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(stock.Points, Is.EqualTo(34)));
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetUiState<SpaceBlockStock>(ToClientUid(hub), key, out var state), Is.True);
            Assert.That(state!.Points, Is.EqualTo(34));
        });
        await Server.WaitPost(() => SEntMan.RemoveComponent<HubIncomeComponent>(hub));
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetUiState<SpaceBlockStock>(ToClientUid(hub), key, out var state), Is.True);
            Assert.That(state!.SecondsPerPoint, Is.Null);
        });
    }

    [Test]
    public async Task HubHumFadesAndRecovers()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid source = default, body = default;
        EntityCoordinates near = default, away = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            var home = Match.Base(Local.Team);
            near = new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX);
            away = near.Offset(4 * Vector2.UnitX);
            source = SSpawnAtPosition("TestSpaceBlockFan", near);
            transform.SetCoordinates(body, near);
        });

        float Volume() => CEntMan.AllEntities<AudioComponent>()
            .Single(e => CComp<TransformComponent>(e.Owner).ParentUid == ToClientUid(source)).Comp.Params.Volume;

        await RunSeconds(0.5f);
        var initial = 0f;
        await Client.WaitAssertion(() => initial = Volume());
        await RunSeconds(4);
        await Client.WaitAssertion(() => Assert.That(Volume(), Is.EqualTo(initial - 4).Within(0.6)));
        await RunSeconds(5);
        var gain = Client.CfgMan.GetCVar(CCVars.AmbienceVolume);
        try
        {
            await Client.WaitAssertion(() =>
            {
                var quiet = Volume();
                Assert.That(quiet, Is.EqualTo(initial - 8).Within(0.6));
                Client.CfgMan.SetCVar(CCVars.AmbienceVolume, gain / 2);
                Assert.That(Volume(), Is.LessThan(quiet));
                Client.CfgMan.SetCVar(CCVars.AmbienceVolume, gain);
                Assert.That(Volume(), Is.EqualTo(quiet).Within(0.01));
            });
            await Server.WaitPost(() => transform.SetCoordinates(body, away));
            await RunSeconds(2);
            await Client.WaitAssertion(() =>
            {
                var local = ToClientUid(source);
                Assert.That(Client.System<AmbientSoundSystem>().IsActive((local, CComp<AmbientSoundComponent>(local))), Is.False);
            });
            await Server.WaitPost(() => transform.SetCoordinates(body, near));
            await RunSeconds(0.5f);
            await Client.WaitAssertion(() => Assert.That(Volume(), Is.EqualTo(initial - 4).Within(1)));
            await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.AmbienceVolume, 0f));
            await RunSeconds(5);
            await Client.WaitAssertion(() =>
            {
                Assert.That(float.IsNegativeInfinity(Volume()));
                Client.CfgMan.SetCVar(CCVars.AmbienceVolume, gain);
                Assert.That(Volume(), Is.EqualTo(initial).Within(0.6));
            });
        }
        finally
        {
            await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.AmbienceVolume, gain));
        }
    }

    [Test]
    public async Task IncomeInitializedAndRescaledDuringPause()
    {
        var ticker = Server.System<ServerGameTicker>();
        var metadata = Server.System<MetaDataSystem>();
        var hubs = Server.System<SpaceBlockHubSystem>();
        await Server.AddDummySession();
        await RunUntilSynced();
        EntityUid hub = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            hub = Match.Red.Hub;
            var stock = ConfigureHub(hub, 9, 2);
            hubs.SetRate((hub, stock), 1);
            metadata.SetEntityPaused(hub, true);
        });
        await RunSeconds(2);
        await Server.WaitPost(() => SEntMan.AddComponent(hub, new HubIncomeComponent { Interval = TimeSpan.FromSeconds(4) }));
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            hubs.SetRate((hub, SComp<SpaceBlockHubComponent>(hub)), 2);
            metadata.SetEntityPaused(hub, false);
            var remaining = SComp<HubIncomeComponent>(hub).NextGrant - SGameTiming.CurTime;
            Assert.That(remaining.TotalSeconds, Is.EqualTo(2).Within(0.1));
        });
    }

    [Test]
    public async Task DynamicUnderdogBonus()
    {
        var ticker = Server.System<ServerGameTicker>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var others = await Server.AddDummySessions(3);
        await RunUntilSynced();
        var leaving = others[0];
        SpaceBlockHubComponent small = default!, large = default!;
        HubIncomeComponent income = default!;
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Match.RosterGapCompensation = 0.8;
            Match.MaxRosterBonus = 0.6;
            Match.RespawnDelay = TimeSpan.FromSeconds(8);
            Match.ReconnectGrace = TimeSpan.FromSeconds(20);
            leaving = others.Single(session => Match.Members[session.UserId].Team == Local.Team);
            var home = Match.Base(Local.Team).Hub;
            small = ConfigureHub(home, 9, 2);
            large = ConfigureHub(Match.Base(Match.Members[others.First(s => s != leaving).UserId].Team).Hub, 9, 2);
            income = new HubIncomeComponent { Interval = TimeSpan.FromSeconds(4) };
            SEntMan.AddComponent(home, income);
            Assert.That(small.Rate, Is.EqualTo(1));
            SEntMan.DeleteEntity(Local.Body!.Value);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That((Local.RespawnAt - timing.CurTime)?.TotalSeconds, Is.EqualTo(7).Within(0.2));
            Assert.That((income.NextGrant - timing.CurTime).TotalSeconds, Is.EqualTo(3).Within(0.2));
        });
        await Server.RemoveDummySession(leaving);
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(small.Rate, Is.EqualTo(1.6));
            Assert.That(large.Rate, Is.EqualTo(1));
            Assert.That((Local.RespawnAt - timing.CurTime)?.TotalSeconds, Is.EqualTo(4.375).Within(0.2));
            Assert.That((income.NextGrant - timing.CurTime).TotalSeconds, Is.EqualTo(1.875).Within(0.2));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(small.Points, Is.EqualTo(3)));
        await Server.AddDummySession(leaving.Name);
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(small.Rate, Is.EqualTo(1));
            Assert.That((Local.RespawnAt - timing.CurTime)?.TotalSeconds, Is.EqualTo(3.8).Within(0.5));
            Assert.That((income.NextGrant - timing.CurTime).TotalSeconds, Is.EqualTo(3.8).Within(0.5));
        });
        await RunSeconds(4.2f);
        await Server.WaitAssertion(() => Assert.That(Local.Body, Is.Not.Null));
    }
}
