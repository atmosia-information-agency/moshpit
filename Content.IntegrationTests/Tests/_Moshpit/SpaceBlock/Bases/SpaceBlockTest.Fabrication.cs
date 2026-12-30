#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Lathe.UI;
using Content.Moshpit.Server.Lathe;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.Scanning;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Server.Materials;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Research.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio.Sources;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestPrototypes]
    private const string FabricationPrototypes = """
        - type: entity
          id: TestSpaceBlockLathe
          parent: Autolathe
          components:
          - type: ApcPowerReceiver
            needsPower: false
          - type: FixedStarterMachine
          - type: MachineUiSound
            key: enum.LatheUiKey.Key
          - type: Lathe
            staticPacks: []
            dynamicPacks: [TestSpaceBlockResearch]
          - type: EmagLatheRecipes
            emagStaticPacks: []
            emagDynamicPacks: []
          - type: UnlockedLathe
            extraPacks: [TestSpaceBlockExtras]

        - type: latheRecipePack
          id: TestSpaceBlockExtras
          recipes: [TestSpaceBlockBasic]

        - type: latheRecipePack
          id: TestSpaceBlockResearch
          recipes: [TestSpaceBlockAdvanced]

        - type: entity
          id: TestSpaceBlockScanner
          parent: BaseItem
          name: test detector
          components:
          - type: DirectionalScanner
            range: 7
            cooldown: 1

        - type: entity
          id: TestSpaceBlockArcScanner
          parent: TestSpaceBlockScanner
          name: test arc detector
          components:
          - type: DirectionalScanner
            showArcs: true

        - type: latheRecipe
          id: TestSpaceBlockBasic
          result: TestSpaceBlockScanner
          searchAlias: spaceblock-hub-title
          completetime: 1
          applyMaterialDiscount: false
          materials: { Steel: 37 }

        - type: latheRecipe
          id: TestSpaceBlockAdvanced
          result: TestSpaceBlockArcScanner
          completetime: 1
          applyMaterialDiscount: false
          materials: { Steel: 14, Glass: 25 }

        - type: entity
          id: TestSpaceBlockSalvage
          parent: BaseItem
          components:
          - type: Material
          - type: PhysicalComposition
            materialComposition: { Steel: 51, Glass: 24 }
          - type: Tag
            tags: [Sheet]
        """;

    private static ProtoId<LatheRecipePrototype> BasicDesign => "TestSpaceBlockBasic";
    private static ProtoId<LatheRecipePrototype> AdvancedDesign => "TestSpaceBlockAdvanced";

    private async Task<EntityUid> StartFabricationRound()
    {
        var ticker = Server.System<ServerGameTicker>();
        EntityUid machine = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var home = Match.Base(Local.Team);
            var position = new EntityCoordinates(home.Grid, home.HubPosition + 2 * Vector2.UnitX);
            machine = SSpawnAtPosition("TestSpaceBlockLathe", position);
            Server.System<SharedTransformSystem>().SetCoordinates(Local.Body!.Value, position.Offset(-Vector2.UnitX));
        });
        await RunTicksSync(8);
        return machine;
    }

    [Test]
    public async Task SearchAliasKeepsDisplayNameAndPrintsSelectedRecipe()
    {
        var machine = await StartFabricationRound();
        var materials = Server.System<MaterialStorageSystem>();
        var click = new Moq.Mock<IAudioSource>();
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().SetClickSound(click.Object));
        await Server.WaitAssertion(() =>
        {
            var material = SProtoMan.Index(BasicDesign).Materials.Keys.Single();
            Assert.That(materials.TryChangeMaterialAmount(machine, material, 37), Is.True);
            Server.System<SharedInteractionSystem>().InteractHand(Local.Body!.Value, machine);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            click.Verify(source => source.Restart(), Moq.Times.Once());
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var window = ui.WindowRoot.Children.OfType<LatheMenu>().Single(w => w.Entity == ToClientUid(machine));
            var search = window.FindControl<LineEdit>("SearchBar");
            var list = window.FindControl<BoxContainer>("RecipeList");
            var design = CProtoMan.Index(BasicDesign);
            var name = CProtoMan.Index(design.Result!.Value).Name;
            search.SetText(name, invokeEvent: true);
            Assert.That(list.Children.OfType<RecipeControl>().Single().RecipeId, Is.EqualTo(BasicDesign));
            search.SetText(Loc.GetString(design.SearchAlias!.Value), invokeEvent: true);
            var result = list.Children.OfType<RecipeControl>().Single();
            Assert.That(result.RecipeId, Is.EqualTo(BasicDesign));
            Assert.That(result.FindControl<Label>("RecipeName").Text, Is.EqualTo(name));
            Assert.That(result.FindControl<Button>("Button").Disabled, Is.False);
            result.OnButtonPressed!.Invoke(result.RecipeId);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<LatheComponent>(machine).CurrentRecipe, Is.EqualTo(BasicDesign));
            Assert.That(materials.GetStoredMaterials(machine), Is.Empty);
        });
        await Client.WaitAssertion(() =>
        {
            var ui = Client.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetOpenUi(ToClientUid(machine), LatheUiKey.Key, out var menu), Is.True);
            menu!.Close();
        });
        // A predicted close may recreate the window during replay. Only a confirmed open clicks.
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SharedUserInterfaceSystem>().TryGetOpenUi(ToClientUid(machine), LatheUiKey.Key, out _), Is.False);
            click.Verify(source => source.Restart(), Moq.Times.Once());
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<LatheComponent>(machine).CurrentRecipe, Is.Null);
            Assert.That(PrintedScanners(machine).Single().Comp.ShowArcs, Is.False);
        });
    }

    private Entity<DirectionalScannerComponent>[] PrintedScanners(EntityUid machine)
    {
        var transform = Server.System<SharedTransformSystem>();
        var position = SComp<TransformComponent>(machine).Coordinates;
        return SEntMan.AllEntities<DirectionalScannerComponent>().Where(e =>
            Prototype(e.Owner) is "TestSpaceBlockScanner" or "TestSpaceBlockArcScanner" &&
            transform.InRange(SComp<TransformComponent>(e.Owner).Coordinates, position, 1)).ToArray();
    }

    [Test]
    public async Task PrintDirectionalScanners()
    {
        var machine = await StartFabricationRound();
        var lathes = Server.System<LatheSystem>();
        var storage = Server.System<MaterialStorageSystem>();
        await Server.WaitAssertion(() =>
        {
            var lathe = SComp<LatheComponent>(machine);
            var basic = SProtoMan.Index(BasicDesign);
            var advanced = SProtoMan.Index(AdvancedDesign);
            var metal = basic.Materials.Keys.Single();
            var other = advanced.Materials.Keys.Single(m => m != metal);
            var designs = lathes.GetAvailableRecipes(machine, lathe);
            Assert.That(designs, Does.Contain(BasicDesign));
            Assert.That(designs, Does.Contain(AdvancedDesign));
            Assert.That(lathes.TryAddToQueue(machine, basic, 1), Is.False);
            Assert.That(lathe.Queue, Is.Empty);

            var player = Local.Body!.Value;
            var item = SSpawnAtPosition("TestSpaceBlockSalvage", SComp<TransformComponent>(player).Coordinates);
            Assert.That(storage.TryInsertMaterialEntity(player, item, machine), Is.True);
            Assert.That(lathes.TryAddToQueue(machine, basic, 1), Is.True);
            Assert.That(storage.GetMaterialAmount(machine, metal), Is.EqualTo(14));
            // One material is short by one. The other and the queued print must be untouched.
            Assert.That(lathes.TryAddToQueue(machine, advanced, 1), Is.False);
            Assert.That(lathe.Queue.Single().Recipe, Is.EqualTo(BasicDesign));
            Assert.That(storage.GetMaterialAmount(machine, metal), Is.EqualTo(14));
            Assert.That(storage.GetMaterialAmount(machine, other), Is.EqualTo(24));
            Assert.That(storage.TryChangeMaterialAmount(machine, other, 1), Is.True);
            Assert.That(lathes.TryAddToQueue(machine, advanced, 1), Is.True);
            Assert.That(storage.GetStoredMaterials(machine), Is.Empty);
            Assert.That(lathes.TryStartProducing(machine), Is.True);
        });
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(PrintedScanners(machine).Select(e => e.Comp.ShowArcs), Is.EquivalentTo(new[] { false, true }));
            SEntMan.RemoveComponent<UnlockedLatheComponent>(machine);
            var ordinary = lathes.GetAvailableRecipes(machine, SComp<LatheComponent>(machine));
            Assert.That(ordinary, Does.Not.Contain(BasicDesign));
            Assert.That(ordinary, Does.Not.Contain(AdvancedDesign));
        });
    }

    [Test]
    public async Task StarterMachinesShareOnlySupportedMaterialsOnTheirOwnGrid()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(8);
        var lathes = Server.System<LatheSystem>();
        var materials = Server.System<MaterialStorageSystem>();
        await Server.WaitAssertion(() =>
        {
            var grid = Match.Base(Local.Team).Grid;
            var silo = SEntMan.AllEntities<OreSiloComponent>().Single(e => SComp<TransformComponent>(e.Owner).GridUid == grid);
            var player = Local.Body!.Value;
            var item = SSpawnAtPosition("TestSpaceBlockSalvage", SComp<TransformComponent>(player).Coordinates);
            Assert.That(materials.TryInsertMaterialEntity(player, item, silo.Owner), Is.True);
            var supplies = materials.GetStoredMaterials(silo.Owner);
            Assert.That(supplies, Has.Count.EqualTo(2));
            var starters = SEntMan.AllEntities<UnlockedLatheComponent>().ToArray();
            foreach (var home in new[] { Match.Red, Match.Blue })
                Assert.That(starters.Any(e => SComp<TransformComponent>(e.Owner).GridUid == home.Grid), Is.True);

            foreach (var lathe in starters)
            {
                var machine = lathe.Owner;
                var pose = SComp<TransformComponent>(machine);
                if (pose.GridUid != Match.Blue.Grid && pose.GridUid != Match.Red.Grid)
                    continue;

                var linked = SComp<OreSiloClientComponent>(machine).Silo;
                Assert.That(linked, Is.Not.Null, Prototype(machine));
                Assert.That(SComp<TransformComponent>(linked!.Value).GridUid, Is.EqualTo(pose.GridUid), Prototype(machine));
                var component = SComp<LatheComponent>(machine);
                var designs = lathes.GetAvailableRecipes(machine, component);
                foreach (var pack in component.StaticPacks.Concat(component.DynamicPacks).Concat(lathe.Comp.ExtraPacks))
                    Assert.That(designs, Is.SupersetOf(SProtoMan.Index(pack).Recipes), Prototype(machine));

                var supported = designs.SelectMany(id => SProtoMan.Index(id).Materials.Keys).ToHashSet();
                foreach (var (material, amount) in supplies)
                {
                    var expected = pose.GridUid == grid && supported.Contains(material) ? amount : 0;
                    Assert.That(materials.GetMaterialAmount(machine, material), Is.EqualTo(expected), Prototype(machine));
                }
            }
        });
    }
}
