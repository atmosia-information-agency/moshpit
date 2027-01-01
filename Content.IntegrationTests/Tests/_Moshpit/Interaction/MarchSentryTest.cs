#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Destructible;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using SpriteSystem = Robust.Client.GameObjects.SpriteSystem;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class MarchSentryTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestMarchSentryKit
          parent: MarchSentryKit
          components:
          - type: MarchSentryKit
            sentry: TestMarchSentry
        - type: entity
          id: TestMarchSentry
          parent: MarchSentry
          components:
          - type: MarchSentry
            range: 5
            arc: 60
            scanInterval: 0.1
          - type: Gun
            fireRate: 1
        - type: entity
          id: TestMarchSentryMagazine
          parent: MagazinePistol
          components:
          - type: BallisticAmmoProvider
            capacity: 3
        - type: entity
          id: TestMarchSentryTarget
          parent: MobXenoRunner
          components:
          - type: MarchHunter
            sight: 6
            scanInterval: 0.1
            memory: 1
        - type: entity
          id: TestMarchSentryLowCover
          parent: BaseStructure
          components:
          - type: Fixtures
            fixtures:
              fix1:
                shape: !type:PhysShapeAabb
                  bounds: "-0.45,-0.45,0.45,0.45"
                layer: [MidImpassable, LowImpassable, InteractImpassable]
        """;

    private async Task<EntityUid> Deploy()
    {
        await AddAtmosphere();
        var kit = ToServer(await PlaceInHands("TestMarchSentryKit"));
        await Interact();
        Assert.That(SEntMan.EntityExists(kit), Is.False);
        var sentry = await FindEntity("TestMarchSentry");
        Target = SEntMan.GetNetEntity(sentry);
        await RunTicks(5);
        Assert.That(SComp<TransformComponent>(sentry).Anchored, Is.True);
        Assert.That(SComp<TransformComponent>(sentry).LocalRotation.GetDir(), Is.EqualTo(Direction.East));
        Assert.That(SGun.GetAmmoCount(sentry), Is.Zero);
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        return sentry;
    }

    private async Task CheckEmptyIndicator(bool empty)
    {
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.TryGetLayer(CTarget!.Value, "empty", out var indicator, false), Is.True);
            Assert.That(indicator!.Visible, Is.EqualTo(empty));
        });
    }

    [Test]
    public async Task OccupiedFloorRejectsPreviewAndKeepsKit()
    {
        await AddAtmosphere();
        var kit = ToServer(await PlaceInHands("TestMarchSentryKit"));
        var occupant = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(5);

        bool Preview()
        {
            var cursor = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(TargetCoords));
            return Client.System<MarchSentryPlacementSystem>().TryGetPlacement(CPlayer, cursor, out _, out _);
        }

        await Client.WaitAssertion(() => Assert.That(Preview(), Is.False));
        await Interact();
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(kit));
        await Delete(occupant);
        await Client.WaitAssertion(() => Assert.That(Preview(), Is.True));
        await Interact();
        Assert.That(SEntMan.EntityExists(kit), Is.False);
    }

    [Test]
    public async Task SwitchEjectionAndDestructionPreserveMagazine()
    {
        var sentry = await Deploy();
        await Activate();
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        await CheckEmptyIndicator(true);
        var magazine = ToServer(await PlaceInHands("TestMarchSentryMagazine"));
        await Interact();
        Assert.That(SGun.GetAmmoCount(sentry), Is.EqualTo(3));
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        await Activate();
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.True);
        await CheckEmptyIndicator(false);
        await Activate();
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        await Activate();
        await Interact(altInteract: true);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(magazine));
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        await CheckEmptyIndicator(true);
        await Interact();
        Assert.That(SGun.GetAmmoCount(sentry), Is.EqualTo(3));
        await Server.WaitPost(() =>
        {
            ProtoId<DamageTypePrototype> blunt = "Blunt";
            var threshold = Server.System<DestructibleSystem>().DestroyedAt(sentry);
            var hit = new DamageSpecifier(SProtoMan.Index(blunt), threshold);
            Server.System<DamageableSystem>().TryChangeDamage(sentry, hit, ignoreResistances: true);
        });
        await RunTicks(5);
        Assert.That(SEntMan.EntityExists(sentry), Is.False);
        Assert.That(Server.System<MarchSentryPlacementSystem>().TryGetPlacement(SPlayer,
            Transform.ToMapCoordinates(SEntMan.GetCoordinates(TargetCoords)), out _, out _), Is.True);
        Assert.That(await FindEntity("TestMarchSentryMagazine", LookupFlags.Uncontained), Is.EqualTo(magazine));
        Assert.That(SGun.GetAmmoCount(magazine), Is.EqualTo(3));
    }

    [Test]
    public async Task FoldLoadedSentryAndAimAgain()
    {
        var sentry = await Deploy();
        var magazine = ToServer(await PlaceInHands("TestMarchSentryMagazine"));
        await Interact();
        await Activate();
        var destination = SEntMan.GetCoordinates(PlayerCoords).Offset(Vector2.UnitY);
        await SetTile(Plating, SEntMan.GetNetCoordinates(destination), MapData.Grid);
        var damage = Server.System<DamageableSystem>();
        var verbs = Server.System<SharedVerbSystem>();
        void Fold()
        {
            var verb = verbs.GetLocalVerbs(sentry, SPlayer, typeof(Verb))
                .Single(v => v.Text == Loc.GetString("long-march-fold-machine"));
            verbs.ExecuteVerb(verb, SPlayer, sentry);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        }

        await Server.WaitAssertion(() =>
        {
            SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer);
            ProtoId<DamageTypePrototype> blunt = "Blunt";
            var hit = new DamageSpecifier(SProtoMan.Index(blunt), 5);
            Assert.That(damage.TryChangeDamage(sentry, hit, ignoreResistances: true));
            Fold();
            Assert.That(damage.TryChangeDamage(SPlayer, hit, ignoreResistances: true));
            Assert.That(ActiveDoAfters, Is.Empty);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ItemToggleSys.IsActivated(sentry));
            Assert.That(SComp<TransformComponent>(sentry).Anchored);
            Fold();
        });
        await AwaitDoAfters();
        var kit = HandSys.GetActiveItem(SPlayer)!.Value;
        Assert.That(SComp<MarchSentryKitComponent>(kit).Sentry.Id, Is.EqualTo("TestMarchSentry"));
        Assert.That(SComp<LongMarchMachineKitComponent>(kit).Slot.ContainedEntity, Is.EqualTo(sentry));
        Assert.That(SComp<MetaDataComponent>(sentry).EntityPaused);
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);

        await Interact(null, PlayerCoords);
        Assert.That(SComp<LongMarchMachineKitComponent>(kit).Slot.ContainedEntity, Is.EqualTo(sentry));
        await Interact(null, destination);
        await RunTicks(5);
        Assert.That(SEntMan.EntityExists(kit), Is.False);
        Assert.That(SComp<MetaDataComponent>(sentry).EntityPaused, Is.False);
        Assert.That(SComp<TransformComponent>(sentry).Anchored);
        Assert.That(SComp<TransformComponent>(sentry).LocalRotation.GetDir(), Is.EqualTo(Direction.North));
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        Assert.That(SGun.GetAmmoCount(sentry), Is.EqualTo(3));
        Assert.That(damage.GetPositiveDamage(SEntity<DamageableComponent>(sentry)).GetTotal().Float(), Is.EqualTo(5));
        await Interact(sentry, destination, altInteract: true);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(magazine));
    }

    [Test]
    public async Task HunterClawsDamageMount()
    {
        var sentry = await Deploy();
        var adjacent = SComp<TransformComponent>(sentry).Coordinates.Offset(Vector2.UnitX);
        await SetTile(Plating, SEntMan.GetNetCoordinates(adjacent), MapData.Grid);
        var hunter = await SpawnEntity("TestMarchSentryTarget", adjacent);
        await Server.WaitAssertion(() =>
        {
            SCombatMode.SetInCombatMode(hunter, true);
            Assert.That(SMelee.AttemptLightAttack(hunter, hunter, SComp<MeleeWeaponComponent>(hunter), sentry), Is.True);
            var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(sentry));
            Assert.That(damage.Empty, Is.False);
        });
    }

    [Test]
    public async Task OnlyShootsHuntersInLaneAndStopsWhenEmpty()
    {
        var sentry = await Deploy();
        var origin = SComp<TransformComponent>(sentry).Coordinates;
        for (var x = 1; x <= 4; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(new Vector2(x, 0))), MapData.Grid);
        await SetTile(Plating, SEntMan.GetNetCoordinates(origin.Offset(Vector2.UnitY)), MapData.Grid);
        await InteractUsing("TestMarchSentryMagazine");
        await Activate();
        await SpawnEntity("TestMarchSentryTarget", origin.Offset(Vector2.UnitY));
        var bystander = await SpawnEntity("MobHuman", origin.Offset(Vector2.UnitX));
        var wall = await SpawnEntity("WallSolid", origin.Offset(new Vector2(2, 0)));
        await SpawnEntity("TestMarchSentryLowCover", origin.Offset(new Vector2(3, 0)));
        var hunter = await SpawnEntity("TestMarchSentryTarget", origin.Offset(new Vector2(4, 0)));
        await RunTicks(30);
        Assert.That(SGun.GetAmmoCount(sentry), Is.EqualTo(3));
        await Delete(wall);
        await RunTicks((int) (0.25f / TickPeriod));
        Assert.That(SGun.GetAmmoCount(sentry), Is.EqualTo(2));
        float Piercing(EntityUid uid) => Server.System<DamageableSystem>()
            .GetPositiveDamage((uid, SComp<DamageableComponent>(uid))).DamageDict.GetValueOrDefault("Piercing").Float();
        Assert.That(Piercing(bystander), Is.Positive);
        await Delete(bystander);
        await RunTicks((int) (3 / TickPeriod));
        Assert.That(Piercing(hunter), Is.Positive);
        Assert.That(SGun.GetAmmoCount(sentry), Is.Zero);
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
        await CheckEmptyIndicator(true);
        await Interact(altInteract: true);
        await InteractUsing("TestMarchSentryMagazine");
        Assert.That(SGun.GetAmmoCount(sentry), Is.EqualTo(3));
        Assert.That(ItemToggleSys.IsActivated(sentry), Is.False);
    }
}
