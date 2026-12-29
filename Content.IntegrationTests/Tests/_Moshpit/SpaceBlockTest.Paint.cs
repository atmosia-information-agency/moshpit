#nullable enable
using System.Linq;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.Items;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Research.Prototypes;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task PaintAndRestoreWornGear()
    {
        var ticker = Server.System<ServerGameTicker>();
        var lathe = Server.System<LatheSystem>();
        ProtoId<LatheRecipePrototype> recipe = "SpaceBlockPaintSprayer";
        await Server.WaitAssertion(() =>
        {
            var ordinary = SEntMan.Spawn("Autolathe");
            Assert.That(lathe.TryGetAvailableRecipes(ordinary, out var recipes), Is.True);
            Assert.That(recipes, Does.Not.Contain(recipe));
            SEntMan.DeleteEntity(ordinary);
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            var grid = Match.Base(Local.Team).Grid;
            var machine = SEntMan.AllEntities<SpaceBlockLatheComponent>().Single(e =>
                Prototype(e.Owner) == "MoshpitSpaceBlockToolLathe" && SComp<TransformComponent>(e.Owner).GridUid == grid).Owner;
            Assert.That(SProtoMan.Index(recipe).Materials, Is.Empty);
            Assert.That(lathe.TryAddToQueue(machine, SProtoMan.Index(recipe), 1), Is.True);
            Assert.That(lathe.TryStartProducing(machine), Is.True);
        });
        await RunTicksSync(160);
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
            var player = Client.ResolveDependency<ISharedPlayerManager>().LocalSession!.AttachedEntity!.Value;
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.TryGetLayer(player, "jumpsuit-0", out var fabric, false), Is.True);
            Assert.That(fabric!.Color, Is.EqualTo(color));
            Assert.That(sprites.TryGetLayer(player, "jumpsuit-1", out var trim, false), Is.True);
            Assert.That(trim!.Color, Is.EqualTo(Color.White));
        }
        await Server.WaitAssertion(() =>
        {
            sprayer = SEntMan.AllEntities<SpaceBlockPaintSprayerComponent>().Single().Owner;
            var body = Local.Body!.Value;
            Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(body, sprayer), Is.True);
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(body, "jumpsuit", out var clothing), Is.True);
            uniform = clothing!.Value;
            original = SComp<ItemTintComponent>(uniform).Color!.Value;
            painted = SpaceBlockLoadoutSystem.TeamColor("SpaceBlockLight", Local.Team);
            SComp<SpaceBlockPaintSprayerComponent>(sprayer).Shade = "SpaceBlockLight";
            Spray();
            Assert.That(SComp<ItemTintComponent>(uniform).Paint, Is.EqualTo(painted));
        });
        await RunTicksSync(25);
        await Client.WaitAssertion(() => Check(painted));
        await Server.WaitAssertion(() =>
        {
            SComp<SpaceBlockPaintSprayerComponent>(sprayer).Shade = null;
            Spray();
            Assert.That(SComp<ItemTintComponent>(uniform).Paint, Is.Null);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => Check(original));
    }
}
