using System.Collections.Generic;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Construction;

public sealed record BuildLoan(EntityUid User, EntityUid Item, EntityUid Owner, string Slot, ItemStorageLocation? Location);

public sealed partial class BuildInventorySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private LockSystem _locks = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private const SlotFlags LooseItems = SlotFlags.POCKET | SlotFlags.SUITSTORAGE;

    private bool Live(EntityUid uid) => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool IsItem(EntityUid user, EntityUid item)
    {
        if (!Live(item) || !HasComp<ItemComponent>(item) || HasComp<VirtualItemComponent>(item) ||
            HasComp<ActorComponent>(item) || !_actions.CanInteract(user, item))
            return false;

        // Recipes can consume the container itself (e.g. a medkit). Recheck emptiness at commit
        // so anything put inside during the build is never deleted with the ingredient.
        return !TryComp<StorageComponent>(item, out var storage) ||
               storage.Container is { Count: 0 } && CanAccessStorage(item, storage);
    }

    private bool CanAccessStorage(EntityUid bag, StorageComponent storage)
    {
        if (!storage.ShowVerb || !_ui.HasUi(bag, StorageComponent.StorageUiKey.Key) || _locks.IsLocked(bag))
            return false;

        var attempt = new StorageInteractAttemptEvent(Silent: true);
        RaiseLocalEvent(bag, ref attempt);
        return !attempt.Cancelled;
    }

    // Only descend through ordinary, user-accessible storage, never arbitrary entity containers.
    private IEnumerable<Entity<StorageComponent>> CarriedStorage(EntityUid user)
    {
        var bags = new List<EntityUid>();
        foreach (var item in _inventory.GetHandOrInventoryEntities(user))
        {
            if (HasComp<StorageComponent>(item))
                bags.Add(item);
        }

        for (var i = 0; i < bags.Count; i++)
        {
            var bag = bags[i];
            if (!Live(bag) || HasComp<ActorComponent>(bag) || !TryComp<StorageComponent>(bag, out var storage) ||
                storage.Container == null || !_actions.CanInteract(user, bag) || !CanAccessStorage(bag, storage))
                continue;

            yield return (bag, storage);
            foreach (var child in storage.Container.ContainedEntities)
            {
                if (HasComp<StorageComponent>(child))
                    bags.Add(child);
            }
        }
    }

    public List<EntityUid> Items(EntityUid user)
    {
        var items = new List<EntityUid>();
        if (!Live(user))
            return items;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (IsItem(user, held))
                items.Add(held);
        }

        var slots = _inventory.GetSlotEnumerator(user, LooseItems);
        while (slots.NextItem(out var item, out var slot))
        {
            if (IsItem(user, item) && _inventory.CanUnequip(user, slot.Name, out _))
                items.Add(item);
        }

        foreach (var (_, storage) in CarriedStorage(user))
        {
            foreach (var stored in storage.Container.ContainedEntities)
            {
                if (IsItem(user, stored) && storage.StoredItems.ContainsKey(stored) &&
                    _containers.CanRemove(stored, storage.Container))
                    items.Add(stored);
            }
        }
        return items;
    }

    private bool TrySource(EntityUid user, EntityUid item, out BuildLoan? source)
    {
        source = null;
        if (!Live(user) || !IsItem(user, item))
            return false;

        if (_hands.IsHolding(user, item))
            return true;

        if (!_containers.TryGetContainingContainer(item, out var container))
            return false;

        if (container.Owner == user)
        {
            if (!_inventory.InSlotWithAnyFlags(item, LooseItems) || !_inventory.CanUnequip(user, container.ID, out _))
                return false;

            source = new BuildLoan(user, item, user, container.ID, null);
            return true;
        }

        foreach (var (bag, storage) in CarriedStorage(user))
        {
            if (container != storage.Container || !storage.StoredItems.TryGetValue(item, out var location) ||
                !_containers.CanRemove(item, container))
                continue;

            source = new BuildLoan(user, item, bag, container.ID, location);
            return true;
        }
        return false;
    }

    public bool CanEquip(EntityUid user, EntityUid item) =>
        TrySource(user, item, out var source) && (source == null || _hands.CanPickupAnyHand(user, item));

    public bool TryEquip(EntityUid user, EntityUid item, out BuildLoan? loan)
    {
        loan = null;
        if (!TrySource(user, item, out var source))
            return false;
        if (source == null)
            return true;

        if (!_hands.TryPickupAnyHand(user, item) || !Live(item) || !_hands.IsHolding(user, item))
            return false;

        loan = source;
        return true;
    }

    public void Return(BuildLoan? loan)
    {
        if (loan == null || !Live(loan.User) || !IsItem(loan.User, loan.Item) || !_hands.CanDrop(loan.User, loan.Item))
            return;

        var (user, item, owner, slot, location) = loan;
        if (owner == user)
        {
            _inventory.TryEquip(user, item, slot, silent: true);
            return;
        }

        // The original bag may have changed hands or become locked during the do-after.
        foreach (var (bag, storage) in CarriedStorage(user))
        {
            if (bag != owner)
                continue;

            if (location != null && _storage.InsertAt((bag, storage), item, location.Value, out _, user, stackAutomatically: false))
                return;

            _storage.Insert(bag, item, out _, user, storage, stackAutomatically: false);
            return;
        }
    }

    public bool Consolidate(EntityUid user, ProtoId<StackPrototype> type, int count, out EntityUid stack)
    {
        stack = default;
        if (count <= 0)
            return false;

        var candidates = new List<EntityUid>();
        EntityUid? recipient = null;
        long total = 0;
        foreach (var item in Items(user))
        {
            if (!TryComp<StackComponent>(item, out var part) || part.StackTypeId != type || part.Count <= 0)
                continue;

            candidates.Add(item);
            total += part.Count;
            if (_stacks.GetMaxCount(part) < count)
                continue;

            // Prefer a held stack even if a bag contains enough on its own: both hands may be occupied.
            if (recipient == null || part.Count >= count &&
                (_hands.IsHolding(user, item) || !_hands.IsHolding(user, recipient)))
                recipient = item;
            if (total >= count)
                break;
        }

        if (total < count || recipient == null)
            return false;

        var target = recipient.Value;
        foreach (var donor in candidates)
        {
            var needed = count - _stacks.GetCount(target);
            if (needed <= 0)
                break;
            if (donor == target)
                continue;
            if (!TrySource(user, donor, out _) || !TrySource(user, target, out _) ||
                !_stacks.TryMergeStacks(donor, target, out _, needed))
                return false;
        }

        if (!TrySource(user, target, out _) || _stacks.GetCount(target) < count)
            return false;

        stack = target;
        return true;
    }
}
