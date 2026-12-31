#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Actions;
using Content.Client.Popups;
using Content.Moshpit.Shared.Movement;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Client.Input;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private async Task MovementKey(BoundKeyFunction key, BoundKeyState state)
    {
        await Client.WaitPost(() =>
        {
            var id = Client.ResolveDependency<IInputManager>().NetworkBindMap.KeyFunctionID(key);
            var message = new ClientFullInputCmdMessage(CGameTiming.CurTick, CGameTiming.TickFraction, id)
            {
                State = state,
                Coordinates = CComp<TransformComponent>(Client.AttachedEntity!.Value).Coordinates,
            };
            Client.System<Robust.Client.GameObjects.InputSystem>().HandleInputCommand(Client.Session, key, message);
        });
    }

    [Test]
    public async Task PlayerBuiltGridHasGravity()
    {
        var ticker = Server.System<ServerGameTicker>();
        var maps = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        NetEntity built = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            var home = Match.Base(Local.Team).Grid;
            var rods = SSpawnAtPosition("PartRodMetal", SComp<TransformComponent>(body).Coordinates);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(body, rods), Is.True);

            // Place lattice far enough from the walkway that the click cannot extend the home grid.
            var space = transform.ToMapCoordinates(new EntityCoordinates(home, 19.5f, 8.5f));
            transform.SetMapCoordinates(body, space);
            Assert.That(Server.System<SharedGravitySystem>().IsWeightless(body), Is.True);
            var existing = maps.GetAllGrids(space.MapId).Select(g => g.Owner).ToHashSet();
            var click = transform.ToCoordinates(space).Offset(Vector2.UnitX);
            Server.System<SharedInteractionSystem>().UserInteraction(body, click, null);
            var grid = maps.GetAllGrids(space.MapId).Single(g => !existing.Contains(g.Owner));
            built = SEntMan.GetNetEntity(grid.Owner);
            var gravity = SComp<GravityComponent>(grid.Owner);
            Assert.That(gravity.Inherent && gravity.Enabled, Is.True);

            var center = maps.GridTileToLocal(grid.Owner, grid.Comp, Vector2i.Zero);
            transform.SetMapCoordinates(body, transform.ToMapCoordinates(center));
            Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(grid.Owner));
            Assert.That(Server.System<SharedGravitySystem>().IsWeightless(body), Is.False);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var player = Client.AttachedEntity!.Value;
            var grid = CEntMan.GetEntity(built);
            Assert.That(CComp<TransformComponent>(player).GridUid, Is.EqualTo(grid));
            Assert.That(CComp<GravityComponent>(grid).Enabled, Is.True);
            Assert.That(Client.System<SharedGravitySystem>().IsWeightless(player), Is.False);
        });
    }

    [Test]
    public async Task SplitBridgeKeepsGravity()
    {
        var ticker = Server.System<ServerGameTicker>();
        var maps = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team).Grid;
            // Both the starting grids and procedurally generated wrecks use the same map setting.
            foreach (var deck in maps.GetAllGrids(SComp<TransformComponent>(home).MapID))
            {
                var gravity = SComp<GravityComponent>(deck.Owner);
                Assert.That(gravity.Inherent && gravity.Enabled, Is.True);
            }
            var grid = (home, SComp<MapGridComponent>(home));
            var body = Local.Body!.Value;
            var lattice = Server.ResolveDependency<ITileDefinitionManager>()["Lattice"];
            for (var x = 17; x <= 20; x++)
                maps.SetTile(grid, new Vector2i(x, 8), new Tile(lattice.TileId));
            transform.SetCoordinates(body, new EntityCoordinates(home, 19.5f, 8.5f));
            maps.SetTile(grid, new Vector2i(17, 8), Tile.Empty);
            var fragment = SComp<TransformComponent>(body).GridUid;
            Assert.That(fragment, Is.Not.Null.And.Not.EqualTo(home));
            Assert.That(SComp<GravityComponent>(home).Enabled, Is.True);
            Assert.That(SComp<GravityComponent>(fragment!.Value).Enabled, Is.True);
            Assert.That(Server.System<SharedGravitySystem>().IsWeightless(body), Is.False);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var player = Client.AttachedEntity!.Value;
            var fragment = CComp<TransformComponent>(player).GridUid!.Value;
            Assert.That(CComp<GravityComponent>(fragment).Enabled, Is.True);
            Assert.That(Client.System<SharedGravitySystem>().IsWeightless(player), Is.False);
        });
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            var gap = new EntityCoordinates(Match.Base(Local.Team).Grid, 17.5f, 8.5f);
            transform.SetMapCoordinates(body, transform.ToMapCoordinates(gap));
            Assert.That(SComp<TransformComponent>(body).GridUid, Is.Null);
            Assert.That(Server.System<SharedGravitySystem>().IsWeightless(body), Is.True);
        });
    }

    // Random wrecks can offer a real landing or push the test lattice away.
    private void ClearJumpLane(EntityUid home)
    {
        Sites.Field.NextSurvey = TimeSpan.MaxValue;
        Sites.Field.Pending.Clear();
        var matrix = Server.System<SharedTransformSystem>().GetWorldMatrix(home);
        var start = Vector2.Transform(new Vector2(17, 7), matrix);
        // Include the corner test's sideways impulse along the full landing search.
        var end = Vector2.Transform(new Vector2(37, 13), matrix);
        var grids = new List<Entity<MapGridComponent>>();
        Server.System<SharedMapSystem>().FindGridsIntersecting(SComp<TransformComponent>(home).MapID,
            Box2.FromTwoPoints(start, end), ref grids, includeMap: false);
        foreach (var grid in grids)
        {
            if (grid.Owner != home)
                SEntMan.DeleteEntity(grid.Owner);
        }
    }

    [Test]
    public async Task EdgeGuard()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var maps = Server.System<SharedMapSystem>();
        EntityUid body = default, grid = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Match.RespawnDelay = TimeSpan.FromSeconds(1);
            body = Local.Body!.Value;
            grid = Match.Base(Local.Team).Grid;
            ClearJumpLane(grid);
            transform.SetCoordinates(body, new EntityCoordinates(grid, 14.5f, 8.5f));
        });
        await RunUntilSynced();
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var pose = SComp<TransformComponent>(body);
            Assert.That(pose.GridUid, Is.EqualTo(grid));
            Assert.That(pose.LocalPosition.X, Is.InRange(16.5f, 17f));
            // Holding the same key should resume walking when a bridge is built.
            var lattice = Server.ResolveDependency<ITileDefinitionManager>()["Lattice"];
            maps.SetTile((grid, SComp<MapGridComponent>(grid)), new Vector2i(17, 8), new Tile(lattice.TileId));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(body).LocalPosition.X, Is.InRange(17.5f, 18f));
        });
        await Client.WaitAssertion(() =>
        {
            var player = Client.AttachedEntity!.Value;
            Assert.That(CComp<MovementSpeedModifierComponent>(player).BaseSprintSpeed, Is.EqualTo(6f));
            Assert.That(CComp<EdgeGuardComponent>(player).Enabled, Is.True);
            Assert.That(CComp<TransformComponent>(player).LocalPosition.X, Is.InRange(17.5f, 18f));
            var actions = Client.System<ActionsSystem>();
            var guard = actions.GetClientActions().Single(e =>
                CComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "ActionToggleEdgeGuard");
            actions.TriggerAction(guard);
        });
        await RunTicksSync(18);
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Local.EdgeGuard, Is.False);
            Assert.That(SComp<TransformComponent>(body).GridUid, Is.Null);
        });
        await Pair.WaitClientCommand("suicide");
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Local.Body, Is.Not.Null.And.Not.EqualTo(body));
            Assert.That(SComp<EdgeGuardComponent>(Local.Body!.Value).Enabled, Is.False);
            Assert.That(SComp<MovementSpeedModifierComponent>(Local.Body.Value).BaseSprintSpeed, Is.EqualTo(6f));
        });
    }

    [TestCase(12f, 0f, true)]
    [TestCase(12.1f, 0f, false)]
    [TestCase(2f, 1f, false)]
    public async Task EdgeGuardChecksLandingOnAnotherGrid(float gap, float offset, bool allowed)
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var maps = Server.System<SharedMapSystem>();
        EntityUid home = default, landing = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            home = Match.Base(Local.Team).Grid;
            transform.SetCoordinates(Local.Body!.Value, new EntityCoordinates(home, 16.5f, 8.5f));
            ClearJumpLane(home);
            var matrix = transform.GetWorldMatrix(home);
            var mapId = SComp<TransformComponent>(home).MapID;
            var target = maps.CreateGridEntity(mapId);
            landing = target.Owner;
            // Rotate a strip of lattice so the near edge is exactly 'gap' metres beyond the deck.
            transform.SetWorldRotation(landing, Angle.FromDegrees(90));
            transform.SetWorldPosition(landing, Vector2.Transform(new Vector2(17 + gap, 8 + offset), matrix));
            var lattice = Server.ResolveDependency<ITileDefinitionManager>()["Lattice"];
            for (var y = -1; y >= -6; y--)
                maps.SetTile(target, new Vector2i(0, y), new Tile(lattice.TileId));
        });
        await RunUntilSynced();
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await RunSeconds(allowed ? 2.5f : 1.5f);
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(allowed ? landing : home));
            Assert.That(SComp<EdgeGuardComponent>(body).Enabled, Is.True);
            var damage = Server.System<DamageableSystem>().GetPositiveDamage((body, SComp<DamageableComponent>(body)));
            Assert.That(damage.GetTotal().Float(), Is.Zero);
        });
        await Client.WaitAssertion(() =>
        {
            var blocked = Client.System<PopupSystem>().WorldLabels.Any(p => p.Text.Contains("Edge guard stopped you"));
            Assert.That(blocked, Is.EqualTo(!allowed));
        });
    }

    [Test]
    public async Task EdgeGuardCrossesHoleOnSameGrid()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var grid = Match.Base(Local.Team).Grid;
            // Cross a hole along the outer walkway, clear of the walls and airlocks.
            Server.System<SharedMapSystem>().SetTile((grid, SComp<MapGridComponent>(grid)), new Vector2i(16, 11), Tile.Empty);
            Server.System<SharedTransformSystem>().SetCoordinates(Local.Body!.Value, new EntityCoordinates(grid, 16.5f, 12.5f));
        });
        await RunUntilSynced();
        await MovementKey(EngineKeyFunctions.MoveDown, BoundKeyState.Down);
        await RunSeconds(0.5f);
        await MovementKey(EngineKeyFunctions.MoveDown, BoundKeyState.Up);
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            var pose = SComp<TransformComponent>(body);
            Assert.That(pose.GridUid, Is.EqualTo(Match.Base(Local.Team).Grid));
            Assert.That(SComp<EdgeGuardComponent>(body).NextPopup, Is.EqualTo(TimeSpan.Zero));
            Assert.That(pose.LocalPosition.Y, Is.LessThan(11));
        });
    }

    [Test]
    public async Task EdgeGuardPopupCooldown()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var grid = Match.Base(Local.Team).Grid;
            ClearJumpLane(grid);
            Server.System<SharedTransformSystem>().SetCoordinates(Local.Body!.Value, new EntityCoordinates(grid, 16.5f, 8.5f));
        });
        await RunUntilSynced();
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await RunSeconds(0.5f);
        TimeSpan next = default;
        await Server.WaitAssertion(() => next = SComp<EdgeGuardComponent>(Local.Body!.Value).NextPopup);
        await Client.WaitAssertion(() => Assert.That(Client.System<PopupSystem>().WorldLabels.Count(p =>
            p.Text.Contains("Edge guard stopped you")), Is.EqualTo(1)));
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(SComp<EdgeGuardComponent>(Local.Body!.Value).NextPopup, Is.EqualTo(next)));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            var repeated = SComp<EdgeGuardComponent>(body).NextPopup;
            Assert.That((repeated - next).TotalSeconds, Is.InRange(5d, 5.05d));
            Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(Match.Base(Local.Team).Grid));
        });
        await Client.WaitAssertion(() => Assert.That(Client.System<PopupSystem>().WorldLabels.Any(p =>
            p.Text.Contains("Edge guard stopped you")), Is.True));
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
    }

    [Test]
    public async Task EdgeGuardSlidesAlongDeck()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var home = Match.Base(Local.Team);
            ClearJumpLane(home.Grid);
            transform.SetCoordinates(Local.Body!.Value, new EntityCoordinates(home.Grid, 16.5f, 8.5f));
        });
        await RunUntilSynced();
        await MovementKey(EngineKeyFunctions.Walk, BoundKeyState.Down);
        await MovementKey(EngineKeyFunctions.MoveUp, BoundKeyState.Down);
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await RunSeconds(1);
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await MovementKey(EngineKeyFunctions.MoveUp, BoundKeyState.Up);
        await MovementKey(EngineKeyFunctions.Walk, BoundKeyState.Up);
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var pose = SComp<TransformComponent>(Local.Body!.Value);
            Assert.That(pose.GridUid, Is.EqualTo(Match.Base(Local.Team).Grid));
            Assert.That(pose.LocalPosition.Y, Is.GreaterThan(9.5f));
        });
    }

    [Test]
    public async Task EdgeGuardPreservesSidewaysImpulseAtCorner()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            ClearJumpLane(Match.Base(Local.Team).Grid);
        });
        await RunUntilSynced();
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            var grid = Match.Base(Local.Team).Grid;
            // Both straight steps have support. Only the diagonal would fall off the deck.
            var tile = Server.ResolveDependency<ITileDefinitionManager>()["Lattice"];
            Server.System<SharedMapSystem>().SetTile((grid, SComp<MapGridComponent>(grid)), new Vector2i(17, 8), new Tile(tile.TileId));
            Server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(grid, 16.95f, 8.98f));
            Server.System<SharedMoverController>().UpdateBeforeSolve(false, 1f / 60);
            Server.System<SharedPhysicsSystem>().SetLinearVelocity(body, new Vector2(4, 1));
            Server.System<EdgeGuardSystem>().UpdateBeforeSolve(false, 1f / 60);
            var velocity = SComp<PhysicsComponent>(body).LinearVelocity;
            Assert.That(velocity.Y, Is.EqualTo(1).Within(0.001f));
            Assert.That(velocity.X, Is.Zero.Within(0.001f));
        });
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task EdgeGuardAllowsKnockback(bool moving)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            ClearJumpLane(Match.Base(Local.Team).Grid);
        });
        await RunUntilSynced();
        if (moving)
        {
            await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
            await RunTicksSync(5);
        }
        await Server.WaitPost(() =>
        {
            var body = Local.Body!.Value;
            var grid = Match.Base(Local.Team).Grid;
            Server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(grid, 16.95f, 8.5f));
            Server.System<SharedPhysicsSystem>().SetLinearVelocity(body, new Vector2(10, 0));
        });
        await RunTicksSync(5);
        if (moving)
            await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await Server.WaitAssertion(() => Assert.That(SComp<TransformComponent>(Local.Body!.Value).GridUid, Is.Null));
    }

    [Test]
    public async Task LongDriftAllowsRescue()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var mobs = Server.System<MobStateSystem>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        var body = Pair.Player!.AttachedEntity!.Value;
        await Server.WaitPost(() => transform.SetWorldPosition(body, new Vector2(1900, 1300)));
        await RunTicksSync(3);
        await Server.WaitPost(() => transform.SetWorldPosition(body, new Vector2(1940, 1300)));
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(body).GridUid, Is.Null);
            Assert.That(Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(body)).Empty, Is.True);
            mobs.ChangeMobState(body, MobState.Critical);
        });
        await RunTicksSync(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(mobs.IsCritical(body), Is.True);
            Assert.That(Pair.Player.AttachedEntity, Is.EqualTo(body));
            Assert.That(Local.RespawnAt, Is.Null);
            mobs.ChangeMobState(body, MobState.Alive);
        });
        await RunTicksSync(4);
        await Server.WaitAssertion(() => Assert.That(Local.Body, Is.EqualTo(body)));
    }

    [Test]
    public async Task DeadDriftingBodyWatchesHomeHub()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var mobs = Server.System<MobStateSystem>();
        EntityUid body = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
        });
        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            var home = Match.Base(Local.Team);
            transform.SetWorldPosition(body, transform.GetWorldPosition(home.Hub) + new Vector2(12, 0));
            mobs.ChangeMobState(body, MobState.Dead);
        });
        await RunTicksSync(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(mobs.IsDead(body), Is.True);
            Assert.That(Local.RespawnAt, Is.Not.Null);
            var ghost = Pair.Player!.AttachedEntity!.Value;
            Assert.That(SComp<GhostComponent>(ghost).CanReturnToBody, Is.False);
            Assert.That(SComp<InputMoverComponent>(ghost).CanMove, Is.False);
            var home = Match.Base(Local.Team);
            Assert.That(SComp<TransformComponent>(ghost).Coordinates, Is.EqualTo(new EntityCoordinates(home.Grid, home.HubPosition)));
            transform.SetWorldPosition(body, transform.GetWorldPosition(body) + new Vector2(20, 0));
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var status = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
            Assert.That(CComp<SpaceBlockPlayerComponent>(Client.AttachedEntity!.Value).Watching, Is.True);
            Assert.That(status.RespawnAt, Is.Not.Null);
        });
    }
}
