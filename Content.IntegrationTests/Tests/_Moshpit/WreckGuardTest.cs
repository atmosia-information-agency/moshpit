#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.NPC.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class WreckGuardTest : GameTest
{
    [TestCase("MoshpitWreckGuard")]
    [TestCase("MoshpitWreckShark")]
    public async Task CrossesSpaceAndReturnsToMovingWreck(string prototype)
    {
        var maps = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        MapId id = default;
        EntityUid map = default, wall = default, guard = default, salvager = default;
        EntityCoordinates home = default;
        await Server.WaitPost(() =>
        {
            map = maps.CreateMap(out id);
            var grid = maps.CreateGridEntity(id);
            var plating = new Tile(tiles["Plating"].TileId);
            maps.SetTile(grid, Vector2i.Zero, plating);
            maps.SetTile(grid, Vector2i.Right, plating);
            home = new EntityCoordinates(grid.Owner, 0.5f, 0.5f);
            wall = SSpawnAtPosition("WallSolid", home.Offset(Vector2.UnitX));
            guard = SSpawnAtPosition(prototype, home);
            salvager = SSpawnAtPosition("MobHuman", new EntityCoordinates(map, 7.5f, 0.5f));
            SEntMan.RemoveComponent<RespiratorComponent>(salvager);
            SEntMan.RemoveComponent<BarotraumaComponent>(salvager);
            SComp<TemperatureDamageComponent>(salvager).ColdDamageThreshold = 0;
        });
        try
        {
            await RunSeconds(1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<PhysicsComponent>(home.EntityId).BodyType, Is.EqualTo(BodyType.Dynamic));
                Assert.That(SEntMan.HasComponent<NPCMeleeCombatComponent>(guard), Is.False);
                SEntMan.DeleteEntity(wall);
            });
            await RunSeconds(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<TransformComponent>(guard).GridUid, Is.Null);
                Assert.That(SComp<NPCMeleeCombatComponent>(guard).Target, Is.EqualTo(salvager));
                var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(salvager));
                Assert.That(damage.DamageDict.ContainsKey("Slash"), Is.True);

                // Stay in sight of the carp, but outside its territory. Move its home while it's away.
                transform.SetCoordinates(salvager, new EntityCoordinates(map, 13.5f, 0.5f));
                transform.SetWorldRotation(home.EntityId, Angle.FromDegrees(90));
                transform.SetWorldPosition(home.EntityId, new Vector2(-2, 0));

                // A separate piece of debris now blocks the direct flight back across the gap.
                var debris = maps.CreateGridEntity(id);
                transform.SetWorldPosition(debris, new Vector2(2, 0));
                maps.SetTile(debris, Vector2i.Zero, new Tile(tiles["Plating"].TileId));
                SSpawnAtPosition("WallSolid", new EntityCoordinates(debris.Owner, 0.5f, 0.5f));
            });
            await RunSeconds(0.4f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<NPCMeleeCombatComponent>(guard), Is.False);
                var waypoint = SComp<NPCSteeringComponent>(guard).Coordinates;
                Assert.That(waypoint.EntityId, Is.EqualTo(map));
                Assert.That(Math.Abs(waypoint.Y - 0.5f), Is.GreaterThan(0.5f));
            });
            await RunSeconds(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.HasComponent<NPCMeleeCombatComponent>(guard), Is.False);
                Assert.That(SEntMan.HasComponent<NPCSteeringComponent>(guard), Is.False);
                var xform = SComp<TransformComponent>(guard);
                Assert.That(xform.GridUid, Is.EqualTo(home.EntityId));
                Assert.That(Vector2.Distance(xform.LocalPosition, home.Position), Is.LessThan(0.5f));
                Assert.That(SComp<PhysicsComponent>(guard).LinearVelocity.Length(), Is.LessThan(0.1f));
            });
        }
        finally
        {
            await Server.WaitPost(() => maps.DeleteMap(id));
        }
    }
}
