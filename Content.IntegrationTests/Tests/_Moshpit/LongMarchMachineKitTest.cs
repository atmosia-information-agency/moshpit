#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Construction.Components;
using Content.Server.Power.Components;
using Content.Server.Power.Generator;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Power.Generator;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class LongMarchMachineKitTest : InteractionTest
{
    private Verb? FoldVerb(EntityUid machine) => Server.System<SharedVerbSystem>()
        .GetLocalVerbs(machine, SPlayer, typeof(Verb))
        .SingleOrDefault(v => v.Text == Loc.GetString("long-march-fold-machine"));

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestMarchKitMachine
          parent: BaseStructure
          components:
          - type: Fixtures
            fixtures:
              fix1:
                shape: !type:PhysShapeCircle
                  radius: 0.4
                layer: [MachineLayer]
                mask: [MachineMask]

        - type: entity
          id: TestMarchKitClutter
          components:
          - type: Item
          - type: Transform
            anchored: true
          - type: Physics
            bodyType: Static
          - type: Fixtures
            fixtures:
              item:
                shape: !type:PhysShapeCircle
                  radius: 0.1
                mask: [ItemMask]
              blocker:
                shape: !type:PhysShapeCircle
                  radius: 0.3
                mask: [LowImpassable]
        """;

    [Test]
    public async Task OnlyHardFixturesCanBlockUnfoldingByMask()
    {
        var settings = ProtoMan.EnumeratePrototypes<LongMarchFoldingPrototype>().Single();
        var destination = SEntMan.GetCoordinates(TargetCoords);
        var kit = ToServer(await PlaceInHands(settings.Kit.Id));
        var machine = await SpawnEntity("TestMarchKitMachine", destination);
        await Server.WaitAssertion(() =>
        {
            SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer);
            Assert.That(Server.System<SharedContainerSystem>().Insert(machine, SComp<LongMarchMachineKitComponent>(kit).Slot));
        });
        var clutter = await SpawnEntity("TestMarchKitClutter", destination);
        await Interact(null, destination);
        Assert.That(SComp<LongMarchMachineKitComponent>(kit).Slot.ContainedEntity, Is.EqualTo(machine));

        // The item still has a hard fixture, but only the now-soft fixture matches the machine.
        await Server.WaitPost(() =>
        {
            var fixture = Server.System<FixtureSystem>().GetFixtureOrNull(clutter, "blocker")!;
            Server.System<SharedPhysicsSystem>().SetHard(clutter, fixture, false);
        });
        await Interact(clutter, destination);
        Assert.That(SEntMan.EntityExists(kit), Is.False);
        Assert.That(SComp<TransformComponent>(machine).Anchored);
        Assert.That(SEntMan.EntityExists(clutter));
    }

    [Test]
    public async Task RemovingLiveKitReleasesTheMachine()
    {
        await Server.WaitAssertion(() =>
        {
            var settings = ProtoMan.EnumeratePrototypes<LongMarchFoldingPrototype>().Single();
            var coordinates = SEntMan.GetCoordinates(TargetCoords);
            var machine = SEntMan.SpawnAtPosition(settings.Machines.First(), coordinates);
            var kit = SEntMan.SpawnAtPosition(settings.Kit, coordinates);
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.Insert(machine, SComp<LongMarchMachineKitComponent>(kit).Slot));
            Assert.That(SComp<MetaDataComponent>(machine).EntityPaused, Is.True);
            SEntMan.RemoveComponent<LongMarchMachineKitComponent>(kit);
            Assert.That(SComp<MetaDataComponent>(machine).EntityPaused, Is.False);
            Assert.That(containers.IsEntityInContainer(machine), Is.False);
        });
    }

    [Test]
    public async Task OccupantArrivingDuringFoldBlocksPacking()
    {
        EntityUid machine = default;
        var anchored = false;
        await Server.WaitAssertion(() =>
        {
            var settings = ProtoMan.EnumeratePrototypes<LongMarchFoldingPrototype>().Single();
            machine = SEntMan.SpawnAtPosition(settings.Machines.First(), SEntMan.GetCoordinates(TargetCoords));
            anchored = SComp<TransformComponent>(machine).Anchored;
            Assert.That(FoldVerb(machine), Is.Null);
            var status = SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer);
            status.Waiting = true;
            Assert.That(FoldVerb(machine), Is.Null);
            status.Waiting = false;
            var verbs = Server.System<SharedVerbSystem>();
            verbs.ExecuteVerb(FoldVerb(machine)!, SPlayer, machine);
            var fold = ActiveDoAfters.Single();
            verbs.ExecuteVerb(FoldVerb(machine)!, SPlayer, machine);
            Assert.That(ActiveDoAfters.Single().Id, Is.EqualTo(fold.Id));
            var containers = Server.System<SharedContainerSystem>();
            var nested = SEntMan.SpawnAtPosition(null, SEntMan.GetCoordinates(TargetCoords));
            Assert.That(containers.Insert(nested, containers.EnsureContainer<ContainerSlot>(machine, "test-parts")));
            var slot = containers.EnsureContainer<ContainerSlot>(nested, "test-occupant");
            var mob = SEntMan.SpawnAtPosition("MobMouse", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(containers.Insert(mob, slot), Is.True);
            Assert.That(FoldVerb(machine)?.Disabled, Is.True);
        });
        await AwaitDoAfters();
        Assert.That(SComp<TransformComponent>(machine).Anchored, Is.EqualTo(anchored));
        Assert.That(SComp<MetaDataComponent>(machine).EntityPaused, Is.False);
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
    }

    [Test]
    public async Task PackAndReconnectOnFreshFloor()
    {
        var destination = SEntMan.GetCoordinates(PlayerCoords).Offset(Vector2.UnitY);
        var settings = ProtoMan.EnumeratePrototypes<LongMarchFoldingPrototype>().Single();
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer);
            MapSystem.SetTile(MapData.Grid, destination, new Tile(TileMan[Floor].TileId));
            SEntMan.SpawnAtPosition("CableApcExtension", destination);
        });

        var generators = Server.System<GeneratorSystem>();
        var materials = Server.System<SharedMaterialStorageSystem>();
        foreach (var id in settings.Machines)
        {
            EntityUid machine = default, kit = default;
            EntityUid[] boards = [];
            string? material = null;
            var fuel = 0f;
            var facing = Angle.Zero;
            await Server.WaitAssertion(() =>
            {
                machine = SEntMan.SpawnAtPosition(id, SEntMan.GetCoordinates(TargetCoords));
                if (!SComp<TransformComponent>(machine).NoLocalRotation)
                    Transform.SetLocalRotation(machine, Angle.FromDegrees(90));
                facing = SComp<TransformComponent>(machine).LocalRotation;

                if (SEntMan.TryGetComponent<MachineComponent>(machine, out var parts))
                    boards = parts.BoardContainer.ContainedEntities.ToArray();
                if (SEntMan.TryGetComponent<LatheComponent>(machine, out var lathe))
                {
                    var recipes = Server.System<SharedLatheSystem>().GetAllPossibleRecipes(lathe);
                    lathe.Queue.AddLast(new LatheRecipeBatch(recipes.First(), 0, 1));
                    Assert.That(FoldVerb(machine)?.Disabled, Is.True, id.Id);
                    lathe.Queue.Clear();
                    material = recipes.SelectMany(recipe => ProtoMan.Index(recipe).Materials.Keys)
                        .Select(key => key.Id).FirstOrDefault();
                    if (material != null)
                        Assert.That(materials.TryChangeMaterialAmount(machine, material, 43), Is.True, id.Id);
                }
                if (SEntMan.HasComponent<FuelGeneratorComponent>(machine))
                {
                    Assert.That(Transform.AnchorEntity(machine), Is.True);
                    generators.SetFuelGeneratorOn(machine, true);
                    Assert.That(FoldVerb(machine)?.Disabled, Is.True, id.Id);
                    generators.SetFuelGeneratorOn(machine, false);
                    fuel = generators.GetFuel(machine);
                }

                var verb = FoldVerb(machine);
                Assert.That(verb?.Disabled, Is.False, id.Id);
                Server.System<SharedVerbSystem>().ExecuteVerb(verb!, SPlayer, machine);
            });
            await AwaitDoAfters();
            await Server.WaitAssertion(() =>
            {
                kit = HandSys.GetActiveItem(SPlayer)!.Value;
                var backpack = SEntMan.SpawnAtPosition("ClothingBackpack", SEntMan.GetCoordinates(TargetCoords));
                Assert.That(Server.System<SharedStorageSystem>().Insert(backpack, kit, out _), Is.True);
                Assert.That(HandSys.TryPickup(SPlayer, kit), Is.True);
                SEntMan.DeleteEntity(backpack);
                Assert.That(SComp<LongMarchMachineKitComponent>(kit).Slot.ContainedEntity, Is.EqualTo(machine), id.Id);
                Assert.That(SComp<MetaDataComponent>(machine).EntityPaused, Is.True);
                Assert.That(SComp<TransformComponent>(machine).Anchored, Is.False);
                Assert.That(InteractSys.IsAccessible(SPlayer, machine), Is.False);
                if (SEntMan.TryGetComponent<ExtensionCableReceiverComponent>(machine, out var receiver))
                    Assert.That(receiver.Provider, Is.Null);
                if (SEntMan.TryGetComponent<PowerSupplierComponent>(machine, out var supplier))
                    Assert.That(supplier.NetworkSupply.Paused, Is.True);
                if (SEntMan.TryGetComponent<PowerNetworkBatteryComponent>(machine, out var battery))
                    Assert.That(battery.NetworkBattery.Paused, Is.True);
            });

            // Neither waiting explorers nor occupied tiles can consume a loaded kit.
            await Server.WaitPost(() => SComp<LongMarchStatusComponent>(SPlayer).Waiting = true);
            await Interact(null, destination);
            await Server.WaitPost(() => SComp<LongMarchStatusComponent>(SPlayer).Waiting = false);
            await Interact(null, PlayerCoords);
            Assert.That(SComp<LongMarchMachineKitComponent>(kit).Slot.ContainedEntity, Is.EqualTo(machine));
            await Interact(null, destination);
            await RunTicks(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityExists(kit), Is.False, id.Id);
                var pose = SComp<TransformComponent>(machine);
                Assert.That(pose.Anchored, Is.True, id.Id);
                Assert.That(pose.LocalRotation, Is.EqualTo(facing), id.Id);
                Assert.That(Transform.ToMapCoordinates(pose.Coordinates), Is.EqualTo(Transform.ToMapCoordinates(destination)));
                Assert.That(SComp<MetaDataComponent>(machine).EntityPaused, Is.False);
                if (SEntMan.TryGetComponent<MachineComponent>(machine, out var parts))
                    Assert.That(parts.BoardContainer.ContainedEntities, Is.EquivalentTo(boards));
                if (SEntMan.TryGetComponent<ExtensionCableReceiverComponent>(machine, out var receiver))
                    Assert.That(receiver.Provider, Is.Not.Null);
                if (SEntMan.TryGetComponent<PowerSupplierComponent>(machine, out var supplier))
                    Assert.That(supplier.NetworkSupply.Paused, Is.False);
                if (SEntMan.TryGetComponent<PowerNetworkBatteryComponent>(machine, out var battery))
                    Assert.That(battery.NetworkBattery.Paused, Is.False);
                if (material != null)
                    Assert.That(materials.GetMaterialAmount(machine, material), Is.EqualTo(43));
                if (SEntMan.HasComponent<FuelGeneratorComponent>(machine))
                    Assert.That(generators.GetFuel(machine), Is.EqualTo(fuel));
                SEntMan.DeleteEntity(machine);
            });
            await RunTicks(2);
        }
    }
}
