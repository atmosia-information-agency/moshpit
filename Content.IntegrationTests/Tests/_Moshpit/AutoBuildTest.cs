#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Construction;
using Content.Moshpit.Server.Construction;
using Content.Client.Popups;
using Content.Shared.Interaction;
using Content.Shared.Power.Components;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Client.Construction.UI;
using Content.Shared.Input;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared.Foldable;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Stacks;
using Content.Shared.Throwing;
using Content.Shared.Tools.Systems;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class AutoBuildTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private EntityUid _bag;
    private EntityUid Create(string id) => SEntMan.SpawnAtPosition(id, SEntMan.GetCoordinates(PlayerCoords));

    private EntityUid Store(string id, bool stackAutomatically = true)
    {
        if (_bag == default)
        {
            _bag = Create("ClothingBackpack");
            Assert.That(Server.System<InventorySystem>().TryEquip(SPlayer, _bag, "back"));
        }
        var item = Create(id);
        Assert.That(Server.System<SharedStorageSystem>().Insert(_bag, item, out _, stackAutomatically: stackAutomatically), Is.True, id);
        return item;
    }

    private bool Stored(EntityUid item) => SComp<StorageComponent>(_bag).StoredItems.ContainsKey(item);
    private EntityUid[] Built(string id) => SEntMan.AllEntities<ConstructionComponent>()
        .Where(e => SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == id).Select(e => e.Owner).ToArray();

    private void UseVerb(EntityUid target, string name)
    {
        var verbs = Server.System<SharedVerbSystem>();
        var options = verbs.GetLocalVerbs(target, SPlayer, typeof(Verb));
        var verb = options.Single(v => v.Text == name);
        verbs.ExecuteVerb(verb, SPlayer, target);
    }

    private async Task Place(string id)
    {
        await RunTicks(4);
        await Client.WaitAssertion(() =>
        {
            CConSys.QuickBuild = true;
            CConSys.SpawnGhost(CProtoMan.Index<ConstructionPrototype>(id), CEntMan.GetCoordinates(TargetCoords), Direction.South);
            Assert.That(CEntMan.AllEntities<ConstructionGhostComponent>().Any(), Is.True);
        });
    }

    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(true, true)]
    public async Task MedibotWithCombatKit(bool held, bool fillDuringBuild)
    {
        EntityUid kit = default;
        EntityUid medicine = default;
        EntityUid[] parts = [];
        await Server.WaitAssertion(() =>
        {
            kit = held ? Create("MedkitCombatFilled") : Store("MedkitCombat");
            if (held)
            {
                Server.System<SharedContainerSystem>().EmptyContainer(SComp<StorageComponent>(kit).Container);
                Assert.That(HandSys.TryPickup(SPlayer, kit));
            }
            parts = [kit, Store("HandheldHealthAnalyzer"), Store("ProximitySensor"), Store("LeftArmBorg")];
        });
        await Client.WaitPost(() =>
        {
            CConSys.QuickBuild = true;
            CConSys.TryStartItemConstruction("medibot");
        });
        await RunSeconds(1);
        await Client.WaitAssertion(() => Assert.That(UiMan.WindowRoot.Children.Any(c => c.Name == "QuickBuildStatus")));

        if (fillDuringBuild)
        {
            await Server.WaitAssertion(() =>
            {
                medicine = Create("Gauze1");
                Assert.That(Server.System<SharedStorageSystem>().Insert(kit, medicine, out _));
            });
        }

        await RunSeconds(6);
        await Client.WaitAssertion(() => Assert.That(UiMan.WindowRoot.Children.Any(c => c.Name == "QuickBuildStatus"), Is.False));
        await Server.WaitAssertion(() =>
        {
            if (fillDuringBuild)
            {
                Assert.That(Built("MobMedibot"), Is.Empty);
                Assert.That(parts.All(id => SEntMan.EntityExists(id)));
                Assert.That(SComp<StorageComponent>(kit).StoredItems.ContainsKey(medicine));
                return;
            }

            Assert.That(Built("MobMedibot"), Has.Length.EqualTo(1));
            Assert.That(parts.Any(id => SEntMan.EntityExists(id)), Is.False);
        });
    }

    [Test]
    public async Task WallAndRods()
    {
        EntityUid steel = default;
        await Server.WaitAssertion(() => steel = Store("SheetSteel10"));
        await Place("Wall");
        await RunSeconds(1.6f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("Girder"), Has.Length.EqualTo(1));
            Assert.That(Stack.GetCount(steel), Is.EqualTo(8));
        });
        await RunSeconds(2.4f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("WallSolid"), Has.Length.EqualTo(1));
            Assert.That(Stack.GetCount(steel), Is.EqualTo(6));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.AllEntities<ConstructionGhostComponent>(), Is.Empty);
            Assert.That(CConSys.RecentBuilds[0].PrototypeId, Is.EqualTo("Wall"));
            CConSys.TryStartItemConstruction("MetalRod");
        });
        await RunTicks(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stack.GetCount(steel), Is.EqualTo(5));
            Assert.That(Stack.GetCount(HandSys.GetActiveItem(SPlayer)!.Value), Is.EqualTo(2));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CConSys.RecentBuilds[0].PrototypeId, Is.EqualTo("MetalRod"));
            Assert.That(CConSys.RecentBuilds[1].PrototypeId, Is.EqualTo("Wall"));
        });
    }

    [Test]
    public async Task InterruptedMachineFrame()
    {
        await Server.WaitAssertion(() => Store("SheetSteel10"));
        await Place("MachineFrame");
        await RunSeconds(3);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CConSys.RecentBuilds[0].PrototypeId, Is.EqualTo("MachineFrame"));
            Assert.That(Client.System<PopupSystem>().WorldLabels.Any(p =>
                p.Text.Contains("Resume construction") && p.Text.Contains("context menu")), Is.True);
        });
        await Server.WaitAssertion(() =>
        {
            var frame = Built("UnfinishedMachineFrame").Single();
            Store("Wrench");
            Store("CableApcStack10");
            Assert.That(Server.System<SharedInteractionSystem>().AltInteract(SPlayer, frame), Is.True);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(Built("MachineFrame"), Has.Length.EqualTo(1)));
    }

    [Test]
    public async Task NoResumeBeforePlacement()
    {
        await Client.WaitPost(() => CConSys.RecordBuild("MetalRod"));
        await Place("Wall");
        await RunTicks(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CConSys.RecentBuilds[0].PrototypeId, Is.EqualTo("MetalRod"));
            var popup = Client.System<PopupSystem>().WorldLabels.Single(p => p.Text.Contains("within reach"));
            Assert.That(popup.Text, Does.Not.Contain("Resume construction"));
        });
    }

    [Test]
    public async Task ResumePartialBuild()
    {
        await Server.WaitAssertion(() =>
        {
            var supplies = Store("SheetSteel10");
            Stack.SetCount((supplies, null), 2);
        });
        await Place("Wall");
        await RunSeconds(2);
        await Client.WaitAssertion(() => Assert.That(Client.System<PopupSystem>().WorldLabels.Any(p =>
            p.Text.Contains("within reach") && p.Text.Contains("Resume construction") && p.Text.Contains("context menu")), Is.True));
        // Failing to start a different job must leave the original construction goal intact.
        await Server.WaitAssertion(() => UseVerb(Built("Girder").Single(), "Auto-deconstruct"));
        await RunTicks(5);
        EntityUid refill = default;
        await Server.WaitAssertion(() =>
        {
            var girder = Built("Girder").Single();
            refill = Create("SheetSteel10");
            // Even a low-priority native Alt-click takes precedence. The menu still resumes the project.
            SEntMan.AddComponent<PowerSwitchComponent>(girder);
            Assert.That(Server.System<SharedInteractionSystem>().AltInteract(SPlayer, girder), Is.True);
            Assert.That(SEntMan.HasComponent<InterruptedBuildComponent>(girder), Is.True);
            UseVerb(girder, "Resume construction");
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("WallSolid"), Has.Length.EqualTo(1));
            Assert.That(Stack.GetCount(refill), Is.EqualTo(8));
        });
    }

    [TestCase("Ripley")]
    [TestCase("Hamtr")]
    [TestCase("Honker")]
    public async Task BuildMechFromFloor(string model)
    {
        EntityUid harness = default, cell = default, tool = default, extra = default;
        await Server.WaitAssertion(() =>
        {
            harness = Create(model + "Harness");
            // Start one by hand and leave a duplicate next to it. Only missing limbs should go in.
            if (model == "Ripley")
                Assert.That(Server.System<PartAssemblySystem>().TryInsertPart(Create("RipleyLArm"), harness));
            else
                Create(model + "LArm");
            Create(model + "RArm");
            Create(model + "LLeg");
            Create(model + "RLeg");
            extra = Create(model == "Ripley" ? "RipleyLArm" : "RipleyLLeg");
            if (model == "Honker")
            {
                Create("HonkerHead");
                Create("HonkerTargetingElectronics");
                Create("ClothingMaskClown");
                Create("ClothingShoesClown");
                tool = Create("BikeHorn");
            }
            else
            {
                Create("Wrench");
                Create("Screwdriver");
                Create("Wirecutter");
                Create("CableApcStack10");
                Create("PartRodMetal10");
                Create("SheetSteel10");
                tool = Create("Welder");
            }
            Create(model + "CentralElectronics");
            Create(model + "PeripheralsElectronics");
            Create("LightBulb");
            cell = Create("PowerCellSmall");
            UseVerb(harness, "Resume construction");
        });
        // Mech control modules use the ordinary circuit board confirmation.
        for (var i = 0; i < (model == "Honker" ? 3 : 2); i++)
        {
            await RunSeconds(i == 0 ? 4 : 2);
            var picker = GetWindow<SimpleRadialMenu>();
            await ClickControl(Descendants(picker).OfType<RadialMenuButton>().Single());
        }
        await RunSeconds(9);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(harness), Is.False);
            var mech = SComp<TransformComponent>(cell).ParentUid;
            Assert.That(SComp<MetaDataComponent>(mech).EntityPrototype?.ID, Is.EqualTo("Mech" + model));
            Assert.That(SComp<TransformComponent>(tool).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(SComp<TransformComponent>(extra).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            Assert.That(HandSys.EnumerateHeld(SPlayer), Is.Empty);
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task ResumeManualAssemblyWithoutRecipeGoal()
    {
        EntityUid harness = default, cell = default;
        await Server.WaitAssertion(() =>
        {
            harness = Create("VimHarness");
            Server.System<Content.Server.Construction.ConstructionSystem>().ClearPathfinding(harness);
            var assembly = Server.System<PartAssemblySystem>();
            foreach (var id in new[] { "LeftLegBorg", "RightLegBorg", "ClothingHeadHelmetEVA" })
                Assert.That(assembly.TryInsertPart(Create(id), harness));
        });
        await RunTicks(3);
        await Server.WaitAssertion(() =>
        {
            var comp = SComp<ConstructionComponent>(harness);
            Assert.That(comp.TargetNode, Is.Null);
            Assert.That(comp.StepIndex, Is.EqualTo(1));
            Create("VoiceTrigger");
            cell = Store("PowerCellSmall");
            Create("LightBulb");
            Create("Screwdriver");
            UseVerb(harness, "Resume construction");
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var mech = SComp<TransformComponent>(cell).ParentUid;
            Assert.That(SComp<MetaDataComponent>(mech).EntityPrototype?.ID, Is.EqualTo("MechVim"));
        });
    }

    [Test]
    public async Task PartialAssemblyResumesWithoutDuplicateParts()
    {
        EntityUid harness = default;
        await Server.WaitAssertion(() =>
        {
            harness = Create("VimHarness");
            Create("RightLegBorg");
            Create("ClothingHeadHelmetEVA");
            UseVerb(harness, "Resume construction");
        });
        await RunTicks(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<PartAssemblyComponent>(harness).PartsContainer.Count, Is.EqualTo(2));
            Assert.That(SComp<ConstructionComponent>(harness).StepIndex, Is.Zero);
            Create("LeftLegBorg");
            Assert.That(Server.System<SharedInteractionSystem>().AltInteract(SPlayer, harness));
        });
        await RunTicks(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<PartAssemblyComponent>(harness).PartsContainer.Count, Is.EqualTo(3));
            Assert.That(SComp<ConstructionComponent>(harness).StepIndex, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CyborgFromFloor()
    {
        await Server.WaitAssertion(() =>
        {
            var frame = SEntMan.SpawnAtPosition("CyborgEndoskeleton", SEntMan.GetCoordinates(TargetCoords));
            foreach (var id in new[] { "TorsoBorg", "LightHeadBorg", "LeftArmBorg", "RightArmBorg", "LeftLegBorg",
                         "RightLegBorg", "CableApcStack10", "Flash", "Flash", "Screwdriver" })
                Create(id);
            UseVerb(frame, "Resume construction");
        });
        await RunSeconds(2);
        var flashes = Descendants(GetWindow<SimpleRadialMenu>()).OfType<RadialMenuButton>().ToArray();
        Assert.That(flashes, Has.Length.EqualTo(2));
        await ClickControl(flashes[0]);
        await RunSeconds(2);
        await Server.WaitAssertion(() => Assert.That(Built("BorgChassisSelectable"), Has.Length.EqualTo(1)));
    }

    [Test]
    public async Task MovedFloorStockDoesNotGetConsumed()
    {
        EntityUid held = default, floor = default;
        await Server.WaitAssertion(() =>
        {
            held = Create("SheetSteel1");
            Assert.That(HandSys.TryPickup(SPlayer, held));
            floor = Create("SheetSteel10");
        });
        await Place("Wall");
        await RunTicks(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer));
            Assert.That(HandSys.TryPickup(Create("MobHuman"), floor));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stack.GetCount(floor), Is.EqualTo(10));
            Assert.That(Stack.GetCount(held), Is.EqualTo(1));
            Assert.That(Built("Girder"), Is.Empty);
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task ErasingPendingGhostCancelsWork()
    {
        EntityUid glass = default;
        await Server.WaitAssertion(() => glass = Store("SheetGlass10"));
        await Place("Window");
        await RunSeconds(0.5f);
        await Client.WaitPost(CConSys.ClearAllGhosts);
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("Window"), Is.Empty);
            Assert.That(Stack.GetCount(glass), Is.EqualTo(10));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ErasingActiveGhostKeepsOtherWork(bool clearAll)
    {
        EntityUid steel = default;
        await Server.WaitAssertion(() =>
        {
            Store("SheetGlass10");
            steel = Store("SheetSteel10");
        });
        await Place("Window");
        await Client.WaitAssertion(() =>
        {
            var first = CEntMan.AllEntities<ConstructionGhostComponent>().Single().Comp.GhostId;
            CConSys.SpawnGhost(CProtoMan.Index(new Robust.Shared.Prototypes.ProtoId<ConstructionPrototype>("Wall")), CEntMan.GetCoordinates(TargetCoords), Direction.South);
            CConSys.TryStartItemConstruction("MetalRod");
            if (clearAll)
                CConSys.ClearAllGhosts();
            else
                CConSys.ClearGhost(first);
        });
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("Window"), Is.Empty);
            Assert.That(Built("WallSolid"), Has.Length.EqualTo(clearAll ? 0 : 1));
            Assert.That(Stack.GetCount(steel), Is.EqualTo(clearAll ? 9 : 5));
        });
    }

    [Test]
    public async Task SerialGhostQueue()
    {
        EntityUid glass = default;
        await Server.WaitAssertion(() => glass = Store("SheetGlass10"));
        var second = new Robust.Shared.Map.NetCoordinates(PlayerCoords.NetEntity, PlayerCoords.Position + System.Numerics.Vector2.UnitY);
        await SetTile(Plating, second, MapData.Grid);
        await Place("Window");
        await Client.WaitAssertion(() =>
        {
            CConSys.SpawnGhost(CProtoMan.Index(new Robust.Shared.Prototypes.ProtoId<ConstructionPrototype>("Window")), CEntMan.GetCoordinates(second), Direction.South);
            Assert.That(CEntMan.AllEntities<ConstructionGhostComponent>().Count(), Is.EqualTo(2));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(Built("Window"), Has.Length.EqualTo(1)));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("Window"), Has.Length.EqualTo(2));
            Assert.That(Stack.GetCount(glass), Is.EqualTo(6));
        });
    }

    [Test]
    public async Task ManualWeldingStillGivesSteelToPlayer()
    {
        await SpawnTarget(WallSolid);
        await InteractUsing(Weld);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("Girder"), Has.Length.EqualTo(1));
            var sheets = HandSys.EnumerateHeld(SPlayer).Single(uid => SEntMan.HasComponent<StackComponent>(uid));
            Assert.That(SComp<StackComponent>(sheets).StackTypeId == Steel);
            Assert.That(Stack.GetCount(sheets), Is.EqualTo(2));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task DismantleWallWithOneFreeHand(bool held, bool lit)
    {
        EntityUid welder = default, occupied = default, wrench = default, screw = default;
        var toggle = Server.System<ItemToggleSystem>();
        var tools = Server.System<SharedToolSystem>();
        float startingFuel = 0;
        await Server.WaitAssertion(() =>
        {
            wrench = Store("Wrench");
            screw = Store("Screwdriver");
            welder = held ? Create("Welder") : Store("Welder");
            occupied = held ? welder : Create("Crowbar");
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, occupied), Is.True);
            if (lit)
                Assert.That(toggle.TryActivate(welder, SPlayer), Is.True);
            startingFuel = tools.GetWelderFuelAndCapacity(welder).fuel.Float();
            var wall = SEntMan.SpawnAtPosition("WallSolid", SEntMan.GetCoordinates(TargetCoords));
            UseVerb(wall, "Auto-deconstruct");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.IsHolding(SPlayer, welder));
            Assert.That(toggle.IsActivated(welder));
            Assert.That(SComp<BlindableComponent>(SPlayer).EyeDamage, Is.Positive, "Normal mode requires eye protection");
        });
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("WallSolid"), Is.Empty);
            Assert.That(Built("Girder"), Is.Empty);
            Assert.That(toggle.IsActivated(welder), Is.EqualTo(lit));
            Assert.That(tools.GetWelderFuelAndCapacity(welder).fuel.Float(), Is.LessThan(startingFuel));
            Assert.That(Stored(welder), Is.EqualTo(!held));
            Assert.That(Stored(wrench) && Stored(screw));
            Assert.That(HandSys.EnumerateHeld(SPlayer).ToArray(), Is.EqualTo(new[] { occupied }));
            var steel = SEntMan.AllEntities<StackComponent>().Where(e => e.Comp.StackTypeId == "Steel" &&
                SComp<TransformComponent>(e.Owner).ParentUid == MapData.Grid.Owner);
            Assert.That(steel.Sum(e => e.Comp.Count), Is.EqualTo(4));
        });
    }

    [Test]
    public async Task ThrownToolHitsLattice()
    {
        await SetTile(Lattice, TargetCoords, MapData.Grid);
        var wrench = await SpawnTarget("Wrench");
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(wrench);
            var land = new LandEvent(null, true);
            SEntMan.EventBus.RaiseLocalEvent(uid, ref land);
            Assert.That(SEntMan.AllEntities<AudioComponent>().Count(e => e.Comp.FileName == "/Audio/Items/wrench_drop.ogg"), Is.EqualTo(1));
        });
    }

    [TestCase("WeaponPistolMk58", "/Audio/_Moshpit/Handling/generic_drop")]
    [TestCase("SheetSteel1", "/Audio/Effects/metal_thud")]
    [TestCase("PartRodMetal1", "/Audio/_Moshpit/Handling/generic_drop")]
    [TestCase("PartRodMetal10", "/Audio/_Moshpit/Handling/generic_drop")]
    [TestCase("PartRodMetal", "/Audio/_Moshpit/Handling/generic_drop")]
    [TestCase("FloorTileItemSteel", "/Audio/Effects/metal_thud")]
    // PlaceInHands resolves "Paper" to a crafting stack before the writable paper entity.
    [TestCase("PaperOffice", "/Audio/_Moshpit/Handling/paper_drop")]
    [TestCase("ClothingBackpack", "/Audio/_Moshpit/Handling/backpack_drop")]
    [TestCase("IDComputerCircuitboard", "/Audio/_Moshpit/Handling/component_drop")]
    [TestCase("Wrench", "/Audio/Items/wrench_drop")]
    public async Task DropFeedback(string item, string expected)
    {
        var held = await PlaceInHands(item, enableToggleable: false);
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(Client.System<SharedHandsSystem>()
            .GetActiveItem(CPlayer), Is.EqualTo(CEntMan.GetEntity(held))));
        var sounds = new List<string>();
        void OnInitialized(Entity<MetaDataComponent> entity)
        {
            if (CEntMan.TryGetComponent<AudioComponent>(entity.Owner, out var sound))
                sounds.Add(sound.FileName);
        }
        await Client.WaitPost(() => CEntMan.EntityInitialized += OnInitialized);
        await PressKey(ContentKeyFunctions.Drop, coordinates: TargetCoords);
        await RunTicks(4);
        await Client.WaitPost(() => CEntMan.EntityInitialized -= OnInitialized);
        Assert.That(sounds, Has.Count.EqualTo(1));
        Assert.That(sounds.Single(), Does.StartWith(expected));
    }

    [Test]
    public async Task ToolHandling()
    {
        var wrench = await SpawnTarget("Wrench");
        await PressKey(EngineKeyFunctions.Use, coordinates: TargetCoords, cursorEntity: wrench);
        await RunTicks(3);
        await Client.WaitAssertion(() => Assert.That(CEntMan.AllEntities<AudioComponent>()
            .Count(e => e.Comp.FileName == "/Audio/_Moshpit/Handling/wrench_pickup.ogg"), Is.EqualTo(1)));
        await PressKey(ContentKeyFunctions.Drop, coordinates: TargetCoords);
        await RunTicks(3);
        await Client.WaitAssertion(() => Assert.That(CEntMan.AllEntities<AudioComponent>()
            .Count(e => e.Comp.FileName == "/Audio/Items/wrench_drop.ogg"), Is.EqualTo(1)));
    }

    [TestCase(true, false)]
    [TestCase(false, false)]
    [TestCase(true, true)]
    public async Task InterruptedWeldingReturnsUnlitTool(bool removeQueue, bool floor)
    {
        EntityUid welder = default, wall = default;
        var toggle = Server.System<ItemToggleSystem>();
        await Server.WaitAssertion(() =>
        {
            welder = floor ? Create("Welder") : Store("Welder");
            wall = SEntMan.SpawnAtPosition("WallSolid", SEntMan.GetCoordinates(TargetCoords));
            UseVerb(wall, "Auto-deconstruct");
        });
        await RunSeconds(1);
        await Client.WaitAssertion(() => Assert.That(CEntMan.AllEntities<AudioComponent>()
            .Any(e => e.Comp.FileName is "/Audio/Items/welder.ogg" or "/Audio/Items/welder2.ogg")));
        await Server.WaitAssertion(() =>
        {
            Assert.That(toggle.IsActivated(welder));
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer));
            if (removeQueue)
                SEntMan.RemoveComponent<AutoBuildComponent>(SPlayer);
            else
                SEntMan.DeleteEntity(wall);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<AutoBuildComponent>(SPlayer), Is.False);
            Assert.That(toggle.IsActivated(welder), Is.False);
            if (floor)
                Assert.That(SComp<TransformComponent>(welder).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            else
                Assert.That(Stored(welder));
        });
    }

    [Test]
    public async Task FullHandsAndDeconstruction()
    {
        EntityUid screw = default, wrench = default, held = default, other = default;
        await Server.WaitAssertion(() =>
        {
            Store("SheetGlass10");
            screw = Store("Screwdriver");
            wrench = Store("Wrench");
            held = Create("Crowbar");
            other = Create("Wirecutter");
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, held));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, other));
        });
        await Place("Window");
        await RunSeconds(4);
        await Server.WaitAssertion(() => UseVerb(Built("Window").Single(), "Auto-deconstruct"));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.IsHolding(SPlayer, held) && HandSys.IsHolding(SPlayer, other));
            Assert.That(Stored(screw) && Stored(wrench));
            Assert.That(HandSys.TryDrop(SPlayer, other));
            UseVerb(Built("Window").Single(), "Auto-deconstruct");
        });
        await RunSeconds(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built("Window"), Is.Empty);
            Assert.That(HandSys.IsHolding(SPlayer, held));
            Assert.That(Stored(screw) && Stored(wrench));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ConfirmSingleBoard(bool cancel)
    {
        EntityUid board = default, wrench = default, screw = default;
        await Server.WaitAssertion(() =>
        {
            Store("SheetSteel10");
            Store("CableApcStack10");
            Store("SheetGlass10");
            wrench = Store("Wrench");
            screw = Store("Screwdriver");
            board = Store("IDComputerCircuitboard");
        });
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        await ClickControl<ConstructionMenu>("CompactButton");
        var wheel = GetWindow<RecentBuildsWindow>();
        var sounds = new List<string>();
        void OnInitialized(Entity<MetaDataComponent> entity)
        {
            if (CEntMan.TryGetComponent<AudioComponent>(entity.Owner, out var sound))
                sounds.Add(sound.FileName);
        }
        await Client.WaitPost(() => CEntMan.EntityInitialized += OnInitialized);
        await Place("Computer");
        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(board));
            Assert.That(Stored(wrench));
            Assert.That(SComp<TransformComponent>(Built("ComputerFrame").Single()).Anchored);
        });
        var picker = GetWindow<SimpleRadialMenu>();
        await SetKey(ContentKeyFunctions.OpenCraftingMenu, BoundKeyState.Down);
        await RunSeconds(0.5f);
        Assert.That(wheel.IsOpen && picker.IsOpen);
        Assert.That(wheel.GetPositionInParent(), Is.LessThan(picker.GetPositionInParent()));
        await SetKey(ContentKeyFunctions.OpenCraftingMenu, BoundKeyState.Up);
        var option = Descendants(picker).OfType<RadialMenuButton>().Single();
        if (cancel)
            await Client.WaitPost(picker.Close);
        else
            await ClickControl(option);
        Assert.That(wheel.IsOpen);
        await ClickControl<RecentBuildsWindow>("ExpandButton");
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        await RunSeconds(4);
        await Client.WaitPost(() => CEntMan.EntityInitialized -= OnInitialized);
        Assert.That(sounds.Count(path => path == "/Audio/Items/ratchet.ogg"), Is.EqualTo(1));
        Assert.That(sounds.Count(path => path is "/Audio/Items/screwdriver.ogg" or "/Audio/Items/screwdriver2.ogg"), Is.EqualTo(cancel ? 0 : 2));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(board), Is.EqualTo(cancel));
            Assert.That(Stored(screw) && Stored(wrench));
            Assert.That(Built("ComputerId"), Has.Length.EqualTo(cancel ? 0 : 1));
            Assert.That(Built("ComputerFrame"), Has.Length.EqualTo(cancel ? 1 : 0));
        });
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (var child in root.Children)
        {
            yield return child;
            foreach (var entry in Descendants(child))
                yield return entry;
        }
    }

    [Test]
    public async Task RejectedMachinePartsStayInStorage()
    {
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAtPosition("MachineFrame", SEntMan.GetCoordinates(TargetCoords));
            var frame = SComp<MachineFrameComponent>(uid);
            var machines = Server.System<MachineFrameSystem>();
            var board = Store("ProtolatheMachineCircuitboard");
            var beaker = Store("Beaker");
            var parts = Store(Manipulator1);
            // An unfolded item vetoes insertion into another container.
            SEntMan.AddComponent<FoldableComponent>(board);
            Assert.That(machines.TryInsertPart((uid, frame), board), Is.False);
            Assert.That(Stored(board), Is.True);
            Assert.That(frame.HasBoard, Is.False);
            SEntMan.RemoveComponent<FoldableComponent>(board);
            Assert.That(machines.TryInsertPart((uid, frame), board), Is.True);
            SEntMan.AddComponent<FoldableComponent>(parts);
            Assert.That(machines.TryInsertPart((uid, frame), parts), Is.False);
            Assert.That(Stored(parts), Is.True);
            Assert.That(frame.MaterialProgress.Values.Single(), Is.Zero);
            SEntMan.RemoveComponent<FoldableComponent>(parts);
            Assert.That(machines.TryInsertPart((uid, frame), parts), Is.True);
            Assert.That(frame.MaterialProgress.Values.Single(), Is.EqualTo(1));
            var outstanding = machines.MissingParts(frame).First();
            Assert.That(outstanding.Amount, Is.EqualTo(3));
            Assert.That(machines.MatchesPart(outstanding, beaker), Is.False);
            // The frame needs three more. A rejected transfer must leave a larger stack intact.
            var extra = Store(Manipulator1);
            Stack.SetCount((extra, null), 10);
            SEntMan.AddComponent<FoldableComponent>(extra);
            Assert.That(machines.TryInsertPart((uid, frame), extra), Is.False);
            Assert.That(Stack.GetCount(extra), Is.EqualTo(10));
            Assert.That(frame.MaterialProgress.Values.Single(), Is.EqualTo(1));
            SEntMan.RemoveComponent<FoldableComponent>(extra);
            Assert.That(machines.TryInsertPart((uid, frame), extra), Is.True);
            Assert.That(Stored(extra), Is.True);
            Assert.That(Stack.GetCount(extra), Is.EqualTo(7));
            Assert.That(frame.MaterialProgress.Values.Single(), Is.EqualTo(4));
            var tagged = machines.MissingParts(frame).Single();
            Assert.That(machines.MatchesPart(tagged, beaker), Is.True);
            Assert.That(machines.MatchesPart(tagged, extra), Is.False);
            SEntMan.AddComponent<FoldableComponent>(beaker);
            Assert.That(machines.TryInsertPart((uid, frame), beaker), Is.False);
            Assert.That(Stored(beaker), Is.True);
            Assert.That(frame.TagProgress.Values.Single(), Is.Zero);
            SEntMan.RemoveComponent<FoldableComponent>(beaker);
            Assert.That(machines.TryInsertPart((uid, frame), beaker), Is.True);
            Assert.That(frame.TagProgress.Values.Single(), Is.EqualTo(1));
        });
    }

    [TestCase("Autolathe", 4, 0)]
    [TestCase("Autolathe", 10, 0)]
    [TestCase("Autolathe", 2, 3)]
    [TestCase("Recycler", 4, 0)]
    public async Task MachineBoardAndStockParts(string machine, int first, int second)
    {
        var board = machine + "MachineCircuitboard";
        string? boardName = null;
        EntityUid spare = default, chosen = default, duplicate = default, wrench = default, screw = default;
        EntityUid crowbar = default, cutters = default;
        await Server.WaitAssertion(() =>
        {
            Store("SheetSteel10");
            Store("CableApcStack10");
            Store("SheetGlass10");
            wrench = Store("Wrench");
            screw = Store("Screwdriver");
            spare = Store("ProtolatheMachineCircuitboard");
            chosen = Store(board);
            boardName = SComp<MetaDataComponent>(chosen).EntityName;
            duplicate = Create(board);
            Stack.SetCount((Store(Manipulator1), null), first);
            if (second > 0)
                Stack.SetCount((Store(Manipulator1, stackAutomatically: false), null), second);
        });
        await Place("MachineFrame");
        await RunSeconds(5);
        var picker = GetWindow<SimpleRadialMenu>();
        var options = Descendants(picker).OfType<RadialMenuButton>().ToArray();
        Assert.That(options, Has.Length.EqualTo(2));
        await ClickControl(options.Single(o => o.ToolTip == boardName));
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Stored(spare) && !Stored(chosen));
            Assert.That(SComp<TransformComponent>(duplicate).ParentUid, Is.EqualTo(MapData.Grid.Owner));
            var remaining = SEntMan.AllEntities<StackComponent>()
                .Where(e => e.Comp.StackTypeId == "Manipulator" && Stored(e.Owner));
            Assert.That(remaining.Sum(e => e.Comp.Count), Is.EqualTo(first + second - 4));
            Assert.That(Stored(screw) && Stored(wrench));
            crowbar = Store("Crowbar");
            cutters = Store("Wirecutter");
            UseVerb(Built(machine).Single(), "Auto-deconstruct");
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Built(machine), Is.Empty);
            Assert.That(Built("MachineFrame"), Is.Empty);
            Assert.That(Built("UnfinishedMachineFrame"), Is.Empty);
            Assert.That(Stored(crowbar) && Stored(cutters) && Stored(screw));
            Assert.That(SEntMan.EntityExists(chosen));
            var recovered = SEntMan.AllEntities<StackComponent>().Where(e => e.Comp.StackTypeId == "Manipulator" &&
                SComp<TransformComponent>(e.Owner).ParentUid == MapData.Grid.Owner);
            Assert.That(recovered.Sum(e => e.Comp.Count), Is.EqualTo(4));
            Assert.That(SComp<TransformComponent>(chosen).ParentUid, Is.EqualTo(MapData.Grid.Owner));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task IdenticalMachineBoardsShareOneChoice(bool moveFirst)
    {
        EntityUid first = default, second = default, named = default;
        await Server.WaitAssertion(() =>
        {
            var frame = SEntMan.SpawnAtPosition("MachineFrame", SEntMan.GetCoordinates(TargetCoords));
            first = Create("AutolatheMachineCircuitboard");
            Assert.That(HandSys.TryPickup(SPlayer, first));
            second = Store("AutolatheMachineCircuitboard");
            named = Store("AutolatheMachineCircuitboard");
            Server.System<MetaDataSystem>().SetEntityName(named, "Reserved board");
            UseVerb(frame, "Resume construction");
        });
        await RunTicks(8);
        var options = Descendants(GetWindow<SimpleRadialMenu>()).OfType<RadialMenuButton>().ToArray();
        Assert.That(options.Select(o => o.ToolTip), Is.EquivalentTo(new[] { "autolathe machine board", "Reserved board" }));
        if (moveFirst)
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(HandSys.TryDrop(SPlayer, first));
                Assert.That(HandSys.TryPickup(Create("MobHuman"), first));
            });
        }
        await ClickControl(options.Single(o => o.ToolTip == "autolathe machine board"));
        await RunTicks(8);
        await Server.WaitAssertion(() =>
        {
            var frame = SComp<MachineFrameComponent>(Built("MachineFrame").Single());
            Assert.That(frame.BoardContainer.ContainedEntities.Single(), Is.EqualTo(moveFirst ? second : first));
            Assert.That(Stored(second), Is.EqualTo(!moveFirst));
            Assert.That(Stored(named));
        });
    }

    [Test]
    public async Task OnlyBoardsPromptForOneCandidate()
    {
        await Server.WaitAssertion(() =>
        {
            Store("SheetSteel10");
            Store("CableApcStack10");
            Store("Wrench");
            Store("Screwdriver");
            Store("ProtolatheMachineCircuitboard");
            Stack.SetCount((Store(Manipulator1), null), 4);
            Store("Beaker");
            Store("Beaker");
        });
        await Place("MachineFrame");
        await RunSeconds(5);
        var board = Descendants(GetWindow<SimpleRadialMenu>()).OfType<RadialMenuButton>().Single();
        Assert.That(board.ToolTip, Is.EqualTo("protolathe machine board"));
        await ClickControl(board);
        await RunSeconds(1);
        var beakers = Descendants(GetWindow<SimpleRadialMenu>()).OfType<RadialMenuButton>().ToArray();
        Assert.That(beakers, Has.Length.EqualTo(2));
        await ClickControl(beakers[0]);
        // The last matching beaker is ordinary stock and should go straight into the frame.
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(Built("Protolathe"), Has.Length.EqualTo(1)));
    }

    [Test]
    public async Task OnlyTimedWorkShowsProgressForOneRecipe()
    {
        await Server.WaitAssertion(() => Store("SheetSteel10"));
        var panels = 0;
        void OnChildAdded(Control child)
        {
            if (child.Name == "QuickBuildStatus")
                panels++;
        }

        // Count actual additions to catch even a panel that closed within the same frame.
        await Client.WaitPost(() => UiMan.WindowRoot.OnChildAdded += OnChildAdded);
        try
        {
            await Client.WaitPost(() => CConSys.TryStartItemConstruction("MetalRod"));
            await RunTicks(15);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CConSys.RecentBuilds[0].PrototypeId, Is.EqualTo("MetalRod"));
                Assert.That(panels, Is.Zero);
            });
            await Place("Wall");
            await RunSeconds(0.5f);
            await Client.WaitAssertion(() => Assert.That(panels, Is.EqualTo(1)));
            await RunSeconds(4);
            await Client.WaitAssertion(() =>
            {
                Assert.That(panels, Is.EqualTo(1));
                Assert.That(UiMan.WindowRoot.Children.Any(c => c.Name == "QuickBuildStatus"), Is.False);
            });
        }
        finally
        {
            await Client.WaitPost(() => UiMan.WindowRoot.OnChildAdded -= OnChildAdded);
        }
    }

    [Test]
    public async Task CatalogueAndWheel()
    {
        EntityUid steel = default;
        await Server.WaitAssertion(() => steel = Store("SheetSteel10"));
        await Client.WaitPost(() => CConSys.TryStartItemConstruction("MetalRod"));
        await RunTicks(15);
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        var wheelButton = GetWindow<ConstructionMenu>().CompactButton;
        Assert.That(wheelButton.Text, Does.Contain("Recent builds wheel").And.Contain("Hold"));
        await ClickControl<ConstructionMenu>("CompactButton");
        await ClickControl<RecentBuildsWindow>("QuickBuildToggle");
        Assert.That(CConSys.QuickBuild, Is.False);
        await ClickControl<RecentBuildsWindow>("QuickBuildToggle");
        var wheel = GetWindow<RecentBuildsWindow>();
        var ring = GetControlFromField<RadialContainer>("Wheel", wheel);
        var slot = ring.GetChild(0);
        await ClickControl(slot, EngineKeyFunctions.UIRightClick);
        Assert.That(CConSys.RecentBuilds[0].Pinned);
        await ClickControl(slot, ContentKeyFunctions.AltActivateItemInWorld);
        await RunTicks(12);
        await Server.WaitAssertion(() => Assert.That(Stack.GetCount(steel), Is.EqualTo(9)));
        await ClickControl(slot);
        await RunTicks(12);
        await Server.WaitAssertion(() => Assert.That(Stack.GetCount(steel), Is.EqualTo(8)));
        await Client.WaitAssertion(() =>
        {
            var recipes = CProtoMan.EnumeratePrototypes<ConstructionPrototype>()
                .Where(p => p.ID != "MetalRod" && !p.Hide && CConSys.TryGetRecipePrototype(p.ID, out _)).Take(12).ToArray();
            foreach (var recipe in recipes)
                CConSys.RecordBuild(recipe.ID);
            Assert.That(CConSys.RecentBuilds[0], Is.EqualTo(("MetalRod", true)));
            Assert.That(CConSys.RecentBuilds.Skip(1).Select(slot => slot.PrototypeId),
                Is.EqualTo(recipes.Reverse().Take(11).Select(p => p.ID)));
            Assert.That(ring.ChildCount, Is.EqualTo(12));
            Assert.That(ring.CalculatedRadius, Is.Positive);
            var center = wheel.Size / 2;
            Control? Hit(Vector2 point) => UiMan.MouseGetControl(
                new ScreenCoordinates(wheel.GlobalPixelPosition + point * wheel.UIScale, wheel.Window!.Id));
            Assert.That(Hit(center), Is.SameAs(wheel));
            Assert.That(Hit(Vector2.One)?.GetSelfAndLogicalAncestors(), Does.Not.Contain(wheel));
            foreach (var sector in ring.Children)
            {
                var direction = Vector2.Normalize(sector.Position + sector.Size / 2 - center);
                // Both points lie outside the icon, within the full clickable wedge.
                Assert.That(Hit(center + direction * (ring.CalculatedRadius * ring.InnerRadiusMultiplier + 4)), Is.SameAs(sector));
                Assert.That(Hit(center + direction * (ring.CalculatedRadius * ring.OuterRadiusMultiplier - 4)), Is.SameAs(sector));
            }
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(UiMan.KeyboardFocused, Is.Null);
            wheel.MoveWithinScreen(new Vector2(-20, -40));
            Assert.That(wheel.Position, Is.EqualTo(Vector2.Zero));
            wheel.MoveWithinScreen(new Vector2(30, 60));
        });
        await ClickControl(slot, EngineKeyFunctions.UIRightClick);
        Assert.That(CConSys.RecentBuilds[0].Pinned, Is.False);
        var saved = wheel.Position;
        await ClickControl<RecentBuildsWindow>("CloseButton");
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        Assert.That(UiMan.WindowRoot.Children.OfType<RecentBuildsWindow>(), Is.Empty);
        await ClickControl<ConstructionMenu>("CompactButton");
        Assert.That(GetWindow<RecentBuildsWindow>().Position, Is.EqualTo(saved));
        await ClickControl<RecentBuildsWindow>("ExpandButton");
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
    }

    [Test]
    public async Task HoldKeepsWheelOpenAfterRelease()
    {
        // Start closed, then summon the same wheel again while open and from the catalogue.
        await RunTicks(4);
        await HoldAndRelease();
        await HoldAndRelease();
        await ClickControl<RecentBuildsWindow>("ExpandButton");
        await HoldAndRelease();
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        Assert.That(UiMan.WindowRoot.Children.OfType<RecentBuildsWindow>(), Is.Empty);
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);
        Assert.That(GetWindow<ConstructionMenu>().IsOpen);
        Assert.That(UiMan.WindowRoot.Children.OfType<RecentBuildsWindow>(), Is.Empty);
        await PressKey(ContentKeyFunctions.OpenCraftingMenu);

        async Task HoldAndRelease()
        {
            await SetKey(ContentKeyFunctions.OpenCraftingMenu, BoundKeyState.Down);
            await RunSeconds(0.5f);
            var wheel = GetWindow<RecentBuildsWindow>();
            var position = wheel.Position;
            await SetKey(ContentKeyFunctions.OpenCraftingMenu, BoundKeyState.Up);
            await RunTicks(3);
            Assert.That(GetWindow<RecentBuildsWindow>(), Is.SameAs(wheel));
            Assert.That(wheel.Position, Is.EqualTo(position));
            Assert.That(UiMan.WindowRoot.Children.OfType<ConstructionMenu>(), Is.Empty);
        }
    }
}
