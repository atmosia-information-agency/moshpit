#nullable enable
using System.Linq;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.Items;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Server.Materials;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestPrototypes]
    private const string PaintUniform = """
        - type: entity
          id: TestSpaceBlockPaintUniform
          parent: ClothingUniformBase
          components:
          - type: ItemTint
            layer: 1
          - type: Sprite
            sprite: Clothing/Uniforms/Jumpsuits/Color/color.rsi
            layers:
            - state: trinkets-icon
            - state: icon
          - type: Item
            inhandVisuals:
              left:
              - state: trinkets-inhand-left
                color: "#ffffff"
              - state: inhand-left
                color: "#ffffff"
          - type: Clothing
            sprite: Clothing/Uniforms/Jumpsuits/Color/color.rsi
            clothingVisuals:
              jumpsuit:
              - state: trinkets-equipped-INNERCLOTHING
              - state: equipped-INNERCLOTHING
        """;

    [Test]
    public async Task PaintAndRestoreWornGear()
    {
        var ticker = Server.System<ServerGameTicker>();
        var lathe = Server.System<LatheSystem>();
        bool MakesSprayer(ProtoId<LatheRecipePrototype> id) =>
            SProtoMan.Index(id).Result is { } result &&
            SProtoMan.Index(result).HasComp<SpaceBlockPaintSprayerComponent>(SEntMan.ComponentFactory);

        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        const float cooldownSeconds = 0.1f;
        EntityUid printer = default;
        EntityUid sprayer = default;
        EntityUid uniform = default;
        Color original = default;
        Color painted = default;
        void Spray()
        {
            var body = Local.Body!.Value;
            Assert.That(Server.System<SharedInteractionSystem>().InteractUsing(
                body, sprayer, uniform, SComp<TransformComponent>(body).Coordinates), Is.True);
        }
        void Check(Color color)
        {
            var player = Client.AttachedEntity!.Value;
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.TryGetLayer(player, "jumpsuit-1", out var fabric, false), Is.True);
            Assert.That(fabric!.Color, Is.EqualTo(color));
            Assert.That(sprites.TryGetLayer(player, "jumpsuit-0", out var trim, false), Is.True);
            Assert.That(trim!.Color, Is.EqualTo(Color.White));

            var clothing = ToClientUid(uniform);
            Assert.That(sprites.TryGetLayer(clothing, 1, out var item, false), Is.True);
            Assert.That(item!.Color, Is.EqualTo(color));
            var held = new GetInhandVisualsEvent(player, HandLocation.Left);
            CEntMan.EventBus.RaiseLocalEvent(clothing, held);
            Assert.That(held.Layers[1].Item2.Color, Is.EqualTo(color));
            Assert.That(held.Layers[0].Item2.Color, Is.EqualTo(Color.White));
        }
        await Server.WaitAssertion(() =>
        {
            var grid = Match.Base(Local.Team).Grid;
            var (machine, recipe) = (from latheEntity in SEntMan.AllEntities<LatheComponent>()
                                     where SComp<TransformComponent>(latheEntity.Owner).GridUid == grid
                                     from id in lathe.GetAvailableRecipes(latheEntity.Owner, latheEntity.Comp)
                                     where MakesSprayer(id)
                                     select (latheEntity, SProtoMan.Index(id))).First();
            printer = machine.Owner;
            machine.Comp.TimeMultiplier = 0;
            machine.Comp.MaterialUseMultiplier = 1;
            var materials = Server.System<MaterialStorageSystem>();
            foreach (var (material, amount) in recipe.Materials)
                Assert.That(materials.TryChangeMaterialAmount(printer, material.Id, amount), Is.True);
            Assert.That(lathe.TryAddToQueue(printer, recipe, 1), Is.True);
            var existing = SEntMan.AllEntities<SpaceBlockPaintSprayerComponent>().Select(e => e.Owner).ToHashSet();
            Assert.That(lathe.TryStartProducing(printer), Is.True);
            sprayer = SEntMan.AllEntities<SpaceBlockPaintSprayerComponent>().Single(e => !existing.Contains(e.Owner)).Owner;
            var body = Local.Body!.Value;
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(body, sprayer), Is.True);

            var inventory = Server.System<InventorySystem>();
            if (inventory.TryGetSlotEntity(body, "jumpsuit", out var issued))
                SEntMan.DeleteEntity(issued.Value);
            uniform = SSpawnAtPosition("TestSpaceBlockPaintUniform", SComp<TransformComponent>(body).Coordinates);
            Assert.That(inventory.TryEquip(body, uniform, "jumpsuit", force: true), Is.True);
            var paint = SComp<SpaceBlockPaintSprayerComponent>(sprayer);
            var shades = Server.System<SpaceBlockLoadoutSystem>().Catalog.Shades;
            var (shade, colors) = shades.OrderBy(pair => pair.Key == paint.Shade).First();
            painted = Local.Team == SpaceBlockTeam.Red ? colors.Red : colors.Blue;
            original = painted == Color.Red ? Color.Blue : Color.Red;
            Server.System<ItemTintSystem>().SetColor((uniform, SComp<ItemTintComponent>(uniform)), original);
            paint.Shade = shade;
            paint.Whitelist = new() { Components = ["ItemTint"] };
            paint.Blacklist = null;
            paint.Cooldown = TimeSpan.FromSeconds(cooldownSeconds);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => Check(original));
        await Server.WaitAssertion(() =>
        {
            Spray();
            var paint = SComp<SpaceBlockPaintSprayerComponent>(sprayer);
            Assert.That(SComp<ItemTintComponent>(uniform).Paint, Is.EqualTo(painted));
            Assert.That(paint.NextSpray, Is.EqualTo(SGameTiming.CurTime + paint.Cooldown));
            var mist = SEntMan.AllEntities<ItemTintComponent>().Single(e => Prototype(e.Owner) == paint.Mist.Id);
            Assert.That(mist.Comp.Color, Is.EqualTo(painted));
        });
        await RunSeconds(cooldownSeconds);
        await RunUntilSynced();
        await Client.WaitAssertion(() => Check(painted));
        await Server.WaitAssertion(() =>
        {
            SComp<SpaceBlockPaintSprayerComponent>(sprayer).Shade = null;
            Spray();
            Assert.That(SComp<ItemTintComponent>(uniform).Paint, Is.Null);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => Check(original));
        await Server.WaitPost(() => SEntMan.RemoveComponent<ItemTintComponent>(uniform));
        await RunUntilSynced();
        await Client.WaitAssertion(() => Check(Color.White));
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Owner;
            Assert.That(ticker.EndGameRule(rule), Is.True);
            Assert.That(lathe.TryGetAvailableRecipes(printer, out var recipes), Is.True);
            Assert.That(recipes!.Any(MakesSprayer), Is.False);
        });
    }
}
