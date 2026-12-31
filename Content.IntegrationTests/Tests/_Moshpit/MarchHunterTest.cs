#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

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
            sight: 10
            scanInterval: 0.1
            memory: 2
          - type: MovementSpeedModifier
            baseSprintSpeed: 4
          - type: MeleeWeapon
            attackRate: 4
            damage:
              types:
                Slash: 10
        - type: entity
          id: TestMarchWaveHunter
          parent: TestMarchHunter
          components:
          - type: MarchHunter
            relentless: true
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
        """;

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
        _target = SEntMan.SpawnAttachedTo("MobHuman", At(width - 1));
        SEntMan.AddComponent<LongMarchStatusComponent>(_target);
        _hunter = SEntMan.SpawnAttachedTo(wave ? "TestMarchWaveHunter" : "TestMarchHunter", At(0));
        Assert.That(SEntMan.HasComponent<HTNComponent>(_hunter), Is.False);
        Assert.That(SEntMan.HasComponent<GhostRoleComponent>(_hunter), Is.False);
    }

    private void AssertHit()
    {
        var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(_target));
        Assert.That(damage.DamageDict.ContainsKey("Slash"), Is.True, $"Hunter at {Position}, target {Hunter.Target}");
    }

    [Test]
    public async Task SightAndMemoryDoNotTrackThroughWalls()
    {
        EntityUid wall = default;
        await Server.WaitAssertion(() =>
        {
            SetUpCorridor();
            wall = SEntMan.SpawnAttachedTo("WallSolid", At(4));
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
            SEntMan.SpawnAttachedTo("WallSolid", At(5));
            Server.System<SharedTransformSystem>().SetCoordinates(_target, At(7));
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hunter.Target, Is.EqualTo(_target));
            Assert.That(Hunter.Tracking, Is.False);
            Assert.That(Hunter.LastKnown, Is.EqualTo(At(8).Position));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Hunter.Target, Is.Null));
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
                SEntMan.SpawnAttachedTo("WallSolid", At(4, 1));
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
            // The closer explorer is on an isolated tile across a gap in the loaded floor.
            maps.SetTile(grid, new Vector2i(0, 2), maps.GetTileRef(grid, Vector2i.Zero).Tile);
            var isolated = SEntMan.SpawnAttachedTo("MobHuman", At(0, 2));
            SEntMan.AddComponent<LongMarchStatusComponent>(isolated);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(AssertHit);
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
