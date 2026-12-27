#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Stacks;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private SpaceBlockMember Local => Match.Members[Pair.Player!.UserId];
    private SpaceBlockMember Enemy => Match.Members.Values.Single(m => m.Team != Local.Team);

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    private bool Hit(EntityUid target, EntityUid player, int amount)
    {
        var damage = new DamageSpecifier(SProtoMan.Index(Blunt), amount);
        return Server.System<DamageableSystem>().TryChangeDamage(target, damage, origin: player);
    }

    [TestCase(3)]
    [TestCase(4)]
    public async Task TeamRaid(int size)
    {
        var ticker = Server.System<ServerGameTicker>();
        var inventory = Server.System<InventorySystem>();
        await Server.AddDummySessions(2 * size - 1);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Red.Members, Is.EqualTo(size));
            Assert.That(Match.Blue.Members, Is.EqualTo(size));
            var positions = Match.Members.Values.Select(m => SComp<TransformComponent>(m.Body!.Value).Coordinates);
            Assert.That(positions.Distinct().Count(), Is.EqualTo(2 * size));
            foreach (var member in Match.Members.Values)
            {
                Assert.That(inventory.TryGetSlotEntity(member.Body!.Value, "pocket2", out var scanner), Is.True);
                Assert.That(SEntMan.HasComponent<SpaceBlockScannerComponent>(scanner), Is.True);
            }
            var raider = Match.Members.Values.First(m => m.Team != Local.Team).Body!.Value;
            Hit(Match.Base(Local.Team).Hub, raider, 2400);
            SEntMan.DeleteEntity(Local.Body!.Value);
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Local.RespawnAt, Is.Null);
            var camera = Pair.Player!.AttachedEntity!.Value;
            Assert.That(SComp<SpaceBlockPlayerComponent>(camera).Watching, Is.True);
            var teammates = Match.Members.Values.Where(m => m.Team == Local.Team && m.Body != null).ToArray();
            Assert.That(teammates, Has.Length.EqualTo(size - 1));
            Assert.That(teammates.Select(m => m.Body), Does.Contain(SComp<TransformComponent>(camera).ParentUid));
            foreach (var survivor in teammates)
                SEntMan.DeleteEntity(survivor.Body!.Value);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Red : SpaceBlockResult.Blue));
        });
    }

    [Test]
    public async Task TeamFabrication()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        var ui = Server.System<SharedUserInterfaceSystem>();
        var stacks = Server.System<SharedStackSystem>();
        var key = SpaceBlockHubUiKey.Key;
        await Server.AddDummySession();
        await Pair.RunUntilSynced();
        EntityUid hub = default, body = default;
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            var home = Match.Base(Local.Team);
            hub = home.Hub;
            var stock = SComp<SpaceBlockHubComponent>(hub);
            foreach (var product in stock.Products)
            {
                Assert.That(product.Cost, Is.InRange(1, stock.Capacity));
                Assert.That(product.Count, Is.Positive);
                if (product.Count > 1)
                    Assert.That(stacks.GetMaxCount(product.Item), Is.GreaterThanOrEqualTo(product.Count), product.Item.ToString());
            }
            var enemy = Enemy.Body!.Value;
            transform.SetCoordinates(enemy, new EntityCoordinates(home.Grid, home.HubPosition - Vector2.UnitX));
            interaction.InteractHand(enemy, hub);
            Assert.That(ui.IsUiOpen(hub, key, enemy), Is.False);
            transform.SetCoordinates(body, new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX));
            interaction.InteractHand(body, hub);
            Assert.That(ui.IsUiOpen(hub, key, body), Is.True);
            Assert.That(Hit(hub, enemy, 600), Is.True);
        });
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<SpaceBlockPlayerComponent>(Client.AttachedEntity!.Value).HomeIntegrity, Is.EqualTo(75));
            var clientUi = Client.System<SharedUserInterfaceSystem>();
            Assert.That(clientUi.TryGetOpenUi(ToClientUid(hub), key, out var menu), Is.True);
            menu!.SendMessage(new SpaceBlockOrder(-1));
            menu.SendMessage(new SpaceBlockOrder(0));
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(50));
            Assert.That(SComp<SpaceBlockHubComponent>(Match.Base(Enemy.Team).Hub).Steel, Is.EqualTo(60));
            Assert.That(Server.System<SharedHandsSystem>().TryGetActiveItem(body, out var rods), Is.True);
            Assert.That(stacks.GetCount(rods!.Value), Is.EqualTo(40));
            stock.Steel = 0;
        });
        await Client.WaitPost(() =>
        {
            Client.System<SharedUserInterfaceSystem>().TryGetOpenUi(ToClientUid(hub), key, out var menu);
            menu!.SendMessage(new SpaceBlockOrder(0));
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.Zero);
            stock.NextSheet = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(1));
            stock.Steel = stock.Capacity;
            stock.NextSheet = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(stock.Capacity));
        });
    }

    [Test]
    public async Task DragBridge()
    {
        var ticker = Server.System<ServerGameTicker>();
        var maps = Server.System<SharedMapSystem>();
        var hands = Server.System<SharedHandsSystem>();
        var stacks = Server.System<SharedStackSystem>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid body = default, rods = default, grid = default;
        NetEntity netGrid = default;
        var edge = new Vector2i(17, 8);
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            grid = Match.Base(Local.Team).Grid;
            netGrid = SEntMan.GetNetEntity(grid);
            var position = new EntityCoordinates(grid, new Vector2(16.5f, 8.5f));
            transform.SetCoordinates(body, position);
            rods = SSpawnAtPosition("PartRodMetal", position);
            Assert.That(stacks.GetMaxCount(rods), Is.EqualTo(120));
            Assert.That(hands.TryPickup(body, rods), Is.True);
        });
        await Pair.RunTicksSync(10);
        async Task Drag(Vector2i cell)
        {
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new SpaceBlockBuildEvent(netGrid, cell)));
            await Pair.RunTicksSync(5);
        }
        await Drag(edge + Vector2i.Right);
        await Drag(edge + Vector2i.Left);
        await Drag(edge);
        await Drag(edge);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(29));
            var mapGrid = SComp<MapGridComponent>(grid);
            Assert.That(Server.System<TurfSystem>().GetContentTileDefinition(maps.GetTileRef(grid, mapGrid, edge)).ID,
                Is.EqualTo("Lattice"));
            transform.SetCoordinates(body, maps.GridTileToLocal(grid, mapGrid, edge));
        });
        await Drag(edge + Vector2i.Right);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(28));
            Assert.That(hands.TryDrop(body, rods), Is.True);
            var tile = SSpawnAtPosition("FloorTileItemSteel", SComp<TransformComponent>(body).Coordinates);
            Assert.That(hands.TryPickup(body, tile), Is.True);
        });
        await Pair.RunTicksSync(5);
        await Drag(edge + Vector2i.Right);
        await Server.WaitAssertion(() =>
        {
            var tile = maps.GetTileRef(grid, SComp<MapGridComponent>(grid), edge + Vector2i.Right);
            Assert.That(Server.System<TurfSystem>().GetContentTileDefinition(tile).ID, Is.EqualTo("Plating"));
        });
    }

    [Test]
    public async Task JoiningAndReconnecting()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        var late = await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => ticker.MakeJoinGame(late, EntityUid.Invalid));
        await Pair.RunTicksSync(5);
        var body = late.AttachedEntity!.Value;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members, Has.Count.EqualTo(2));
            Assert.That(Enemy.Body, Is.EqualTo(body));
            Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
            Assert.That(Hit(body, Local.Body!.Value, 1), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(body, new AttackAttemptEvent(body));
            Assert.That(Hit(body, Local.Body.Value, 1), Is.True);
            SEntMan.DeleteEntity(Match.Base(Enemy.Team).Hub);
        });
        await Pair.RunTicksSync(5);
        await Server.RemoveDummySession(late);
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.DisallowLateJoin, Is.True);
            Assert.That(Enemy.Body, Is.EqualTo(body));
        });
        await Client.WaitAssertion(() =>
        {
            var status = CEntMan.GetComponent<SpaceBlockPlayerComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.Deadline, Is.Not.Null);
            Assert.That(status.BlueLost, Is.Not.EqualTo(status.RedLost));
        });

        var returning = await Server.AddDummySession(late.Name);
        var observer = await Server.AddDummySession("spectator");
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => ticker.MakeJoinGame(observer, EntityUid.Invalid));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members, Has.Count.EqualTo(2));
            Assert.That(returning.AttachedEntity, Is.EqualTo(body));
            var view = SComp<SpaceBlockPlayerComponent>(observer.AttachedEntity!.Value);
            Assert.That(view.Watching, Is.True);
            Assert.That(view.Team, Is.Null);
            Server.System<MobStateSystem>().ChangeMobState(body, MobState.Critical);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Enemy.Body, Is.EqualTo(body));
        });
    }

    [Test]
    public async Task ConsecutiveMatches()
    {
        var ticker = Server.System<ServerGameTicker>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.RoundRestartTime, 1f);
            Server.CfgMan.SetCVar(CCVars.RestrictedNames, false);
            Server.CfgMan.SetCVar(CCVars.ICNameCase, false);
            Server.CfgMan.SetCVar(CCVars.ICRandomCharacters, false);
            var id = Pair.Player!.UserId;
            prefs.SetProfile(id, 0, prefs.GetPreferences(id).SelectedCharacter.WithName("iLya_246")).Wait();
            ticker.SetGamePreset("MoshpitSpaceBlock");
        });

        for (var round = 0; round < 4; round++)
        {
            await Server.WaitPost(() =>
            {
                ticker.ToggleReadyAll(true);
                ticker.StartRound();
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ticker.DisallowLateJoin, Is.False);
                Assert.That(Match.Members, Has.Count.EqualTo(2));
                Assert.That(Match.Red.Members, Is.EqualTo(1));
                Assert.That(Match.Blue.Members, Is.EqualTo(1));
                Assert.That(Match.Deadline, Is.Null);
                Assert.That(Match.Result, Is.Null);
                var distance = Vector2.Distance(SComp<TransformComponent>(Match.Red.Grid).LocalPosition,
                    SComp<TransformComponent>(Match.Blue.Grid).LocalPosition);
                Assert.That(distance, Is.InRange(Match.MinSeparation, Match.MaxSeparation));
                foreach (var member in Match.Members.Values)
                {
                    var body = member.Body!.Value;
                    var home = Match.Base(member.Team);
                    Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(home.Grid));
                    Assert.That(SComp<PhysicsComponent>(home.Grid).BodyType, Is.EqualTo(BodyType.Static));
                    Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<BarotraumaComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<SatiationComponent>(body), Is.False);
                    Assert.That(SComp<TemperatureDamageComponent>(body).ColdDamageThreshold, Is.Zero);
                    Assert.That(Hit(home.Hub, body, 2400), Is.False);
                }
                Assert.That(SComp<MetaDataComponent>(Local.Body!.Value).EntityName, Is.EqualTo("iLya_246"));
            });
            await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<SpaceBlockPlayerComponent>(Client.AttachedEntity), Is.True));

            switch (round)
            {
                case 0:
                    // A wipe while the hub stands is recoverable. The old body stays behind.
                    var previous = Pair.Player!.AttachedEntity!.Value;
                    await Server.WaitPost(() => Match.RespawnDelay = TimeSpan.FromSeconds(1));
                    await Pair.WaitClientCommand("suicide");
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Local.Body, Is.Null);
                        Assert.That(Local.RespawnAt, Is.Not.Null);
                        Assert.That(SComp<SpaceBlockPlayerComponent>(Pair.Player!.AttachedEntity!.Value).Watching, Is.True);
                    });
                    await Pair.RunTicksSync(65);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SEntMan.EntityExists(previous), Is.True);
                        Assert.That(Local.Body, Is.Not.Null.And.Not.EqualTo(previous));
                        Assert.That(Local.Body, Is.EqualTo(Pair.Player!.AttachedEntity));
                        Assert.That(SEntMan.HasComponent<RespiratorComponent>(Local.Body), Is.False);
                        SEntMan.DeleteEntity(Local.Body!.Value);
                    });
                    await Pair.RunTicksSync(4);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Local.RespawnAt, Is.Not.Null);
                        var hub = Match.Base(Local.Team).Hub;
                        Assert.That(Hit(hub, Enemy.Body!.Value, 2399), Is.True);
                        Assert.That(SEntMan.IsQueuedForDeletion(hub), Is.False);
                        Assert.That(Hit(hub, Enemy.Body.Value, 1), Is.True);
                    });
                    break;
                case 1:
                    await Server.WaitPost(() =>
                    {
                        Match.LastStand = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    break;
                case 2:
                    await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Blue.Hub));
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(ticker.DisallowLateJoin, Is.True);
                        Assert.That(Match.Deadline, Is.Not.Null);
                        // Both changes are visible to the same rules tick. Sudden death wins the tie.
                        Match.Deadline = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Match.Deadline, Is.Null);
                        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                        SEntMan.DeleteEntity(Match.Members.Values.Single(m => m.Team == SpaceBlockTeam.Blue).Body!.Value);
                    });
                    break;
                case 3:
                    await Server.WaitPost(() =>
                    {
                        SEntMan.DeleteEntity(Match.Red.Hub);
                        SEntMan.DeleteEntity(Match.Blue.Hub);
                        SEntMan.DeleteEntity(Local.Body!.Value);
                        SEntMan.DeleteEntity(Enemy.Body!.Value);
                    });
                    break;
            }

            await Pair.RunTicksSync(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
                Assert.That(Match.Result, Is.EqualTo(round switch
                {
                    0 => Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Red : SpaceBlockResult.Blue,
                    1 => SpaceBlockResult.Blue,
                    2 => SpaceBlockResult.Red,
                    _ => SpaceBlockResult.Draw,
                }));
            });
            await Pair.RunTicksSync(90);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(SEntMan.Count<SpaceBlockRuleComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<SpaceBlockPlayerComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<SpaceBlockHubComponent>(), Is.Zero);
            });
        }
    }
}
