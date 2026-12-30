#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.Scanning;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Destructible;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockWrecksComponent Sites => SEntMan.AllEntities<SpaceBlockWrecksComponent>().Single().Comp;
    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private SpaceBlockMember Local => Match.Members[Pair.Player!.UserId];
    private SpaceBlockMember Enemy => Match.Members.Values.Single(m => m.Team != Local.Team);

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    private bool Hit(EntityUid target, EntityUid player, int amount)
    {
        var damage = new DamageSpecifier(SProtoMan.Index(Blunt), amount);
        return Server.System<DamageableSystem>().TryChangeDamage(target, damage, origin: player);
    }

    private string? Prototype(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;

    private int DestructionThreshold(EntityUid uid)
    {
        Assert.That(Server.System<DestructibleSystem>().TryGetDestroyedAt(uid, out var threshold), Is.True);
        return threshold!.Value.Int();
    }

    private SpaceBlockLayout StartingLayout()
    {
        var players = Server.ResolveDependency<ISharedPlayerManager>().PlayerCount;
        return Match.Layouts.First(tier => players <= tier.MaxPlayers);
    }

    private void CheckArena()
    {
        var layout = StartingLayout();
        var starters = Sites.Starters.Flanks.Length + Sites.Starters.Outer.Length;
        var transform = Server.System<SharedTransformSystem>();
        var red = transform.GetMapCoordinates(Match.Red.Hub);
        var blue = transform.GetMapCoordinates(Match.Blue.Hub);
        var direction = blue.Position - red.Position;
        Assert.That(direction.Length(), Is.InRange(layout.MinSeparation, layout.MaxSeparation));
        var grids = SEntMan.AllEntities<MapGridComponent>()
            .Where(e => transform.GetMapCoordinates(e.Owner).MapId == red.MapId).ToArray();
        Assert.That(grids, Has.Length.EqualTo(3 + 2 * starters + Sites.Field.Loaded.Count));
        foreach (var home in new[] { Match.Red, Match.Blue })
        {
            Assert.That(DestructionThreshold(home.Hub), Is.EqualTo(layout.HubHealth));
            var items = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == home.Grid)
                .Select(e => (Id: Prototype(e.Owner), Offset: e.Comp.LocalPosition - home.HubPosition)).ToList();
            foreach (var supply in layout.Supplies)
            {
                // Conversion through map coordinates can round a local position by a few micrometers.
                var index = items.FindIndex(item => item.Id == supply.Item.Id &&
                    Vector2.Distance(item.Offset, supply.Offset) < 0.001f);
                Assert.That(index, Is.Not.Negative, $"Missing {supply.Item.Id} at {supply.Offset}");
                items.RemoveAt(index);
            }

            var start = transform.GetMapCoordinates(home.Hub);
            var other = home == Match.Red ? blue : red;
            var scanner = Server.System<DirectionalScannerSystem>();
            var reach = Sites.Starters.Reach(layout.WreckDistance);
            var nearby = 0;
            foreach (var grid in grids)
            {
                if (grid.Owner == Match.Red.Grid || grid.Owner == Match.Blue.Grid)
                    continue;
                var center = transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, (Vector2) SpaceBlockWreckPlan.Center + new Vector2(0.5f))).Position;
                var aim = center - start.Position;
                if (aim.Length() > reach + 0.01f || aim.LengthSquared() >= Vector2.DistanceSquared(center, other.Position) ||
                    Vector2.DistanceSquared(center, Sites.Field.Armory) < 1)
                    continue;
                var hit = scanner.Scan(start, home.Grid, aim, reach + 1);
                Assert.That(hit?.Distance, Is.InRange(aim.Length() - Sites.Field.CompactWidth, aim.Length() + 1));
                nearby++;
            }
            Assert.That(nearby, Is.EqualTo(starters));
        }
    }

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public async Task TeamRaid(int size)
    {
        var ticker = Server.System<ServerGameTicker>();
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
            CheckArena();
            var positions = Match.Members.Values.Select(m => SComp<TransformComponent>(m.Body!.Value).Coordinates);
            Assert.That(positions.Distinct().Count(), Is.EqualTo(2 * size));
            var raider = Match.Members.Values.First(m => m.Team != Local.Team).Body!.Value;
            var hub = Match.Base(Local.Team).Hub;
            Hit(hub, raider, DestructionThreshold(hub));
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
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(Pair.Player, out var ghost), Is.True);
            Assert.That(ghost, Is.EqualTo(camera));
            Assert.That(teammates.Select(m => m.Body), Does.Not.Contain(SComp<TransformComponent>(camera).ParentUid));
            var other = Local.Team == SpaceBlockTeam.Red ? Match.Blue : Match.Red;
            Server.System<SharedTransformSystem>().SetCoordinates(ghost, new EntityCoordinates(other.Grid, other.HubPosition));
            SEntMan.DeleteEntity(other.Hub);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var ghost = Pair.Player!.AttachedEntity!.Value;
            var other = Local.Team == SpaceBlockTeam.Red ? Match.Blue : Match.Red;
            Assert.That(SComp<TransformComponent>(ghost).GridUid, Is.EqualTo(other.Grid));
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            foreach (var survivor in Match.Members.Values.Where(m => m.Team == Local.Team && m.Body != null))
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
            Assert.That(Hit(body, Local.Body!.Value, 1), Is.True);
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
            var status = CEntMan.GetComponent<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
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
            Assert.That(Enemy.ReconnectUntil, Is.Null);
            var view = SComp<SpaceBlockPlayerComponent>(observer.AttachedEntity!.Value);
            Assert.That(view.Watching, Is.True);
            Assert.That(view.Team, Is.Null);
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(observer, out _), Is.True);
        });
        var oldGhost = observer.AttachedEntity!.Value;
        await Server.RemoveDummySession(observer);
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(oldGhost), Is.False));
        var returningObserver = await Server.AddDummySession(observer.Name);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(returningObserver, out var ghost), Is.True);
            Assert.That(ghost, Is.Not.EqualTo(oldGhost));
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.Null);
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            Server.System<MobStateSystem>().ChangeMobState(body, MobState.Critical);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Enemy.Body, Is.EqualTo(body));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Blue : SpaceBlockResult.Red));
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
                var layout = StartingLayout();
                Assert.That(distance, Is.InRange(layout.MinSeparation, layout.MaxSeparation));
                foreach (var member in Match.Members.Values)
                {
                    var body = member.Body!.Value;
                    var home = Match.Base(member.Team);
                    Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(home.Grid));
                    Assert.That(SComp<PhysicsComponent>(home.Grid).BodyType, Is.EqualTo(BodyType.Dynamic));
                    Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<BarotraumaComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<SatiationComponent>(body), Is.False);
                    Assert.That(SComp<TemperatureDamageComponent>(body).ColdDamageThreshold, Is.Zero);
                    Assert.That(Hit(home.Hub, body, DestructionThreshold(home.Hub)), Is.False);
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
                        Assert.That(Hit(hub, Enemy.Body!.Value, DestructionThreshold(hub) - 1), Is.True);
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
                        var remaining = Match.Deadline - Server.ResolveDependency<IGameTiming>().CurTime;
                        Assert.That(remaining?.TotalSeconds, Is.InRange(Match.LastStand.TotalSeconds - 1, Match.LastStand.TotalSeconds));
                        // Both changes are visible to the same rules tick. Sudden death wins the tie.
                        Match.Deadline = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        var remaining = Match.Deadline - Server.ResolveDependency<IGameTiming>().CurTime;
                        Assert.That(remaining?.TotalSeconds, Is.InRange(Match.SuddenDeath.TotalSeconds - 1, Match.SuddenDeath.TotalSeconds));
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
