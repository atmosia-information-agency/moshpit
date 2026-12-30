#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Construction;
using Content.Client.Construction.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Input;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Client.Placement;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class InitialConstructionTest : InteractionTest
{
    private const int Ghost = 71;
    private const string Recipe = "TestDelayedPlacement";
    private const string Input = "TestPlacementPart";
    private const string Output = "TestPlacementResult";
    private const string Mirror = "TestDelayedMirror";
    private const string Supply = "TestBuildSupply";
    private const string Product = "TestBuildProduct";
    private const string Craft = "TestMaterialBuild";
    private const string Alternate = "TestAlternateBuild";

    [TestPrototypes]
    private const string Entities = $"""
        - type: entity
          id: {Input}
          name: test construction part
          components:
          - type: Item

        - type: entity
          id: {Output}
          name: test construction
          components:
          - type: Sprite
            texture: Interface/tilebuildoverlay.png
          - type: Construction
            graph: {Recipe}
            node: finished

        - type: entity
          id: TestOtherPlacementResult
          parent: {Output}
          name: other test construction
        """;

    [TestPrototypes]
    private const string Graph = $"""
        - type: constructionGraph
          id: {Recipe}
          graph:
          - node: start
            edges:
            - to: finished
              steps:
              - component: Item
                name: construction-graph-tag-manipulator
                doAfter: 1
                store: part
          - node: finished
            entity: {Output}
        """;

    [TestPrototypes]
    private const string Placement = $"""
        - type: construction
          id: {Recipe}
          graph: {Recipe}
          targetNode: finished
          mirror: {Mirror}
          entityWhitelist:
            components: [Tag]
          conditions:
          - !type:TileType
            targets: [{Plating}]
        """;

    [TestPrototypes]
    private const string ItemGraph = $"""
        - type: constructionGraph
          id: {Craft}
          graph:
          - node: start
            edges:
            - to: canonical
              steps:
              - material: {Supply}
                doAfter: 1
            - to: alternate
              steps:
              - material: {Supply}
                amount: 2
                completed:
                - !type:AddContainer
                  container: testStep
              completed:
              - !type:SetStackCount
                amount: 3
          - node: canonical
            entity: {Product}
          - node: alternate
            entity: {Product}
        """;

    [TestPrototypes]
    private const string RecipesAndMaterials = $"""
        - type: construction
          id: {Mirror}
          graph: {Recipe}
          targetNode: finished
          hide: true
          mirror: {Recipe}

        - type: stack
          id: {Supply}
          name: stack-steel
          spawn: {Supply}
          maxCount: 10

        - type: entity
          id: {Supply}
          name: test material
          components:
          - type: Item
          - type: Appearance
          - type: Stack
            stackType: {Supply}
            count: 5

        - type: stack
          id: {Product}
          name: stack-steel
          spawn: {Product}
          maxCount: 10

        - type: entity
          id: {Product}
          name: test product
          components:
          - type: Item
          - type: Appearance
          - type: Stack
            stackType: {Product}
            count: 1
          - type: Construction
            graph: {Craft}
            node: canonical

        - type: construction
          id: {Craft}
          objectType: Item
          graph: {Craft}
          targetNode: canonical

        - type: construction
          id: {Alternate}
          objectType: Item
          graph: {Craft}
          targetNode: alternate
        """;

    private readonly ResPath _history = new("/moshpit-recent-builds.txt");
    private string? _previousHistory;
    private int _previousLimit;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        Client.ResolveDependency<IResourceManager>().UserData.TryReadAllText(_history, out _previousHistory);
        _previousLimit = Server.CfgMan.GetCVar(AutoBuildCVars.QueueLimit);
        await Server.WaitPost(() => Server.CfgMan.SetCVar(AutoBuildCVars.QueueLimit, 3));
    }

    protected override async Task TearDown()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(AutoBuildCVars.QueueLimit, _previousLimit));
        await Client.WaitPost(() =>
        {
            var files = Client.ResolveDependency<IResourceManager>().UserData;
            if (_previousHistory != null)
                files.WriteAllText(_history, _previousHistory);
            else if (files.Exists(_history))
                files.Delete(_history);
        });
    }

    // Bypass the client's placement preview. Only the server can decide whether to reserve the part.
    private async Task Request(bool quick)
    {
        await Client.WaitPost(() =>
        {
            var network = Client.ResolveDependency<IEntityNetworkManager>();
            if (quick)
                network.SendSystemNetworkMessage(new QuickBuildRequest(Recipe, Ghost, TargetCoords));
            else
                network.SendSystemNetworkMessage(new TryStartStructureConstructionMessage(TargetCoords, Recipe, Angle.Zero, Ghost));
        });
        await RunTicks(5);
    }

    [Test]
    public async Task GraphReloadReplacesPreviewAndGuide()
    {
        var recipe = CProtoMan.Index<ConstructionPrototype>(Recipe);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CConSys.TryGetRecipePrototype(Recipe, out var output));
            Assert.That(output, Is.EqualTo(Output));
            Assert.That(CConSys.GetGuide(recipe), Is.Null);
        });
        await RunTicks(5);
        var entries = 0;
        await Client.WaitAssertion(() =>
        {
            var guide = CConSys.GetGuide(recipe);
            Assert.That(guide, Is.Not.Null);
            entries = guide!.Entries.Length;
        });
        var changed = Graph.Replace(Output, "TestOtherPlacementResult")
            .Replace("store: part", "store: part\n      - material: Steel");
        try
        {
            // Replacing only the graph leaves the recipe object (the server cache key) intact.
            await Server.WaitPost(() => Reload(SProtoMan, changed));
            await Client.WaitAssertion(() =>
            {
                Reload(CProtoMan, changed);
                Assert.That(CConSys.TryGetRecipePrototype(Recipe, out var output));
                Assert.That(output, Is.EqualTo("TestOtherPlacementResult"));
                Assert.That(recipe.Name, Is.EqualTo(CProtoMan.Index<EntityPrototype>(output!).Name));
                Assert.That(CConSys.GetGuide(recipe), Is.Null);
            });
            await RunTicks(5);
            await Client.WaitAssertion(() => Assert.That(CConSys.GetGuide(recipe)!.Entries, Has.Length.EqualTo(entries + 1)));
        }
        finally
        {
            await Server.WaitPost(() => Reload(SProtoMan, Graph));
            await Client.WaitPost(() => Reload(CProtoMan, Graph));
        }
    }

    private static void Reload(IPrototypeManager manager, string yaml)
    {
        var modified = new Dictionary<Type, HashSet<string>>();
        manager.LoadString(yaml, overwrite: true, changed: modified);
        manager.ReloadPrototypes(modified);
    }

    [Test]
    public async Task UnrelatedGraphReloadKeepsHiddenMirrorBrush()
    {
        var placement = Client.System<PlacementSystem>();
        var quick = CConSys.QuickBuild;
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        var menu = GetWindow<ConstructionMenu>();
        try
        {
            if (quick)
                await ClickControl<ConstructionMenu>("QuickBuildToggle");
            await Client.WaitAssertion(() =>
            {
                menu.ResetRecipeFilters();
                Assert.That(menu.TrySelectListViewButton(Mirror), Is.False);
                Assert.That(menu.TrySelectListViewButton(Recipe));
            });
            await ClickControl<ConstructionMenu>("BuildButton");
            await PressKey(ContentKeyFunctions.EditorFlipObject);
            await Client.WaitAssertion(() =>
            {
                Assert.That((placement.Hijack as ConstructionPlacementHijack)?.CurrentPrototype?.ID, Is.EqualTo(Mirror));
                Reload(CProtoMan, ItemGraph);
                Assert.That(placement.IsActive);
                Assert.That((placement.Hijack as ConstructionPlacementHijack)?.CurrentPrototype?.ID, Is.EqualTo(Mirror));
                Assert.That(menu.TrySelectListViewButton(Mirror), Is.False);
            });
        }
        finally
        {
            await Client.WaitPost(placement.Clear);
            if (CConSys.QuickBuild != quick)
                await ClickControl<ConstructionMenu>("QuickBuildToggle");
            await Client.WaitPost(menu.Close);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AlternateTerminalEdgeCompletesSharedProduct(bool quick)
    {
        await PlaceInHands(Supply, 5);
        await Client.WaitPost(() =>
        {
            var network = Client.ResolveDependency<IEntityNetworkManager>();
            if (quick)
                network.SendSystemNetworkMessage(new QuickBuildRequest(Alternate));
            else
                network.SendSystemNetworkMessage(new TryStartItemConstructionMessage(Alternate));
        });
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            var stacks = SEntMan.AllEntities<StackComponent>();
            Assert.That(stacks.Where(e => e.Comp.StackTypeId == Supply).Sum(e => e.Comp.Count), Is.EqualTo(3));
            var result = stacks.Single(e => e.Comp.StackTypeId == Product);
            Assert.That(result.Comp.Count, Is.EqualTo(3), "Edge completion sets the output quantity");
            var construction = SComp<ConstructionComponent>(result.Owner);
            Assert.That(construction.Node, Is.EqualTo("canonical"));
            Assert.That(construction.Containers, Does.Contain("testStep"), "Step completion must also run");
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RecipeReloadWithdrawsOnlyObsoleteJob(bool active)
    {
        var supply = await PlaceInHands(Supply, 5);
        await Client.WaitPost(() =>
        {
            var network = Client.ResolveDependency<IEntityNetworkManager>();
            if (!active)
                network.SendSystemNetworkMessage(new QuickBuildRequest(Craft));
            network.SendSystemNetworkMessage(new QuickBuildRequest(Recipe, Ghost, TargetCoords));
            network.SendSystemNetworkMessage(new QuickBuildRequest(Craft));
        });
        await RunTicks(5);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        // Replace the recipe object without changing its preview. No client withdrawal will rescue the queue.
        await Server.WaitPost(() => Reload(SProtoMan, Placement));
        await RunSeconds(2.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stack.GetCount(ToServer(supply)), Is.EqualTo(active ? 4 : 3));
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.AllEntities<ConstructionComponent>()
                .Any(e => SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == Output), Is.False);
        });
    }

    [TestCase(0, 0)]
    [TestCase(1, 0)]
    [TestCase(1, 1)]
    public async Task QueueLimitIncludesActiveJob(int initialLimit, int busyLimit)
    {
        var supply = await PlaceInHands(Supply, 5);
        var network = Client.ResolveDependency<IEntityNetworkManager>();
        await Server.WaitPost(() => Server.CfgMan.SetCVar(AutoBuildCVars.QueueLimit, initialLimit));
        await Client.WaitPost(() => network.SendSystemNetworkMessage(new QuickBuildRequest(Craft)));
        await RunTicks(5);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(initialLimit));

        await Server.WaitPost(() => Server.CfgMan.SetCVar(AutoBuildCVars.QueueLimit, busyLimit));
        await Client.WaitPost(() => network.SendSystemNetworkMessage(new QuickBuildRequest(Craft)));
        await RunSeconds(1.3f);
        Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
        Assert.That(Stack.GetCount(ToServer(supply)), Is.EqualTo(5 - initialLimit));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PlacementDisabledBeforeRequest(bool quick)
    {
        var part = await PlaceInHands(Input);
        var previous = Server.CfgMan.GetCVar(ConstructionCVars.PlacementRange);
        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(ConstructionCVars.PlacementRange, 0));
            await Request(quick);
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
            Assert.That(ActiveDoAfters, Is.Empty);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(ToServer(part)));
            // A structure cannot bypass the range check by posing as an item.
            await Client.WaitPost(() => Client.ResolveDependency<IEntityNetworkManager>()
                .SendSystemNetworkMessage(new TryStartItemConstructionMessage(Recipe)));
            await RunTicks(5);
            Assert.That(ActiveDoAfters, Is.Empty);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(ToServer(part)));
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(ConstructionCVars.PlacementRange, previous));
        }
    }

    public enum Invalidation { Range, Surface, Obstruction, Permission }

    [TestCase(false, Invalidation.Range)]
    [TestCase(true, Invalidation.Range)]
    [TestCase(false, Invalidation.Surface)]
    [TestCase(true, Invalidation.Surface)]
    [TestCase(false, Invalidation.Obstruction)]
    [TestCase(true, Invalidation.Obstruction)]
    [TestCase(false, Invalidation.Permission)]
    [TestCase(true, Invalidation.Permission)]
    public async Task RecheckBeforeSpawning(bool quick, Invalidation change)
    {
        var part = await PlaceInHands(Input);
        var previous = Server.CfgMan.GetCVar(ConstructionCVars.PlacementRange);
        NetEntity? wall = null;
        await Request(quick);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        try
        {
            switch (change)
            {
                case Invalidation.Range:
                    await Server.WaitPost(() => Server.CfgMan.SetCVar(ConstructionCVars.PlacementRange, 0));
                    break;
                case Invalidation.Surface:
                    await SetTile(Lattice);
                    break;
                case Invalidation.Obstruction:
                    wall = await Spawn(WallSolid);
                    Assert.That(InteractSys.InRangeUnobstructed(SPlayer, ToServer(TargetCoords)), Is.False);
                    break;
                case Invalidation.Permission:
                    await Server.WaitPost(() => SEntMan.RemoveComponent<TagComponent>(SPlayer));
                    break;
            }
            await RunSeconds(1.2f);
            Assert.That(ActiveDoAfters, Is.Empty);
            Assert.That(CTestSystem.Ghosts.ContainsKey(Ghost), Is.False);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.AllEntities<ConstructionComponent>()
                    .Any(e => SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == Output), Is.False);
                Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
                var item = ToServer(part);
                Assert.That(SEntMan.EntityExists(item));
                if (quick)
                    Assert.That(HandSys.IsHolding(SPlayer, item));
                else
                    Assert.That(Server.System<SharedContainerSystem>().IsEntityInContainer(item), Is.False);
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(ConstructionCVars.PlacementRange, previous));
        }

        // The same ghost and part must still work after restoring the failed condition.
        if (wall != null)
            await Delete(wall.Value);
        await SetTile(Plating);
        await Server.WaitPost(() => SEntMan.EnsureComponent<TagComponent>(SPlayer));
        if (!quick)
            await Pickup(part);
        await Request(quick);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        await RunSeconds(1.2f);
        Assert.That(CTestSystem.Ghosts.ContainsKey(Ghost));
        await Server.WaitAssertion(() =>
        {
            var result = ToServer(CTestSystem.Ghosts[Ghost]);
            Assert.That(SComp<MetaDataComponent>(result).EntityPrototype?.ID, Is.EqualTo(Output));
            Assert.That(Server.System<SharedContainerSystem>().GetContainer(result, "part").ContainedEntities,
                Does.Contain(ToServer(part)));
        });
    }
}
