#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class MarchFloorTrapTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Traps = """
        - type: entity
          id: TestMarchTrapRunner
          parent: MobXenoRunner
          components:
          - type: MarchHunter
            relentless: true
          - type: MovementSpeedModifier
            baseSprintSpeed: 6
        - type: entity
          id: TestMarchTrapDrone
          parent: MobXenoDrone
          components:
          - type: MarchHunter
            relentless: true
        - type: entity
          id: TestMarchSnareSlowdown
          parent: StatusEffectSlowdown
          components:
          - type: MovementModStatusEffect
            sprintSpeedModifier: 0.4
        - type: entity
          id: TestMarchSnare
          parent: MarchCableSnare
          components:
          - type: MarchFloorTrap
            slowdown: TestMarchSnareSlowdown
            slowDuration: 1.5
            resetTime: 0.5
        - type: entity
          id: TestMarchDebris
          parent: MarchSharpDebris
          components:
          - type: MarchFloorTrap
            damage:
              types:
                Piercing: 8
        """;

    private EntityCoordinates At(int x) => new(MapData.Grid, x + 0.5f, 0.5f);

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await AddGravity();
        await AddAtmosphere();
        await Server.WaitPost(() =>
        {
            var floor = new Tile(TileMan[Plating].TileId);
            for (var x = 2; x < 15; x++)
                MapSystem.SetTile(MapData.Grid, new Vector2i(x, 0), floor);
            SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer);
            TargetCoords = SEntMan.GetNetCoordinates(At(1));
        });
        await RunTicks(5);
    }

    [Test]
    public async Task TrapRequiresAnActiveExplorerAndAnUnoccupiedTile()
    {
        await Server.WaitAssertion(() =>
        {
            var placement = new MarchBarricadePlacement();
            bool CanBuild() => placement.Condition(SPlayer, At(1), Direction.South);
            var status = SComp<LongMarchStatusComponent>(SPlayer);
            status.Waiting = true;
            Assert.That(CanBuild(), Is.False);
            status.Waiting = false;
            Assert.That(CanBuild());
            SEntMan.SpawnAttachedTo("MobHuman", At(1));
            Assert.That(CanBuild(), Is.False);
        });
    }

    [Test]
    public async Task RunnerCrossesTwoSnaresWithoutStackingOrExtending()
    {
        EntityUid runner = default, first = default, second = default;
        await Server.WaitPost(() =>
        {
            first = SEntMan.SpawnAttachedTo("TestMarchSnare", At(10));
            second = SEntMan.SpawnAttachedTo("TestMarchSnare", At(8));
            runner = SEntMan.SpawnAttachedTo("TestMarchTrapRunner", At(13));
        });
        await RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ItemToggleSys.IsActivated(first), Is.False);
            Assert.That(ItemToggleSys.IsActivated(second), Is.False);
            Assert.That(SComp<MovementSpeedModifierComponent>(runner).CurrentSprintSpeed, Is.EqualTo(2.4f).Within(0.01));
        });
        await RunSeconds(0.8f);
        await Server.WaitAssertion(() =>
            Assert.That(SComp<MovementSpeedModifierComponent>(runner).CurrentSprintSpeed, Is.EqualTo(6)));
    }

    private float Piercing(EntityUid mob) => Server.System<DamageableSystem>()
        .GetPositiveDamage(SEntity<DamageableComponent>(mob)).DamageDict.GetValueOrDefault("Piercing").Float();

    [Test]
    public async Task OverlappingDronesSpendOneStripOnce()
    {
        EntityUid a = default, b = default, trap = default;
        await Server.WaitPost(() =>
        {
            trap = SEntMan.SpawnAttachedTo("TestMarchDebris", At(6));
            a = SEntMan.SpawnAttachedTo("TestMarchTrapDrone", At(6));
            b = SEntMan.SpawnAttachedTo("TestMarchTrapDrone", At(6));
        });
        await RunTicks(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ItemToggleSys.IsActivated(trap), Is.False);
            Assert.That(new[] { Piercing(a), Piercing(b) }, Is.EquivalentTo(new[] { 0f, 8f }));
        });
    }

    [Test]
    public async Task ExplorerTriggersDebris()
    {
        await SpawnTarget("TestMarchDebris");
        await Move(DirectionFlag.East, 0.4f);
        await Server.WaitAssertion(() => Assert.That(Piercing(SPlayer), Is.EqualTo(8)));
    }

    [Test]
    public async Task RepeatedResetKeepsProgressAndCanRetryAfterCancellation()
    {
        await SpawnTarget("TestMarchSnare");
        var trap = STarget!.Value;
        await Activate();
        Assert.That(ItemToggleSys.IsActivated(trap), Is.False);
        await Activate(awaitDoAfters: false);
        var reset = ActiveDoAfters.Single().Id;
        await Activate(awaitDoAfters: false);
        Assert.That(ActiveDoAfters.Single().Id, Is.EqualTo(reset));
        await CancelDoAfters();
        Assert.That(ItemToggleSys.IsActivated(trap), Is.False);
        await Activate();
        Assert.That(ItemToggleSys.IsActivated(trap));
    }

    [Test]
    public async Task ExplorerResetsTriggeredSnareByHand()
    {
        await SpawnTarget("TestMarchSnare");
        await Move(DirectionFlag.East, 0.3f);
        var trap = STarget!.Value;
        Assert.That(ItemToggleSys.IsActivated(trap), Is.False);
        await Activate(awaitDoAfters: false);
        Assert.That(ItemToggleSys.IsActivated(trap), Is.False);
        await AwaitDoAfters();
        Assert.That(ItemToggleSys.IsActivated(trap), Is.True);
    }
}
