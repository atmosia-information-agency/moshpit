#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Construction.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Gravity;
using Content.Shared.Input;
using Content.Shared.Physics;
using Content.Shared.Prying.Systems;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wieldable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using SpriteSystem = Robust.Client.GameObjects.SpriteSystem;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class MarchBarricadeTest : InteractionTest
{
    // Separate cost, build time and salvage time so a fixed price or a reused timer cannot pass.
    [TestPrototypes]
    private const string Prototypes = """
        - type: constructionGraph
          id: TestMarchGate
          graph:
          - node: start
            edges:
            - to: gate
              steps:
              - material: Steel
                amount: 7
                doAfter: 1.5
          - node: gate
            entity: TestMarchGate

        - type: construction
          parent: BaseMarchBarricade
          id: TestMarchGate
          graph: TestMarchGate
          targetNode: gate

        - type: entity
          id: TestMarchGate
          parent: MarchSteelGate
          components:
          - type: Construction
            graph: TestMarchGate
            node: gate
          - type: MarchBarricade
            salvageTime: 0.75
            salvageTool: Prying
          - type: Destructible
            thresholds:
            - trigger: !type:DamageTrigger
                damage: 35
              behaviors:
              - !type:DoActsBehavior
                acts: [Destruction]

        - type: entity
          id: TestMarchBreachDrone
          parent: MobXenoDrone
          components:
          - type: MarchHunter
            sight: 6
            scanInterval: 0.1
          - type: MeleeWeapon
            attackRate: 1
            damage:
              types:
                Slash: 7

        - type: entity
          id: TestMarchThrustSpear
          parent: Spear
          components:
          - type: MeleeWeapon
            attackRate: 1
            range: 1.25
            angle: 0
          - type: MarchSpear
            reach: 2.375
        """;

    private const string Gate = "TestMarchGate";
    protected override string PlayerPrototype => "MobHuman";
    private NetCoordinates Beyond => new(TargetCoords.NetEntity, TargetCoords.Position + Vector2.UnitX);

    private async Task Explorer()
    {
        await AddAtmosphere();
        await Server.WaitPost(() => SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer));
        await RunTicks(5);
    }

    private bool Damaged(EntityUid uid) => !Server.System<DamageableSystem>()
        .GetPositiveDamage(SEntity<DamageableComponent>(uid)).Empty;

    private void Hit(EntityUid uid)
    {
        var hit = new DamageSpecifier { DamageDict = { ["Slash"] = 1 } };
        Assert.That(Server.System<DamageableSystem>().TryChangeDamage(uid, hit));
    }

    [Test]
    public async Task ServerRechecksExplorerAndSiteBeforeSpawning()
    {
        await Server.WaitAssertion(() => Assert.That(SConstruction.CanPlaceConstruction(SPlayer,
            SProtoMan.Index<ConstructionPrototype>(Gate), SEntMan.GetCoordinates(TargetCoords), Direction.South), Is.False));
        await Explorer();
        await PlaceInHands("Steel", 7);
        await StartConstruction(Gate);
        await Interact(false);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        await Spawn("MobHuman");
        await RunSeconds(1.7f);
        Assert.That(SEntMan.AllEntities<MarchBarricadeComponent>().Any(), Is.False);
        Assert.That(SEntMan.AllEntities<StackComponent>().Single(e => e.Comp.StackTypeId == "Steel").Comp.Count,
            Is.EqualTo(7));
    }

    [Test]
    public async Task HandBuildAndSalvage()
    {
        await Explorer();
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        var menu = GetWindow<ConstructionMenu>();
        await Client.WaitAssertion(() =>
        {
            menu.ResetRecipeFilters();
            Assert.That(menu.TrySelectListViewButton(Gate));
            menu.Close();
        });
        await PlaceInHands("Steel", 7);
        await StartConstruction(Gate);
        await Interact(false);
        Assert.That(ActiveDoAfters.Single().Args.Delay.TotalSeconds, Is.EqualTo(1.5));
        await AwaitDoAfters();
        await CheckTargetChange();
        AssertPrototype(Gate);
        var piece = STarget!.Value;
        Assert.That(SEntMan.AllEntities<StackComponent>().Any(e => e.Comp.StackTypeId == "Steel"), Is.False);
        await StartConstruction(Gate, false);
        await PlaceInHands("Crowbar");
        await Interact(false);
        Assert.That(ActiveDoAfters.Single().Args.Delay.TotalSeconds, Is.EqualTo(0.75));
        await Server.WaitAssertion(() =>
        {
            var other = SEntMan.SpawnAtPosition("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.AddComponent<LongMarchStatusComponent>(other);
            var tool = SEntMan.SpawnAtPosition("Crowbar", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickup(other, tool));
            InteractSys.UserInteraction(other, SEntMan.GetCoordinates(TargetCoords), piece);
            Assert.That(SComp<MarchBarricadeComponent>(piece).Salvage, Is.EqualTo(ActiveDoAfters.Single().Id));
        });
        await AwaitDoAfters();
        Assert.That(SEntMan.Deleted(piece));
        Assert.That(SEntMan.AllEntities<StackComponent>().Single(e => e.Comp.StackTypeId == "Steel").Comp.Count,
            Is.EqualTo(7));
    }

    [Test]
    public async Task GateRejectsUnauthorizedUseAndOccupantsAndKeepsDamage()
    {
        var gate = await SpawnTarget(Gate);
        var uid = ToServer(gate);
        bool Raised() => (Server.System<SharedPhysicsSystem>().GetHardCollision(uid).Layer & (int) CollisionGroup.MobMask) != 0;
        string? closed = null;
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SpriteSystem>().TryGetLayer(ToClient(gate), MarchGateVisuals.Lowered, out var layer, false));
            closed = layer!.State.Name;
        });
        await Activate();
        Assert.That(Raised());
        await PlaceInHands("Crowbar");
        await Interact();
        Assert.That(SEntMan.EntityExists(uid));
        await Explorer();
        await Interact(false);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        await Server.WaitAssertion(() => Hit(uid));
        await RunSeconds(1);
        Assert.That(SEntMan.EntityExists(uid));
        await DeleteHeldEntity();
        await Activate();
        Assert.That(Raised(), Is.False);
        await Client.WaitAssertion(() =>
        {
            var clientGate = ToClient(gate);
            Assert.That(Client.System<SharedPhysicsSystem>().GetHardCollision(clientGate).Layer, Is.Zero);
            Assert.That(Client.System<SpriteSystem>().TryGetLayer(clientGate, MarchGateVisuals.Lowered, out var layer, false));
            Assert.That(layer!.State.Name, Is.Not.EqualTo(closed));
        });
        var occupant = await Spawn("MobHuman");
        await Activate();
        Assert.That(Raised(), Is.False);
        await Delete(occupant);
        await Activate();
        Assert.That(Raised());
        Assert.That(Damaged(uid));
        await PlaceInHands("Crowbar");
        await Interact();
        Assert.That(SEntMan.Deleted(uid));
        Assert.That(SEntMan.AllEntities<StackComponent>().Single(e => e.Comp.StackTypeId == "Steel").Comp.Count,
            Is.EqualTo(6));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DroneBreachesOnlyRaisedGate(bool raised)
    {
        await Explorer();
        await SetTile(Plating, Beyond, MapData.Grid);
        var piece = ToServer(await SpawnTarget(Gate));
        if (!raised)
            await Activate();
        await Server.WaitAssertion(() =>
        {
            var gravity = SEntMan.EnsureComponent<GravityComponent>(MapData.Grid.Owner);
            gravity.Enabled = gravity.Inherent = true;
            var hunter = SEntMan.SpawnAtPosition("TestMarchBreachDrone", SEntMan.GetCoordinates(Beyond));
            InteractSys.InteractionActivate(hunter, piece);
            Server.System<PryingSystem>().TryPry(piece, hunter, out var pry, hunter);
            Assert.That(pry, Is.Null);
        });
        await RunSeconds(1.5f);
        if (!raised)
        {
            Assert.That(Damaged(piece), Is.False);
            Assert.That(Damaged(SPlayer));
            return;
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(Damaged(piece));
            Assert.That(Server.System<SharedPhysicsSystem>().GetHardCollision(piece).Layer, Is.Not.Zero);
            Assert.That(Damaged(SPlayer), Is.False);
        });
        await RunSeconds(6);
        Assert.That(SEntMan.Deleted(piece));
        Assert.That(SEntMan.AllEntities<StackComponent>().Any(e => e.Comp.StackTypeId == "Steel"), Is.False);
    }

    [TestCase(2.375f, true)]
    [TestCase(2.4375f, false)]
    public async Task WieldedHeavyThrustReachesInTheOpen(float distance, bool inReach)
    {
        await Explorer();
        await SetTile(Plating, Beyond, MapData.Grid);
        // Both rays clip the fixture, but only the first target's center is in reach, exactly at the limit.
        var position = new NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + Vector2.UnitX * distance);
        var victim = await SpawnTarget("MobHuman", position);
        var spear = await PlaceInHands("TestMarchThrustSpear");
        await SetCombatMode(true);
        await RunSeconds(1.5f);
        await Swing();
        Assert.That(Damaged(ToServer(victim)), Is.False);
        await Server.WaitAssertion(() => Assert.That(Server.System<SharedWieldableSystem>().TryWield(ToServer(spear), SPlayer)));
        await RunSeconds(1.5f);
        await Swing();
        Assert.That(Damaged(ToServer(victim)), Is.EqualTo(inReach));

        async Task Swing()
        {
            await Client.WaitPost(() =>
            {
                var melee = Client.System<Content.Client.Weapons.Melee.MeleeWeaponSystem>();
                var weapon = ToClient(spear);
                melee.ClientHeavyAttack(CPlayer, CEntMan.GetCoordinates(Beyond), weapon, CComp<MeleeWeaponComponent>(weapon));
            });
            await RunTicks(10);
        }
    }

    [Test]
    public async Task OnlyWieldedLightThrustCrossesLowBarricade()
    {
        await Explorer();
        await SetTile(Plating, Beyond, MapData.Grid);
        var cover = await Spawn(Gate);
        var victim = await SpawnTarget("MobHuman", Beyond);
        await PlaceInHands("Crowbar");
        await RunSeconds(1);
        await AttemptLightAttack(victim);
        Assert.That(Damaged(ToServer(victim)), Is.False);
        await RunSeconds(1.5f);
        await AttemptLightAttack(cover);
        Assert.That(Damaged(ToServer(cover)));
        var spear = await PlaceInHands("TestMarchThrustSpear");
        await RunSeconds(1);
        await AttemptLightAttack(victim);
        Assert.That(Damaged(ToServer(victim)), Is.False);
        await Server.WaitAssertion(() => Assert.That(Server.System<SharedWieldableSystem>().TryWield(ToServer(spear), SPlayer)));
        await SetCombatMode(true);
        await RunSeconds(1.5f);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new HeavyAttackEvent(spear, [victim], Beyond)));
        await RunSeconds(1.5f);
        Assert.That(Damaged(ToServer(victim)), Is.False);
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new LightAttackEvent(victim, spear, Beyond)));
        await RunTicks(10);
        Assert.That(Damaged(ToServer(victim)));
    }

    [Test]
    public async Task DiagonalThrustCannotBypassTwoSectionsOrTheModeRestriction()
    {
        await AddAtmosphere();
        var corner = new NetCoordinates(TargetCoords.NetEntity, TargetCoords.Position + Vector2.UnitY);
        var diagonal = new NetCoordinates(Beyond.NetEntity, Beyond.Position + Vector2.UnitY);
        await SetTile(Plating, corner, MapData.Grid);
        await SetTile(Plating, diagonal, MapData.Grid);
        await Spawn(Gate);
        var victim = await SpawnTarget("MobHuman", diagonal);
        var spear = await PlaceInHands("TestMarchThrustSpear");
        await Server.WaitAssertion(() => Assert.That(Server.System<SharedWieldableSystem>().TryWield(ToServer(spear), SPlayer)));
        await RunSeconds(1.5f);
        await AttemptLightAttack(victim);
        Assert.That(Damaged(ToServer(victim)), Is.False);
        await Server.WaitPost(() => SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer));
        var extra = await Spawn(Gate, corner);
        await RunSeconds(1.5f);
        await AttemptLightAttack(victim);
        Assert.That(Damaged(ToServer(victim)), Is.False);
        await Delete(extra);
        await RunSeconds(1.5f);
        await AttemptLightAttack(victim);
        Assert.That(Damaged(ToServer(victim)));
    }

    [TestCase("WallSolid", false)]
    [TestCase("Window", false)]
    [TestCase("Barricade", false)]
    [TestCase("TableWood", true)]
    public async Task WieldedSpearRespectsSolidCover(string prototype, bool canHit)
    {
        await Explorer();
        await SetTile(Plating, Beyond, MapData.Grid);
        await Spawn(prototype);
        var victim = await SpawnTarget("MobHuman", Beyond);
        var spear = await PlaceInHands("TestMarchThrustSpear");
        await Server.WaitAssertion(() => Assert.That(Server.System<SharedWieldableSystem>().TryWield(ToServer(spear), SPlayer)));
        await RunSeconds(1.5f);
        await AttemptLightAttack(victim);
        Assert.That(Damaged(ToServer(victim)), Is.EqualTo(canHit));
    }

    [Test]
    public async Task PistolBulletClearsClosedGate()
    {
        await Explorer();
        await SetTile(Plating, Beyond, MapData.Grid);
        var gate = await Spawn(Gate);
        var victim = await SpawnTarget("MobHuman", Beyond);
        await Server.WaitPost(() =>
        {
            var bullet = SEntMan.SpawnAtPosition("BulletPistol", SEntMan.GetCoordinates(PlayerCoords));
            SGun.ShootProjectile(bullet, Vector2.UnitX, Vector2.Zero, null, SPlayer);
        });
        await RunTicks(15);
        Assert.That(Damaged(ToServer(victim)));
        Assert.That(Damaged(ToServer(gate)), Is.False);
    }
}
