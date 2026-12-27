#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Movement.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.Moshpit.Server.SpaceBlock.SpaceBlockWreckField;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockWreckTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private EntityUid Player => Match.Members[Pair.Player!.UserId].Body!.Value;

    private void AssertGuardCount(UnvisitedWreck site)
    {
        var guards = SEntMan.AllEntities<WreckGuardComponent>().Count(e => e.Comp.Home.EntityId == site.Grid);
        Assert.That(guards, Is.EqualTo(Match.Wrecks[site.Site.Kind].Guards));
    }

    private async Task Start()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(36);
    }

    [Test]
    public async Task ConnectedLayouts()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            foreach (var kind in Enum.GetValues<WreckKind>())
            {
                var profile = Match.Wrecks[kind];
                Assert.That(profile.Cargo.Count(c => c.Item == "MoshpitWreckAirCanister"),
                    Is.EqualTo(kind is WreckKind.Drydock or WreckKind.Freighter ? 1 : 0));
                var items = profile.Cargo.Select(c => c.Item).Concat(profile.Extras).Concat(profile.Fixtures);
                Assert.That(items.Any(item => SProtoMan.Index(item).Components.ContainsKey("Jetpack")), Is.False);
                var layouts = new HashSet<string>();
                for (var seed = 0; seed < 100; seed++)
                {
                    var plan = new SpaceBlockWreckPlan(kind, profile, seed);
                    var cells = plan.Tiles.Select(t => t.Cell).ToHashSet();
                    layouts.Add(string.Join(" ", cells));
                    Assert.That(cells.Count, Is.EqualTo(plan.Tiles.Count));
                    Assert.That(plan.Contents.All(item => cells.Contains(item.Cell)), Is.True);
                    Assert.That(plan.Contents.All(item => item.Cell != SpaceBlockWreckPlan.Center), Is.True);
                    Assert.That(plan.Contents.Select(o => o.Cell), Is.Unique);
                    Assert.That(plan.Contents.Where(o => profile.Cargo.Any(c => c.Item == o.Item))
                        .All(o => Math.Abs(o.Cell.X - SpaceBlockWreckPlan.Center.X) == 1), Is.True);
                    Assert.That(profile.Cargo.All(cargo => plan.Contents.Any(o => o.Item == cargo.Item)), Is.True);
                    var pending = new Stack<Vector2i>();
                    pending.Push(SpaceBlockWreckPlan.Center);
                    while (pending.TryPop(out var cell))
                    {
                        if (!cells.Remove(cell))
                            continue;
                        pending.Push(cell + Vector2i.Up);
                        pending.Push(cell - Vector2i.Up);
                        pending.Push(cell + Vector2i.Right);
                        pending.Push(cell - Vector2i.Right);
                    }
                    Assert.That(cells, Is.Empty, $"Detached tiles in {kind} seed {seed}");
                }
                Assert.That(layouts.Count, Is.GreaterThan(80));
            }
        });
    }

    [Test]
    public async Task JetpackEnduranceAndWreckRefill()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        var inventory = Server.System<InventorySystem>();
        var jetpacks = Server.System<JetpackSystem>();
        var key = GasCanisterUiKey.Key;
        EntityUid pack = default, canister = default;
        float full = 0;
        await Server.WaitAssertion(() =>
        {
            var outer = Match.Field.Loaded.Values.Select(w => w.Grid).ToHashSet();
            var cans = SEntMan.AllEntities<GasCanisterComponent>()
                .Where(e => !outer.Contains(SComp<TransformComponent>(e.Owner).ParentUid)).ToArray();
            Assert.That(cans, Has.Length.EqualTo(2));
            canister = cans[0].Owner;
            transform.SetWorldPosition(Player, new Vector2(2800, 2800));
            pack = SSpawnAtPosition("MoshpitSpaceBlockJetpack", SComp<TransformComponent>(Player).Coordinates);
            Assert.That(inventory.TryEquip(Player, pack, "back"), Is.True);
            full = SComp<GasTankComponent>(pack).Air.TotalMoles;
            jetpacks.SetEnabled((pack, null), true);
        });
        await RunSeconds(80);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<ActiveJetpackComponent>(pack), Is.True));
        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<ActiveJetpackComponent>(pack), Is.False);
            Assert.That(SComp<GasTankComponent>(pack).Air.TotalMoles, Is.LessThan(0.01f));
            var position = SComp<TransformComponent>(canister).Coordinates;
            var spine = new Vector2(SpaceBlockWreckPlan.Center.X + 0.5f, position.Y);
            transform.SetCoordinates(Player, new EntityCoordinates(position.EntityId, spine));
            Assert.That(inventory.TryUnequip(Player, "back"), Is.True);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(Player, pack), Is.True);
            Assert.That(interaction.InteractUsing(Player, pack, canister, position), Is.True);
            Assert.That(SComp<GasCanisterComponent>(canister).GasTankSlot.Item, Is.EqualTo(pack));
            interaction.InteractHand(Player, canister);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetOpenUi(ToClientUid(canister), key, out var menu), Is.True);
            menu!.SendMessage(new GasCanisterChangeReleaseValveMessage(true));
        });
        await RunSeconds(2);
        await Client.WaitAssertion(() =>
        {
            var ui = Client.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<GasCanisterBoundUserInterfaceState>(ToClientUid(canister), key, out var state), Is.True);
            Assert.That(state!.TankPressure, Is.EqualTo(1000).Within(1));
            Assert.That(ui.TryGetOpenUi(ToClientUid(canister), key, out var menu), Is.True);
            menu!.SendMessage(new GasCanisterChangeReleaseValveMessage(false));
            menu.SendMessage(new GasCanisterHoldingTankEjectMessage());
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<GasCanisterComponent>(canister).GasTankSlot.Item, Is.Null);
            Assert.That(SComp<GasTankComponent>(pack).Air.TotalMoles, Is.EqualTo(full).Within(0.01f));
            transform.SetWorldPosition(Player, new Vector2(2800, 2800));
            jetpacks.SetEnabled((pack, null), true);
            Assert.That(SEntMan.HasComponent<JetpackUserComponent>(Player), Is.True);
        });
    }

    [Test]
    public async Task ExploreAndReturn()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        var original = Vector2.Zero;
        UnvisitedWreck[] first = [];
        await Server.WaitAssertion(() =>
        {
            original = transform.GetWorldPosition(Player);
            first = Match.Field.Loaded.Values.OrderByDescending(w => Match.Wrecks[w.Site.Kind].Guards).ToArray();
            Assert.That(first.Length, Is.GreaterThanOrEqualTo(2));
            // Remove an item at range, without triggering a visit in person.
            SEntMan.DeleteEntity(first[0].Objects[0].Uid);
            transform.SetWorldPosition(Player, new Vector2(2200, -1800));
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            var field = Match.Field;
            Assert.That(SEntMan.Deleted(first[0].Grid), Is.False);
            Assert.That(field.Visited, Does.Contain(first[0].Site.Sector));
            AssertGuardCount(first[0]);
            foreach (var wreck in first.Skip(1))
            {
                Assert.That(SEntMan.Deleted(wreck.Grid), Is.True, $"Leaked {wreck.Site.Kind} at {wreck.Site.Position}");
                Assert.That(wreck.Objects.All(o => SEntMan.Deleted(o.Uid)), Is.True);
            }
            Assert.That(field.Loaded.Count, Is.GreaterThan(4));
            Assert.That(field.Loaded.Values.All(w => w.Site.Sector.X > 0 && w.Site.Sector.Y < 0), Is.True);
            transform.SetWorldPosition(Player, original);
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            var field = Match.Field;
            Assert.That(field.Loaded.ContainsKey(first[0].Site.Sector), Is.False);
            Assert.That(field.Visited.Count, Is.EqualTo(1));
            foreach (var wreck in first.Skip(1))
            {
                var rebuilt = field.Loaded[wreck.Site.Sector];
                Assert.That(rebuilt.Site, Is.EqualTo(wreck.Site));
                Assert.That(rebuilt.Rotation, Is.EqualTo(wreck.Rotation));
                Assert.That(rebuilt.Objects.Select(o => (o.Cell, o.Count)), Is.EqualTo(wreck.Objects.Select(o => (o.Cell, o.Count))));
            }
        });
    }

    [Test]
    public async Task UntouchedSectorsUnloadDuringLongTrips()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        for (var i = 1; i <= 12; i++)
        {
            await Server.WaitPost(() => transform.SetWorldPosition(Player, new Vector2(i * 500, -1200)));
            await Pair.RunTicksSync(36);
            await Server.WaitAssertion(() =>
            {
                var field = Match.Field;
                Assert.That(field.Loaded.Count, Is.InRange(4, 25));
                Assert.That(field.Visited, Is.Empty);
                var map = transform.GetMapCoordinates(Player).MapId;
                var grids = SEntMan.AllEntities<MapGridComponent>().Count(e => transform.GetMapCoordinates(e.Owner).MapId == map);
                Assert.That(grids, Is.EqualTo(7 + field.Loaded.Count));
            });
        }
    }

    [Test]
    public async Task ClaimedWreckLeavesItsSector()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        UnvisitedWreck site = default;
        await Server.WaitPost(() =>
        {
            site = Match.Field.Loaded.Values.First();
            transform.SetCoordinates(Player, new EntityCoordinates(site.Grid, 7.5f, 7.5f));
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Field.Visited, Does.Contain(site.Site.Sector));
            AssertGuardCount(site);
            Assert.That(Match.Field.Loaded.ContainsKey(site.Site.Sector), Is.False);
            transform.SetWorldPosition(site.Grid, new Vector2(-1900, 1300));
        });
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(SComp<TransformComponent>(Player).GridUid, Is.EqualTo(site.Grid));
            Assert.That(Match.Field.Loaded.Count, Is.GreaterThan(4));
            transform.SetWorldPosition(Player, site.Site.Position + new Vector2(45, 0));
        });
        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(Match.Field.Loaded.ContainsKey(site.Site.Sector), Is.False);
        });
    }
}
