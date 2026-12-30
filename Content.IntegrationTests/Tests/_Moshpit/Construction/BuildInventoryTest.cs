#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Server.Construction;
using Content.Shared.Inventory;
using Content.Shared.Lock;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class BuildInventoryTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private EntityUid Create(string prototype) => SEntMan.SpawnAtPosition(prototype, SEntMan.GetCoordinates(PlayerCoords));

    [Test, RunOnSide(Side.Server)]
    public void BorrowAndReturn()
    {
        var build = Server.System<BuildInventorySystem>();
        var inventory = Server.System<InventorySystem>();
        var storage = Server.System<SharedStorageSystem>();
        var belt = Create("ClothingBeltUtility");
        var uniform = Create("ClothingUniformJumpsuitColorGrey");
        var wrench = Create("Wrench");
        var screwdriver = Create("Screwdriver");
        var held = Create("Crowbar");
        var other = Create("MobHuman");
        Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"));
        Assert.That(inventory.TryEquip(SPlayer, belt, "belt"));
        Assert.That(inventory.TryEquip(SPlayer, screwdriver, "pocket1"));
        Assert.That(storage.Insert(belt, wrench, out _));
        var stored = SEntMan.GetComponent<StorageComponent>(belt).StoredItems;
        var original = stored[wrench];
        Assert.That(HandSys.TryPickup(SPlayer, held));
        Assert.That(build.Items(SPlayer), Is.EqualTo(new[] { held, screwdriver, wrench }));
        Assert.That(build.CanEquip(SPlayer, Create("Wirecutter")), Is.True);
        Assert.That(build.CanEquip(other, wrench), Is.False);
        Assert.That(build.CanEquip(SPlayer, wrench));
        Assert.That(build.TryEquip(SPlayer, wrench, out var fromBelt));
        Assert.That(fromBelt, Is.Not.Null);
        Assert.That(HandSys.IsHolding(SPlayer, wrench));
        Assert.That(build.TryEquip(SPlayer, wrench, out var alreadyHeld));
        Assert.That(alreadyHeld, Is.Null);
        Assert.That(build.CanEquip(SPlayer, screwdriver), Is.False);
        Assert.That(build.TryEquip(SPlayer, screwdriver, out _), Is.False);
        build.Return(fromBelt);
        Assert.That(stored[wrench], Is.EqualTo(original));
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(held));

        Assert.That(build.TryEquip(SPlayer, screwdriver, out var fromPocket));
        build.Return(fromPocket);
        Assert.That(inventory.TryGetSlotEntity(SPlayer, "pocket1", out var returned));
        Assert.That(returned, Is.EqualTo(screwdriver));
        Assert.That(build.TryEquip(SPlayer, screwdriver, out fromPocket));
        Assert.That(HandSys.TryDrop(SPlayer, screwdriver));
        Assert.That(HandSys.TryPickup(other, screwdriver));
        build.Return(fromPocket);
        Assert.That(HandSys.IsHolding(other, screwdriver));

        Assert.That(build.TryEquip(SPlayer, wrench, out fromBelt));
        Assert.That(inventory.TryUnequip(SPlayer, "belt"));
        Assert.That(inventory.TryEquip(other, belt, "belt"));
        build.Return(fromBelt);
        Assert.That(HandSys.IsHolding(SPlayer, wrench));
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(held));
    }

    [Test, RunOnSide(Side.Server)]
    public void StorageIngredientsMustBeLooseEmptyAndAccessible()
    {
        var build = Server.System<BuildInventorySystem>();
        var bag = Create("ClothingBackpack");
        Assert.That(Server.System<InventorySystem>().TryEquip(SPlayer, bag, "back"));
        Assert.That(build.Items(SPlayer), Is.Empty);

        var kit = Create("MedkitCombat");
        var storage = Server.System<SharedStorageSystem>();
        Assert.That(storage.Insert(bag, kit, out _));
        Assert.That(build.Items(SPlayer), Is.EqualTo(new[] { kit }));
        SEntMan.AddComponent<LockComponent>(kit);
        Assert.That(build.Items(SPlayer), Is.Empty);
        SEntMan.RemoveComponent<LockComponent>(kit);

        var gauze = Create("Gauze1");
        Assert.That(storage.Insert(kit, gauze, out _));
        Assert.That(build.Items(SPlayer), Is.EqualTo(new[] { gauze }));
    }

    [Test, RunOnSide(Side.Server)]
    public void OnlyAccessibleLooseItems()
    {
        var build = Server.System<BuildInventorySystem>();
        var other = Create("MobHuman");
        var held = Create("Wrench");
        Assert.That(HandSys.TryPickup(other, held));
        var bag = Create("ClothingBackpack");
        var stored = Create("Wirecutter");
        Assert.That(Server.System<SharedStorageSystem>().Insert(bag, stored, out _));
        var origin = SEntMan.GetCoordinates(PlayerCoords);
        var distant = SEntMan.SpawnAtPosition("Wrench", origin.Offset(new Vector2(2.5f, 0)));
        var loose = SEntMan.SpawnAtPosition("Wrench", origin.Offset(new Vector2(1.8f, 0)));
        Assert.That(build.Items(SPlayer), Is.EqualTo(new[] { loose }));
        Assert.That(build.CanSource(SPlayer, held), Is.False);
        Assert.That(build.CanSource(SPlayer, stored), Is.False);
        Assert.That(build.CanSource(SPlayer, distant), Is.False);
        SEntMan.SpawnAtPosition("WallSolid", SEntMan.GetCoordinates(TargetCoords));
        Assert.That(build.Items(SPlayer), Is.Empty);
        Assert.That(build.CanSource(SPlayer, loose), Is.False);
    }

    [Test, RunOnSide(Side.Server)]
    public void ConsolidateAccessibleStacks()
    {
        var build = Server.System<BuildInventorySystem>();
        var storage = Server.System<SharedStorageSystem>();
        var bag = Create("ClothingBackpack");
        Assert.That(Server.System<InventorySystem>().TryEquip(SPlayer, bag, "back"));
        var held = Create("SheetSteel1");
        var stored = Create("SheetSteel10");
        Assert.That(HandSys.TryPickup(SPlayer, held));
        Assert.That(storage.Insert(bag, stored, out _));
        Assert.That(storage.Insert(bag, Create("SheetPlasteel"), out _));
        Assert.That(build.FindStacks(SPlayer, "Steel", 12), Is.Null);
        Assert.That(Stack.GetCount(held), Is.EqualTo(1));
        Assert.That(Stack.GetCount(stored), Is.EqualTo(10));
        var stacks = build.FindStacks(SPlayer, "Steel", 4)!;
        Assert.That(build.Consolidate(SPlayer, stacks));
        Assert.That(stacks.Target, Is.EqualTo(held));
        Assert.That(Stack.GetCount(held), Is.EqualTo(4));
        Assert.That(Stack.GetCount(stored), Is.EqualTo(7));

        Assert.That(build.TryEquip(SPlayer, stored, out var loan));
        SEntMan.AddComponent<LockComponent>(bag);
        build.Return(loan);
        Assert.That(HandSys.IsHolding(SPlayer, stored));
        Assert.That(HandSys.TryDrop(SPlayer, stored));
        Assert.That(storage.Insert(bag, stored, out _));
        Assert.That(build.Items(SPlayer), Is.EqualTo(new[] { held }));
        Assert.That(build.TryEquip(SPlayer, stored, out _), Is.False);
        Assert.That(build.FindStacks(SPlayer, "Steel", 5), Is.Null);
        var floor = Create("SheetSteel10");
        stacks = build.FindStacks(SPlayer, "Steel", 5)!;
        Assert.That(Stack.GetCount(floor), Is.EqualTo(10));
        Assert.That(build.Consolidate(SPlayer, stacks));
        Assert.That(Stack.GetCount(floor), Is.EqualTo(9));
        Assert.That(Stack.GetCount(held), Is.EqualTo(5));
        Assert.That(Stack.GetCount(stored), Is.EqualTo(7));
    }
}
