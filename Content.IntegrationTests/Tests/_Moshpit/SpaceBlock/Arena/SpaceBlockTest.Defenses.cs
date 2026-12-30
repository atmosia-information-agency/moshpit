#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Moshpit.Server.Lathe;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Construction.Components;
using Content.Server.GameTicking;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Construction.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestPrototypes]
    private const string SentryPrototype = """
        - type: entity
          id: TestSpaceBlockSentry
          parent: MoshpitSpaceBlockSentry
          components:
          - type: SpaceBlockSentry
            fireRange: 10
        """;

    // Give each test an unobstructed strip beyond the mapped deck. Changing the number or
    // position of the map's sentries, walls or airlocks must not change the shot scenario.
    private EntityCoordinates SetUpFiringLane(SpaceBlockBase home)
    {
        var system = Server.System<SpaceBlockSentrySystem>();
        system.Disable(home);
        var map = Server.System<SharedMapSystem>();
        var grid = SComp<MapGridComponent>(home.Grid);
        var edge = map.GetAllTiles(home.Grid, grid).MaxBy(t => t.GridIndices.Y);
        var start = edge.GridIndices + new Vector2i(0, 1);
        map.SetTiles(home.Grid, grid, Enumerable.Range(-4, 13)
            .Select(x => (start + new Vector2i(x, 0), edge.Tile)).ToList());
        var origin = new EntityCoordinates(home.Grid, (Vector2) start + new Vector2(0.5f));
        var sentry = SSpawnAtPosition("TestSpaceBlockSentry", origin);
        var component = SComp<SpaceBlockSentryComponent>(sentry);
        system.Connect((sentry, component), home);
        return origin;
    }

    private async Task StartDefenseRound(bool firingLane = false)
    {
        await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            if (firingLane)
                SetUpFiringLane(Match.Base(Local.Team));
        });
        await RunTicksSync(5);
    }

    [Test]
    public async Task MappedTeamVariants()
    {
        // Capture the authored cells and marker transforms before the rule starts. A mapping
        // can be unused, and a single replacement at the wrong position must fail this check.
        var floors = new Dictionary<EntityUid, TileRef[]>();
        var markers = new List<(EntityCoordinates Position, Angle Rotation, string Prototype)>();
        var map = Server.System<SharedMapSystem>();
        void Capture(Entity<MetaDataComponent> entity)
        {
            if (SEntMan.HasComponent<SpaceBlockHubComponent>(entity.Owner))
            {
                var grid = SComp<TransformComponent>(entity.Owner).ParentUid;
                floors[grid] = map.GetAllTiles(grid, SComp<MapGridComponent>(grid)).ToArray();
            }
            if (SEntMan.HasComponent<SpaceBlockTeamMarkerComponent>(entity.Owner))
            {
                var transform = SComp<TransformComponent>(entity.Owner);
                markers.Add((transform.Coordinates, transform.LocalRotation, entity.Comp.EntityPrototype!.ID));
            }
        }

        await Server.WaitPost(() => SEntMan.EntityInitialized += Capture);
        try
        {
            await StartDefenseRound();
        }
        finally
        {
            await Server.WaitPost(() => SEntMan.EntityInitialized -= Capture);
        }
        await Server.WaitAssertion(() =>
        {
            var factions = Server.System<NpcFactionSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            foreach (var home in new[] { Match.Red, Match.Blue })
            {
                var children = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == home.Grid)
                    .Select(e => e.Owner).ToArray();
                Assert.That(children.Any(uid => SEntMan.HasComponent<SpaceBlockTeamMarkerComponent>(uid)), Is.False);
                var fixtures = children.Select(uid => (Prototype(uid), SComp<TransformComponent>(uid).Coordinates,
                    SComp<TransformComponent>(uid).LocalRotation)).ToList();
                foreach (var (position, rotation, prototype) in markers.Where(m => m.Position.EntityId == home.Grid))
                {
                    var replacement = home.Markers[prototype];
                    Assert.That(fixtures.Remove((replacement.Id, position, rotation)), Is.True, $"{prototype} at {position}");
                }
                var grid = SComp<MapGridComponent>(home.Grid);
                foreach (var original in floors[home.Grid])
                {
                    var source = tiles[original.Tile.TypeId].ID;
                    var expected = home.Tiles.TryGetValue(source, out var target) ? tiles[target].TileId : original.Tile.TypeId;
                    var actual = map.GetTileRef(home.Grid, grid, original.GridIndices).Tile;
                    Assert.That(actual.TypeId, Is.EqualTo(expected), $"{source} at {original.GridIndices}");
                    Assert.That(actual.RotationMirroring, Is.EqualTo(original.Tile.RotationMirroring));
                }
                var sentries = children.Where(uid => SEntMan.HasComponent<SpaceBlockSentryComponent>(uid)).ToArray();
                Assert.That(home.Sentries, Is.EquivalentTo(sentries));
                foreach (var sentry in sentries)
                {
                    Assert.That(SComp<SpaceBlockSentryComponent>(sentry).Hub, Is.EqualTo(home.Hub));
                    Assert.That(factions.IsMember(sentry, home.Faction), Is.True);
                }
            }
        });
    }

    [Test]
    public async Task StarterProductionIsFixedAndIndestructible()
    {
        await StartDefenseRound();
        await Server.WaitAssertion(() =>
        {
            foreach (var member in Match.Members.Values)
            {
                var home = Match.Base(member.Team);
                var machines = SEntMan.AllEntities<UnlockedLatheComponent>().Select(e => e.Owner)
                    .Concat(SEntMan.AllEntities<OreSiloComponent>().Select(e => e.Owner))
                    .Where(uid => SComp<TransformComponent>(uid).GridUid == home.Grid).ToArray();
                Assert.That(machines, Is.Not.Empty);
                foreach (var machine in machines)
                {
                    var name = Prototype(machine);
                    Assert.That(SComp<TransformComponent>(machine).Anchored, Is.True, name);
                    Assert.That(SEntMan.HasComponent<AnchorableComponent>(machine), Is.False, name);
                    Assert.That(SEntMan.HasComponent<ConstructionComponent>(machine), Is.False, name);
                    Assert.That(Hit(machine, Local.Body!.Value, 5000), Is.False, name);
                    Assert.That(Hit(machine, Enemy.Body!.Value, 5000), Is.False, name);
                }
            }

            // A replacement built from an ordinary board must still behave like a regular machine.
            var lathe = SSpawnAtPosition("Autolathe", new EntityCoordinates(Match.Red.Grid, 4.5f, 4.5f));
            Assert.That(SEntMan.HasComponent<AnchorableComponent>(lathe), Is.True);
            Assert.That(SEntMan.HasComponent<ConstructionComponent>(lathe), Is.True);
            Assert.That(Hit(lathe, Local.Body!.Value, 50), Is.True);
        });
    }

    [Test]
    public async Task DestroySentryBeforeHub()
    {
        await StartDefenseRound(firingLane: true);
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            var raider = Enemy.Body!.Value;
            var sentry = home.Sentries.Last();
            var target = SComp<TransformComponent>(sentry).Coordinates;
            var position = target.Offset(Vector2.UnitX * 2);
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(Local.Body!.Value, target.Offset(-Vector2.UnitX * 3));
            transform.SetCoordinates(raider, position);

            // Leave one point of health and verify a boarder's bullet can hit the powered sentry.
            Assert.That(Hit(sentry, raider, DestructionThreshold(sentry) - 1), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(sentry), Is.False);
            var pistol = SSpawnAtPosition("WeaponPistolMk58", position);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(raider, pistol), Is.True);
            Server.System<SharedGunSystem>().UseChambered(pistol, SComp<ChamberMagazineAmmoProviderComponent>(pistol), raider);
            Server.System<SharedCombatModeSystem>().SetInCombatMode(raider, true);
        });
        await RunSeconds(0.5f); // Drawing a pistol starts its firing cooldown.
        await Server.WaitAssertion(() =>
        {
            var raider = Enemy.Body!.Value;
            var sentry = Match.Base(Local.Team).Sentries.Last();
            var guns = Server.System<SharedGunSystem>();
            Assert.That(guns.TryGetGun(raider, out var gun), Is.True);
            Assert.That(guns.AttemptShoot(raider, gun, SComp<TransformComponent>(sentry).Coordinates, sentry), Is.True);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            Assert.That(SEntMan.Deleted(home.Sentries.Last()), Is.True);
            Assert.That(SEntMan.Deleted(home.Hub), Is.False);
            Assert.That(home.Lost, Is.False);
            Assert.That(Match.Deadline, Is.Null);
            Assert.That(Server.System<MobStateSystem>().IsAlive(Enemy.Body!.Value), Is.True);
        });
    }

    [Test]
    public async Task SentryTracksMovingBoarder()
    {
        await StartDefenseRound(firingLane: true);
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var sentry = Match.Base(Local.Team).Sentries.Last();
            var origin = SComp<TransformComponent>(sentry).Coordinates;
            var raider = Enemy.Body!.Value;
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(Local.Body!.Value, origin.Offset(-2 * Vector2.UnitX));
            transform.SetCoordinates(raider, origin.Offset(5 * Vector2.UnitX));

            // Fire in this frame, before movement friction or steering changes the target's velocity.
            // Leading a 6 m/s target by 0.25 s would miss by 1.5 m.
            Server.System<SharedPhysicsSystem>().SetLinearVelocity(raider, 6 * Vector2.UnitY);
            var combat = SEntMan.EnsureComponent<NPCRangedCombatComponent>(sentry);
            combat.Target = raider;
            combat.ShootDelay = 0;
            Server.System<NPCCombatSystem>().Update(1f / 60);
            var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(raider));
            Assert.That(damage.GetTotal().Float(), Is.Positive, "Instant beams should hit a strafing target");
        });
    }

    [TestCase("MobCarp")]
    [TestCase("MoshpitWreckGuard")]
    public async Task SentryWaitsForClearBeamPath(string hostile)
    {
        await StartDefenseRound(firingLane: true);
        var transform = Server.System<SharedTransformSystem>();
        var hitscanEffects = 0;
        void CountEffects(Entity<MetaDataComponent> entity)
        {
            if (entity.Comp.EntityPrototype?.ID == "HitscanEffect")
                hitscanEffects++;
        }
        await Client.WaitPost(() => CEntMan.EntityInitialized += CountEffects);
        EntityUid carp = default;
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            Assert.That(SComp<HTNComponent>(home.Sentries.Last()).Enabled, Is.True);
            var origin = SComp<TransformComponent>(home.Sentries.Last()).Coordinates;
            transform.SetCoordinates(Local.Body!.Value, origin.Offset(2 * Vector2.UnitX));
            carp = SSpawnAtPosition(hostile, origin.Offset(8 * Vector2.UnitX));
            // Hold the target on the firing lane while a friendly player stands in the line of fire.
            Server.System<HTNSystem>().SetHTNEnabled((carp, SComp<HTNComponent>(carp)), false);
        });
        await RunSeconds(2);
        await Client.WaitAssertion(() => Assert.That(hitscanEffects, Is.Zero, "Friendly player in the beam path"));
        await Server.WaitAssertion(() =>
        {
            var defender = Local.Body!.Value;
            var damage = Server.System<DamageableSystem>();
            Assert.That(damage.GetPositiveDamage(SEntity<DamageableComponent>(defender)).Empty, Is.True);
            Assert.That(damage.GetPositiveDamage(SEntity<DamageableComponent>(carp)).Empty, Is.True);
            var origin = SComp<TransformComponent>(Match.Base(Local.Team).Sentries.Last()).Coordinates;
            transform.SetCoordinates(defender, origin.Offset(-2 * Vector2.UnitX));
        });
        await RunSeconds(3);
        await Client.WaitAssertion(() =>
        {
            CEntMan.EntityInitialized -= CountEffects;
            Assert.That(hitscanEffects, Is.GreaterThanOrEqualTo(3), "Muzzle, beam and impact");
        });
        await Server.WaitAssertion(() => Assert.That(Server.System<MobStateSystem>().IsDead(carp), Is.True));
    }

    [Test]
    public async Task SpaceBlockDefense()
    {
        await Server.AddDummySession();
        await RunUntilSynced();
        var transform = Server.System<SharedTransformSystem>();
        var doors = Server.System<SharedDoorSystem>();
        var damage = Server.System<DamageableSystem>();
        float Injuries(EntityUid body) => damage.GetPositiveDamage(SEntity<DamageableComponent>(body)).GetTotal().Float();
        EntityUid raider = default, defender = default, cover = default;
        EntityCoordinates origin = default, otherOrigin = default;
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            raider = Enemy.Body!.Value;
            defender = Local.Body!.Value;
            origin = SetUpFiringLane(Match.Base(Local.Team));
            otherOrigin = SetUpFiringLane(Match.Base(Enemy.Team));
            transform.SetCoordinates(defender, origin.Offset(-4 * Vector2.UnitX));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            foreach (var member in Match.Members.Values)
            {
                var home = Match.Base(member.Team);
                var enemy = member == Local ? raider : defender;
                // Ordinary interior doors do not participate in the team's marker substitutions.
                var replacements = home.Markers.Values.Select(p => p.Id).ToHashSet();
                foreach (var (door, _) in SEntMan.AllEntities<DoorComponent>())
                {
                    if (SComp<TransformComponent>(door).GridUid != home.Grid ||
                        Prototype(door) is not { } prototype || !replacements.Contains(prototype))
                        continue;
                    Assert.That(doors.CanOpen(door, user: member.Body), Is.True);
                    Assert.That(doors.CanOpen(door, user: enemy), Is.False);
                }
            }
            cover = SSpawnAtPosition("WallSolid", origin.Offset(3 * Vector2.UnitX));
            transform.SetCoordinates(raider, origin.Offset(5 * Vector2.UnitX));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Injuries(raider), Is.Zero, "Cover");
            Assert.That(Injuries(defender), Is.Zero, "Friendly player");
            SEntMan.DeleteEntity(cover);
            SSpawnAtPosition("WallSolid", origin.Offset(7 * Vector2.UnitX));
            transform.SetCoordinates(raider, origin.Offset(8 * Vector2.UnitX));
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Injuries(raider), Is.Zero, "Intact perimeter wall");
            var other = Match.Base(Enemy.Team);
            Assert.That(SComp<HTNComponent>(other.Sentries.Last()).Enabled, Is.True);
            SEntMan.DeleteEntity(other.Hub);
            transform.SetCoordinates(defender, otherOrigin.Offset(5 * Vector2.UnitX));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Result, Is.Null);
            Assert.That(Match.Base(Enemy.Team).Lost, Is.True);
            Assert.That(SComp<HTNComponent>(Match.Base(Enemy.Team).Sentries.Last()).Enabled, Is.False);
            Assert.That(Injuries(defender), Is.Zero, "Hub offline");
            var offline = Match.Base(Enemy.Team).Sentries.Last();
            Hit(offline, defender, DestructionThreshold(offline));
            transform.SetCoordinates(raider, origin.Offset(5 * Vector2.UnitX));
        });
        // Allow a planning cycle for acquisition before checking sustained fire.
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() => Assert.That(Injuries(raider), Is.Positive, "Sentry acquired the exposed boarder"));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<MobStateSystem>().IsAlive(raider), Is.False, "Exposed boarder");
            Assert.That(Injuries(defender), Is.Zero);
            Assert.That(SEntMan.Deleted(Match.Base(Enemy.Team).Sentries.Last()), Is.True);
        });
    }
}
