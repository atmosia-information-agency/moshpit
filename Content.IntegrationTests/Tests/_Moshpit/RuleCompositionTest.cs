#nullable enable
using System.Linq;
using Content.Client.Lathe.UI;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.GameRules;
using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Server.Materials;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Research.Prototypes;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class RuleCompositionTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestMoshpitOriginalShot
        - type: entity
          id: TestMoshpitReplacementShot
        - type: entity
          id: TestMoshpitCartridge
          components:
          - type: CartridgeAmmo
            proto: TestMoshpitOriginalShot
        - type: entity
          parent: BaseGameRule
          id: TestMoshpitSubstitution
          components:
          - type: CartridgeProjectilesRule
            replacements:
              TestMoshpitOriginalShot: TestMoshpitReplacementShot
              TestMoshpitReplacementShot: TestMoshpitOriginalShot
        - type: entity
          id: TestMoshpitLathe
          name: test lathe
          components:
          - type: Appearance
          - type: MaterialStorage
          - type: Lathe
            staticPacks: [TestMoshpitRequiredPack]
          - type: ActivatableUI
            key: enum.LatheUiKey.Key
          - type: UserInterface
            interfaces:
              enum.LatheUiKey.Key:
                type: LatheBoundUserInterface
        - type: entity
          id: TestMoshpitStock
          name: test stock
          components:
          - type: Material
          - type: PhysicalComposition
            materialComposition: { Glass: 17 }
        - type: latheCategory
          id: TestMoshpitCategory
          name: lathe-category-parts
        - type: latheRecipe
          id: TestMoshpitBaseRecipe
          result: TestMoshpitOriginalShot
          materials: { Steel: 9 }
        - type: latheRecipe
          id: TestMoshpitExtraRecipe
          result: TestMoshpitCartridge
          completetime: 0
          categories: [TestMoshpitCategory]
          materials: { Glass: 17 }
        - type: latheRecipePack
          id: TestMoshpitRequiredPack
          recipes: [TestMoshpitBaseRecipe]
        - type: latheRecipePack
          id: TestMoshpitExtraPack
          recipes: [TestMoshpitExtraRecipe]
        - type: entity
          parent: BaseGameRule
          id: TestMoshpitRecipes
          components:
          - type: ExtraLatheRecipesRule
            requiredPack: TestMoshpitRequiredPack
            extraPacks: [TestMoshpitExtraPack]
        - type: entity
          parent: BaseGameRule
          id: TestMoshpitCleanup
          components:
          - type: DeckCleanupRule
            casingLifetime: 1
            evaporationPerSecond: 2
            evaporate: [TestMoshpitSpillReagent]
        - type: reagent
          id: TestMoshpitSpillReagent
          name: reagent-name-blood
          desc: reagent-desc-blood
          physicalDesc: reagent-physical-desc-ferrous
        - type: entity
          id: TestMoshpitSpill
          components:
          - type: Appearance
          - type: Puddle
          - type: Solution
            id: puddle
            solution:
              reagents:
              - ReagentId: TestMoshpitSpillReagent
                Quantity: 45
        """;

    private static EntProtoId Substitution => "TestMoshpitSubstitution";
    private static EntProtoId Recipes => "TestMoshpitRecipes";

    [Test]
    public async Task ModifiersStartAndEndIndependently()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            var maps = Server.System<SharedMapSystem>();
            var map = maps.CreateMap(out var id);
            var coords = new EntityCoordinates(map, 1, 1);
            var lathe = SSpawnAtPosition("TestMoshpitLathe", coords);
            var machine = SComp<LatheComponent>(lathe);
            var lathes = Server.System<LatheSystem>();
            ProtoId<LatheRecipePrototype> extra = "TestMoshpitExtraRecipe";

            void Check(bool canPrint, bool replace)
            {
                var recipes = lathes.GetAvailableRecipes(lathe, machine);
                Assert.That(recipes.Contains(extra), Is.EqualTo(canPrint));
                var cartridge = SSpawnAtPosition("TestMoshpitCartridge", coords);
                Assert.That(SComp<CartridgeAmmoComponent>(cartridge).Prototype.Id,
                    Is.EqualTo(replace ? "TestMoshpitReplacementShot" : "TestMoshpitOriginalShot"));
            }

            Check(false, false);
            var materials = Server.System<MaterialStorageSystem>();
            var extraMaterial = SProtoMan.Index(extra).Materials.Keys.Single();
            Assert.That(materials.IsMaterialWhitelisted(lathe, extraMaterial), Is.False);
            maps.SetPaused(id, true);
            Assert.That(ticker.StartGameRule(Recipes, out var recipes), Is.True);
            Assert.That(materials.IsMaterialWhitelisted(lathe, extraMaterial), Is.True);
            maps.SetPaused(id, false);
            Check(true, false);
            machine.StaticPacks.Clear();
            Check(false, false);
            machine.StaticPacks.Add("TestMoshpitRequiredPack");
            Assert.That(ticker.StartGameRule(Substitution, out var substitution), Is.True);
            Check(true, true);
            maps.SetPaused(id, true);
            Assert.That(ticker.EndGameRule(recipes!.Value.Owner), Is.True);
            Assert.That(materials.IsMaterialWhitelisted(lathe, extraMaterial), Is.False);
            maps.SetPaused(id, false);
            Check(false, true);
            Assert.That(ticker.EndGameRule(substitution!.Value.Owner), Is.True);
            Check(false, false);

            // Removing just the modifier leaves the rule entity alive. Other providers still count.
            Assert.That(ticker.StartGameRule(Recipes, out var first), Is.True);
            Assert.That(ticker.StartGameRule(Recipes, out var second), Is.True);
            SEntMan.RemoveComponent<ExtraLatheRecipesRuleComponent>(first!.Value.Owner);
            Check(true, false);
            Assert.That(materials.IsMaterialWhitelisted(lathe, extraMaterial), Is.True);
            var owner = second!.Value.Owner;
            SEntMan.RemoveComponent<ExtraLatheRecipesRuleComponent>(owner);
            Check(false, false);
            Assert.That(materials.IsMaterialWhitelisted(lathe, extraMaterial), Is.False);
            SEntMan.AddComponent(owner, new ExtraLatheRecipesRuleComponent
            {
                RequiredPack = "TestMoshpitRequiredPack",
                ExtraPacks = ["TestMoshpitExtraPack"],
            });
            Check(true, false);
            Assert.That(materials.IsMaterialWhitelisted(lathe, extraMaterial), Is.True);
            maps.DeleteMap(id);
        });
    }

    private EntityUid StartTestRound(ServerGameTicker ticker)
    {
        ticker.SetGamePreset("MoshpitButtonRace");
        ticker.ToggleReadyAll(true);
        ticker.StartRound();
        return Pair.Player!.AttachedEntity!.Value;
    }

    [Test]
    public async Task OverlappingRecipeRulesRefreshExistingLatheAndOpenMenu()
    {
        var ticker = Server.System<ServerGameTicker>();
        var materials = Server.System<MaterialStorageSystem>();
        ProtoId<LatheRecipePrototype> extra = "TestMoshpitExtraRecipe";
        ProtoId<LatheRecipePrototype> basic = "TestMoshpitBaseRecipe";
        EntityUid player = default, machine = default, first = default, second = default;

        LatheMenu Menu() => Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children
            .OfType<LatheMenu>().Single(menu => menu.Entity == ToClientUid(machine));

        bool Insert() => materials.TryInsertMaterialEntity(player,
            SSpawnAtPosition("TestMoshpitStock", SComp<TransformComponent>(player).Coordinates), machine);

        await Server.WaitPost(() =>
        {
            player = StartTestRound(ticker);
            machine = SSpawnAtPosition("TestMoshpitLathe", SComp<TransformComponent>(player).Coordinates);
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Insert(), Is.False);
            Server.System<SharedInteractionSystem>().InteractHand(player, machine);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(Menu().Recipes, Is.EqualTo(new[] { basic })));
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.StartGameRule(Recipes, out var rule), Is.True);
            first = rule!.Value.Owner;
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var menu = Menu();
            Assert.That(menu.Recipes, Is.EquivalentTo(new[] { basic, extra }));
            var filter = menu.FindControl<OptionButton>("FilterOption");
            Assert.That(filter.ItemCount, Is.EqualTo(2));
            var category = CProtoMan.Index(extra).Categories.Single();
            filter.SelectId(menu.Categories!.IndexOf(category));
            menu.CurrentCategory = category;
            menu.PopulateRecipes();
            Assert.That(menu.FindControl<BoxContainer>("RecipeList").Children.OfType<RecipeControl>().Single().RecipeId,
                Is.EqualTo(extra));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.StartGameRule(Recipes, out var rule), Is.True);
            second = rule!.Value.Owner;
            Assert.That(ticker.EndGameRule(first), Is.True);
            Assert.That(Insert(), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var menu = Menu();
            Assert.That(menu.Recipes, Is.EquivalentTo(new[] { basic, extra }));
            var row = menu.FindControl<BoxContainer>("RecipeList").Children.OfType<RecipeControl>().Single();
            Assert.That(row.RecipeId, Is.EqualTo(extra));
            Assert.That(row.FindControl<Button>("Button").Disabled, Is.False);
            row.OnButtonPressed!.Invoke(row.RecipeId);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(materials.GetStoredMaterials(machine), Is.Empty);
            Assert.That(SEntMan.AllEntities<CartridgeAmmoComponent>().Any(e =>
                SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "TestMoshpitCartridge"), Is.True);
            Assert.That(ticker.EndGameRule(second), Is.True);
            Assert.That(Insert(), Is.False);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var menu = Menu();
            var filter = menu.FindControl<OptionButton>("FilterOption");
            Assert.That(filter.ItemCount, Is.EqualTo(1));
            Assert.That(filter.SelectedId, Is.EqualTo(-1));
            Assert.That(menu.FindControl<BoxContainer>("RecipeList").Children.OfType<RecipeControl>().Single().RecipeId,
                Is.EqualTo(basic));
        });
    }

    [Test]
    public async Task OverlappingCleanupRulesShareOneEvaporationBudgetAndExpireCasings()
    {
        var ticker = Server.System<ServerGameTicker>();
        EntProtoId cleanup = "TestMoshpitCleanup";
        EntityUid first = default, second = default, casing = default, spill = default;
        FixedPoint2 initial = default, budget = default;
        FixedPoint2 Volume() => SComp<SolutionComponent>(spill).Solution.Volume;

        await Server.WaitAssertion(() =>
        {
            var player = StartTestRound(ticker);
            var position = SComp<TransformComponent>(player);
            SEntMan.EnsureComponent<CleanupDeckComponent>(position.GridUid!.Value);
            casing = SSpawnAtPosition("TestMoshpitCartridge", position.Coordinates);
            SComp<CartridgeAmmoComponent>(casing).Spent = true;
            spill = SSpawnAtPosition("TestMoshpitSpill", position.Coordinates);
            initial = Volume();
            Assert.That(ticker.StartGameRule(cleanup, out var rule), Is.True);
            first = rule!.Value.Owner;
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            budget = initial - Volume();
            Assert.That(budget, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(SEntMan.EntityExists(casing), Is.True);
            Assert.That(ticker.StartGameRule(cleanup, out var rule), Is.True);
            second = rule!.Value.Owner;
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(Volume(), Is.EqualTo(initial - budget)));

        // Advance through one complete pass of both rules, including the staggered second start.
        async Task NextPass()
        {
            var next = SComp<DeckCleanupRuleComponent>(second).NextCleanup;
            await RunSeconds((float) (next - SGameTiming.CurTime).TotalSeconds);
            await RunTicksSync(2);
        }

        await NextPass();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(casing), Is.False);
            Assert.That(Volume(), Is.EqualTo(initial - budget * 2));
            Assert.That(ticker.EndGameRule(first), Is.True);
        });
        await NextPass();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Volume(), Is.EqualTo(initial - budget * 3));
            Assert.That(ticker.EndGameRule(second), Is.True);
        });
    }

    [Test]
    public async Task ClientKeepsResolvedProjectileAfterRuleEnds()
    {
        EntityUid original = default, replaced = default;
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var coords = SComp<TransformComponent>(Pair.Player!.AttachedEntity!.Value).Coordinates;
            original = SSpawnAtPosition("TestMoshpitCartridge", coords);
            Assert.That(ticker.StartGameRule(Substitution, out var substitution), Is.True);
            replaced = SSpawnAtPosition("TestMoshpitCartridge", coords);
            Assert.That(ticker.EndGameRule(substitution!.Value.Owner), Is.True);
            Assert.That(SComp<CartridgeAmmoComponent>(replaced).Prototype.Id, Is.EqualTo("TestMoshpitReplacementShot"));
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<CartridgeAmmoComponent>(ToClientUid(original)).Prototype.Id, Is.EqualTo("TestMoshpitOriginalShot"));
            Assert.That(CComp<CartridgeAmmoComponent>(ToClientUid(replaced)).Prototype.Id, Is.EqualTo("TestMoshpitReplacementShot"));
        });
    }
}
