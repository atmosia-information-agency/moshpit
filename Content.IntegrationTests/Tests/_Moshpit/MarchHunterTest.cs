#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Destructible;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class MarchHunterTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestMarchHunter
          parent: MobXenoDrone
          components:
          - type: MarchHunter
            bodyBagTag: TestMarchBagTag
            sight: 10
            scanInterval: 0.1
            memory: 2
            retryInterval: 1
          - type: MovementSpeedModifier
            baseSprintSpeed: 4
          - type: Prying
            pryPowered: true
            force: true
            speedModifier: 1.5
          - type: MeleeWeapon
            attackRate: 4
            clickDamageModifier: 1
            range: 1.5
            damage:
              types:
                Slash: 10
        - type: entity
          id: TestMarchWaveHunter
          parent: TestMarchHunter
          components:
          - type: MarchHunter
            relentless: true
            minimumBreachDamage:
              types:
                Slash: 4
        - type: entity
          id: TestMarchHelper
          parent: TestMarchWaveHunter
          components:
          - type: MarchHunter
            breachHelp: 1
            routeCrowding: 0.09
        - type: entity
          id: TestMarchSeat
          components:
          - type: Strap
            position: Stand
            buckleOffset: "0.15,-0.1"
        - type: Tag
          id: TestMarchBagTag
        - type: entity
          id: TestMarchBag
          components:
          - type: Tag
            tags: [TestMarchBagTag]
          - type: EntityStorage
            capacity: 1
        - type: entity
          id: TestMarchLocker
          parent: LockerSteel
          components:
          - type: Destructible
            thresholds:
            - trigger: !type:DamageTrigger
                damage: 48
              behaviors:
              - !type:DoActsBehavior
                acts: [Destruction]
          - type: Damageable
            damageModifierSet: TestMarchSlashProof
        - type: entity
          id: TestMarchBarrier
          parent: BaseStructureHealth
          components:
          - type: Transform
            anchored: true
          - type: Physics
            bodyType: Static
          - type: Fixtures
            fixtures:
              wall:
                shape: !type:PhysShapeAabb
                  bounds: "-0.49,-0.49,0.49,0.49"
                layer: [GlassLayer]
          - type: Destructible
            thresholds:
            - trigger: !type:DamageTrigger
                damage: 200
              behaviors:
              - !type:DoActsBehavior
                acts: [Destruction]
        - type: entity
          id: TestMarchWall
          parent: TestMarchBarrier
          components:
          - type: Occluder
        - type: damageModifierSet
          id: TestMarchSlashProof
          flatReductions:
            Slash: 10
        - type: entity
          id: TestMarchSlashProofBarrier
          parent: TestMarchBarrier
          components:
          - type: Damageable
            damageModifierSet: TestMarchSlashProof
        """;

    private static EntProtoId<MarchHunterComponent> Drone => "TestMarchWaveHunter";
    private EntityUid _grid;
    private EntityUid _hunter;
    private EntityUid _target;
    private MarchHunterComponent Hunter => SComp<MarchHunterComponent>(_hunter);
    private Vector2 Position => SComp<TransformComponent>(_hunter).LocalPosition;
    private EntityCoordinates At(int x, int y = 0) => new(_grid, x + 0.5f, y + 0.5f);

    private void SetUpCorridor(bool wave = false, int width = 9, int height = 1)
    {
        var maps = Server.System<SharedMapSystem>();
        _grid = maps.CreateMap(out _);
        var grid = SEntMan.EnsureComponent<MapGridComponent>(_grid);
        var gravity = SEntMan.EnsureComponent<GravityComponent>(_grid);
        gravity.Enabled = gravity.Inherent = true;
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        Server.System<AtmosphereSystem>().SetMapAtmosphere(_grid, false, air);
        var floor = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            maps.SetTile((_grid, grid), new Vector2i(x, y), floor);
        _target = SpawnExplorer(At(width - 1));
        _hunter = SEntMan.SpawnAttachedTo(wave ? "TestMarchWaveHunter" : "TestMarchHunter", At(0));
        Assert.That(SEntMan.HasComponent<HTNComponent>(_hunter), Is.False);
        Assert.That(SEntMan.HasComponent<GhostRoleComponent>(_hunter), Is.False);
    }

    private EntityUid SpawnExplorer(EntityCoordinates coordinates)
    {
        var explorer = SEntMan.SpawnAttachedTo("MobHuman", coordinates);
        SEntMan.AddComponent<LongMarchStatusComponent>(explorer);
        return explorer;
    }

    private void AssertHit() => AssertHit(_target);

    private void AssertHit(EntityUid target)
    {
        var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(target));
        Assert.That(damage.DamageDict.ContainsKey("Slash"), Is.True, $"Hunter at {Position}, target {Hunter.Target}");
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TracksAndHitsRiderOnMovingSeat(bool wave)
    {
        EntityUid chair = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave);
            chair = SEntMan.SpawnAttachedTo("TestMarchSeat", At(8));
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(_target, _target, chair), Is.True);
        });
        await RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            Server.System<SharedTransformSystem>().SetCoordinates(chair, At(6));
        });
        await RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.LastKnown, Is.EqualTo(Server.System<SharedTransformSystem>().GetWorldPosition(_target)));
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(_target).ParentUid, Is.EqualTo(chair));
            AssertHit();
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task InterceptorIsHitBetweenScans(bool wave)
    {
        await Server.WaitAssertion(() => SetUpCorridor(wave));
        await RunTicksSync(1);
        EntityUid interceptor = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            interceptor = SpawnExplorer(At(1));
        });
        await RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(interceptor));
            AssertHit(interceptor);
            Server.System<SharedTransformSystem>().SetCoordinates(_target, At(0));
        });
        await RunTicksSync(1);
        await Server.WaitAssertion(() => Assert.That(Hunter.Target, Is.EqualTo(interceptor), "Still recovering from the hit."));
        await RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            AssertHit();
        });
    }

    [Test]
    public async Task PursuitSwitchesOnlyForCloserExplorers()
    {
        EntityUid other = default;
        await Server.WaitAssertion(() => SetUpCorridor());
        await RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            other = SpawnExplorer(At(8));
        });
        await RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target), "Ties must not abandon the current route.");
            Server.System<SharedTransformSystem>().SetCoordinates(other, At(7));
        });
        await RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(other));
            Server.System<SharedTransformSystem>().SetCoordinates(_target, At(7));
        });
        await RunSeconds(0.2f);
        await Server.WaitAssertion(() => Assert.That(Hunter.Target, Is.EqualTo(other)));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OpensOccupiedBagBeforeHittingExplorer(bool wave)
    {
        EntityUid bag = default;
        EntityUid empty = default;
        EntityUid wall = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave);
            empty = SEntMan.SpawnAttachedTo("TestMarchBag", At(1));
            bag = SEntMan.SpawnAttachedTo("TestMarchBag", At(8));
            Assert.That(Server.System<SharedEntityStorageSystem>().AddToContents(_target, bag), Is.True);
            wall = SEntMan.SpawnAttachedTo("TestMarchWall", At(4));
        });
        await RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Tracking, Is.EqualTo(wave));
            Assert.That(SComp<EntityStorageComponent>(bag).Contents.Contains(_target), Is.True);
            SEntMan.DeleteEntity(wall);
        });
        await RunSeconds(0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            Assert.That(SComp<EntityStorageComponent>(empty).Open, Is.False);
            Assert.That(SComp<EntityStorageComponent>(bag).Open, Is.False);
            Server.System<SharedTransformSystem>().SetCoordinates(bag, new EntityCoordinates(_grid, Position + Vector2.UnitX));
        });
        await RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<EntityStorageComponent>(bag).Open, Is.True);
            Assert.That(SComp<EntityStorageComponent>(bag).Contents.Contains(_target), Is.False);
            var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(_target));
            Assert.That(damage.DamageDict.ContainsKey("Slash"), Is.False);
        });
        await RunSeconds(0.4f);
        await Server.WaitAssertion(AssertHit);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyWaveHuntersFollowIntoStorage(bool wave)
    {
        EntityUid locker = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave, width: 29);
            locker = SEntMan.SpawnAttachedTo("TestMarchLocker", At(28));
            Assert.That(Server.System<SharedEntityStorageSystem>().AddToContents(_target, locker), Is.True);
            if (wave)
            {
                // The locker absorbs the normal slash hit. Dispatch must account for the minimum.
                Assert.That(Server.System<MarchHunterSystem>().TryWaveEntry(_grid, Drone, new Vector2i(28, 0),
                    [_target], 26, 26, 9, 87, null, false, out _), Is.True);
            }
            Server.System<SharedTransformSystem>().SetCoordinates(_hunter, At(20));
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Tracking, Is.EqualTo(wave));
            Assert.That(SComp<EntityStorageComponent>(locker).Contents.Contains(_target), Is.True);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<EntityStorageComponent>(locker).Contents.Contains(_target), Is.True);
            var damage = Server.System<DamageableSystem>();
            var dealt = damage.GetPositiveDamage(SEntity<DamageableComponent>(locker)).GetTotal().Float();
            Assert.That(dealt > 0, Is.EqualTo(wave));
            Assert.That(dealt % 4, Is.Zero);
            Assert.That(damage.GetPositiveDamage(SEntity<DamageableComponent>(_target)).DamageDict.ContainsKey("Slash"), Is.False);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(locker), Is.EqualTo(wave));
            if (wave)
                AssertHit();
            else
                Assert.That(Hunter.Target, Is.Null);
        });
    }

    [Test]
    public async Task SightAndMemoryDoNotTrackThroughWalls()
    {
        EntityUid wall = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor();
            wall = SEntMan.SpawnAttachedTo("TestMarchWall", At(4));
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.Null);
            SEntMan.DeleteEntity(wall);
        });
        await RunSeconds(0.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            SEntMan.SpawnAttachedTo("TestMarchWall", At(5));
            Server.System<SharedTransformSystem>().SetCoordinates(_target, At(7));
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            Assert.That(Hunter.Tracking, Is.False);
            Assert.That(Hunter.LastKnown, Is.EqualTo(At(8).Position));
            Server.System<SharedMapSystem>().SetPaused(_grid, true);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Server.System<SharedMapSystem>().SetPaused(_grid, false));
        await RunSeconds(0.2f);
        await Server.WaitAssertion(() => Assert.That(Hunter.Target, Is.EqualTo(_target), "Paused time must not consume memory."));
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Hunter.Target, Is.Null));
    }

    [Test]
    public async Task WaveApproachesEnclosedExplorerPromptly()
    {
        await Server.WaitAssertion(() =>
        {
            // A forward search can spend many ticks exploring cheap floor before paying
            // for a breach. From inside the box every possible approach needs one.
            SetUpCorridor(wave: true, width: 48, height: 48);
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(_hunter, At(12, 24));
            transform.SetCoordinates(_target, At(36, 24));
            for (var x = 35; x <= 37; x++)
            for (var y = 23; y <= 25; y++)
            {
                if (x != 36 || y != 24)
                    SEntMan.SpawnAttachedTo("TestMarchSlashProofBarrier", At(x, y));
            }
        });
        await RunTicksSync(12);
        await Server.WaitAssertion(() => Assert.That(Position.X, Is.GreaterThan(12.5f)));
    }

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public async Task CompareBreakTimeWithDetour(bool detour, bool weakened)
    {
        EntityUid barrier = default;
        await Server.WaitAssertion(() =>
        {
            // Going two tiles out of the way costs more than one swing but less than twenty.
            SetUpCorridor(height: detour ? 3 : 1);
            if (detour)
                SEntMan.SpawnAttachedTo("TestMarchWall", At(4, 1));
            barrier = SEntMan.SpawnAttachedTo("TestMarchBarrier", At(4));
            if (weakened)
            {
                var hit = new DamageSpecifier { DamageDict = { ["Slash"] = 195 } };
                Assert.That(Server.System<DamageableSystem>().TryChangeDamage(barrier, hit), Is.True);
            }
        });
        await RunSeconds(9);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(barrier), Is.EqualTo(!detour || weakened), $"Hunter at {Position}, target {Hunter.Target}");
            AssertHit();
        });
    }

    [TestCase(1, "TestMarchHelper", false, true)]
    [TestCase(1, "TestMarchWaveHunter", false, false)]
    [TestCase(1, "TestMarchHelper", true, false)]
    [TestCase(4, "TestMarchHelper", false, false)]
    public async Task WeighHelpAgainstCrowding(int allies, string newcomer, bool remove, bool joins)
    {
        EntityUid shared = default;
        EntityUid alternative = default;
        var pack = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave: true, height: 2);
            shared = SEntMan.SpawnAttachedTo("TestMarchBarrier", At(4));
            alternative = SEntMan.SpawnAttachedTo("TestMarchBarrier", At(4, 1));
            Server.System<SharedTransformSystem>().SetCoordinates(_hunter, At(3));
            pack.Add(_hunter);
            while (pack.Count < allies)
                pack.Add(SEntMan.SpawnAttachedTo(Drone, At(3)));
        });
        await RunSeconds(0.2f);
        var damage = Server.System<DamageableSystem>();
        float Taken(EntityUid uid) => damage.GetPositiveDamage(SEntity<DamageableComponent>(uid)).GetTotal().Float();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Taken(shared), Is.Positive);
            if (remove)
            {
                foreach (var member in pack)
                    SEntMan.DeleteEntity(member);
            }
            // Make the shorter, empty approach quicker than a solo breach. Helping one ally
            // beats that advantage, but the same route with four allies is too crowded.
            var hit = new DamageSpecifier { DamageDict = { ["Slash"] = 40 } };
            Assert.That(damage.TryChangeDamage(alternative, hit), Is.True);
            SEntMan.SpawnAttachedTo(newcomer, At(3, 1));
        });
        await RunSeconds(0.7f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Taken(alternative) == 40, Is.EqualTo(joins));
            if (joins)
                Assert.That(Taken(shared), Is.GreaterThan(40), "Both hunters should have landed hits.");
        });
    }

    [Test]
    public async Task PackSplitsBetweenOpenFlanks()
    {
        EntityUid other = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave: true, height: 3);
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(_target, At(8, 1));
            SEntMan.DeleteEntity(_hunter);
            _hunter = SEntMan.SpawnAttachedTo("TestMarchHelper", At(0, 1));
            for (var x = 2; x <= 6; x++)
                SEntMan.SpawnAttachedTo("TestMarchBarrier", At(x, 1));
            other = SEntMan.SpawnAttachedTo("TestMarchHelper", At(0, 1));
        });
        await RunSeconds(1.1f);
        await Server.WaitAssertion(() =>
        {
            var flank = SComp<TransformComponent>(other).LocalPosition;
            Assert.That(Position.X, Is.GreaterThan(2));
            Assert.That(flank.X, Is.GreaterThan(2));
            Assert.That(MathF.Abs(Position.Y - flank.Y), Is.GreaterThan(1.5f));
        });
    }

    [Test]
    public async Task ReplansAroundNewBarricade()
    {
        EntityUid barrier = default;
        await Server.WaitAssertion(() => SetUpCorridor(height: 2));
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Position.X, Is.GreaterThan(1));
            barrier = SEntMan.SpawnAttachedTo("TestMarchBarrier", At(5));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            AssertHit();
            var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(barrier));
            Assert.That(damage.Empty, Is.True);
        });
    }

    [Test]
    public async Task WaveFindsAnotherExplorerAcrossConnectedFloor()
    {
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave: true);
            var grid = SEntity<MapGridComponent>(_grid);
            var maps = Server.System<SharedMapSystem>();
            // Forgetting the first failed search when the second fails would alternate forever.
            foreach (var y in new[] { -2, 2 })
            {
                maps.SetTile(grid, new Vector2i(0, y), maps.GetTileRef(grid, Vector2i.Zero).Tile);
                SpawnExplorer(At(0, y));
            }
        });
        await RunSeconds(4);
        await Server.WaitAssertion(AssertHit);
    }

    [Test]
    public async Task WaveEntryRequiresLoadedRouteThroughLiveObstacles()
    {
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(width: 29);
            var hunters = Server.System<MarchHunterSystem>();
            var focus = new Vector2i(28, 0);
            var start = new Vector2i(2, 0);
            bool Find(out Vector2i site) =>
                hunters.TryWaveEntry(_grid, Drone, focus, [_target], 26, 26, 9, 87, start, true, out site);

            // The one possible entry starts beyond view on open floor.
            Assert.That(Find(out var entry), Is.True);
            Assert.That(entry, Is.EqualTo(start));
            SEntMan.SpawnAttachedTo("Airlock", At(16));
            var barrier = SEntMan.SpawnAttachedTo("TestMarchBarrier", At(10));
            Assert.That(Find(out entry), Is.True);
            Assert.That(entry, Is.EqualTo(start));
            SEntMan.RemoveComponent<DestructibleComponent>(barrier);
            Assert.That(Find(out _), Is.False);
            SEntMan.DeleteEntity(barrier);
            var immune = SEntMan.SpawnAttachedTo("TestMarchSlashProofBarrier", At(10));
            bool CanPassWithoutMinimum() => hunters.TryWaveEntry(_grid, "TestMarchHunter", focus,
                [_target], 26, 26, 9, 87, start, true, out _);
            Assert.That(CanPassWithoutMinimum(), Is.False, "A threshold is insufficient if the claws do no damage.");
            Assert.That(Find(out _), Is.True);
            Server.System<SharedTransformSystem>().Unanchor(immune);
            Assert.That(CanPassWithoutMinimum(), Is.False, "A loose barricade must still block the route.");
            Assert.That(Find(out _), Is.True);
            SEntMan.DeleteEntity(immune);
            var map = Server.System<SharedMapSystem>();
            var grid = SEntity<MapGridComponent>(_grid);
            var gap = new Vector2i(12, 0);
            map.SetTile(grid, gap, Tile.Empty);
            Assert.That(Find(out _), Is.False);
            Assert.That(map.GetTileRef(grid, gap).Tile.IsEmpty, Is.True);

            // The new route around the gap adds two steps. The old entry is now too far away.
            for (var x = 11; x <= 13; x++)
                map.SetTile(grid, new Vector2i(x, 1), map.GetTileRef(grid, focus).Tile);
            Assert.That(Find(out entry), Is.True);
            Assert.That(entry, Is.EqualTo(new Vector2i(4, 0)));
        });
    }

    [Test]
    public async Task WaveEntryRechecksVisibilityClearanceAndPackSpace()
    {
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(width: 21);
            var hunters = Server.System<MarchHunterSystem>();
            var focus = new Vector2i(10, 0);
            var left = new Vector2i(2, 0);
            var right = new Vector2i(18, 0);
            Server.System<SharedTransformSystem>().SetCoordinates(_target, At(10));
            bool Find(bool reuse, out Vector2i site) =>
                hunters.TryWaveEntry(_grid, Drone, focus, [_target], 8, 8, 4, 33, left, reuse, out site);

            Assert.That(Find(true, out _), Is.False, "Both approaches are in view.");
            SEntMan.SpawnAttachedTo("Airlock", At(6));
            SEntMan.SpawnAttachedTo("Airlock", At(14));
            Assert.That(Find(true, out var entry), Is.True);
            Assert.That(entry, Is.EqualTo(left));
            Assert.That(Find(false, out entry), Is.True);
            Assert.That(entry, Is.EqualTo(right));

            // The scout is first too close to the right entry behind a door, then in sight of it.
            var scout = SEntMan.SpawnAttachedTo("MobHuman", At(13));
            Assert.That(hunters.TryWaveEntry(_grid, Drone, focus, [_target, scout],
                8, 8, 6, 33, right, true, out entry), Is.True);
            Assert.That(entry, Is.EqualTo(left));
            Server.System<SharedTransformSystem>().SetCoordinates(scout, At(16));
            Assert.That(hunters.TryWaveEntry(_grid, Drone, focus, [_target, scout],
                8, 8, 1, 33, right, true, out entry), Is.True);
            Assert.That(entry, Is.EqualTo(left));

            SEntMan.DeleteEntity(scout);
            // The hunter on tile zero and the door on six bound this pocket of hidden floor.
            var pack = hunters.WavePack(_grid, left, [_target], 4, 8);
            Assert.That(pack[0], Is.EqualTo(left));
            Assert.That(pack, Is.EquivalentTo(new Vector2i[]
                { (1, 0), (2, 0), (3, 0), (4, 0), (5, 0) }));
            SEntMan.SpawnAttachedTo("TestMarchBarrier", At(2));
            Assert.That(hunters.WavePack(_grid, left, [_target], 4, 2), Is.Empty);
            Assert.That(Find(true, out entry), Is.True);
            Assert.That(entry, Is.EqualTo(right));
        });
    }

    [Test]
    public async Task RemovingHunterStopsMovement()
    {
        await Server.WaitAssertion(() => SetUpCorridor());
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var mover = SComp<InputMoverComponent>(_hunter);
            Assert.That(mover.CurTickSprintMovement, Is.Not.EqualTo(Vector2.Zero));
            SEntMan.RemoveComponent<MarchHunterComponent>(_hunter);
            Assert.That(mover.CurTickSprintMovement, Is.EqualTo(Vector2.Zero));
        });
    }

    [Test]
    public async Task DawnForgetsWaveTrailUntilFreshSighting()
    {
        EntityUid wall = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave: true, height: 2);
            wall = SEntMan.SpawnAttachedTo("TestMarchWall", At(5));
        });
        await RunSeconds(0.35f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            Server.System<MarchHunterSystem>().EndWave(_hunter);
            Assert.That(Hunter.Relentless, Is.False);
            Assert.That(Hunter.Tracking, Is.False);
            Assert.That(Hunter.Target, Is.Null);
            Assert.That(Hunter.LastKnown, Is.EqualTo(Vector2.Zero));
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.Null);
            SEntMan.DeleteEntity(wall);
        });
        await RunSeconds(0.35f);
        await Server.WaitAssertion(() => Assert.That(Hunter.Target, Is.EqualTo(_target)));
    }

    [Test]
    public async Task WavePursuesBeyondSightAndPriesDoor()
    {
        EntityUid door = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor(wave: true, width: 30);
            door = SEntMan.SpawnAttachedTo("Airlock", At(4));
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<DoorComponent>(door), Is.True));
        await Server.WaitAssertion(AssertHit);
    }
}
