using System;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Construction.Components;
using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Lock;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.Wires;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockStarterMachineComponent : Component;

[RegisterComponent]
public sealed partial class SpaceBlockLatheComponent : Component
{
    [DataField] public ProtoId<LatheRecipePackPrototype>[] ExtraPacks = [];
}

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedLatheSystem _lathes = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private LockSystem _locks = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private DamageableSystem _damage = default!;

    private static readonly ProtoId<LatheRecipePackPrototype> AutolatheTools = "ToolsStatic";
    private static readonly ProtoId<LatheRecipePackPrototype> ScannerPack = "SpaceBlockScanners";

    private void InitializeFabrication()
    {
        SubscribeLocalEvent<SpaceBlockStarterMachineComponent, MapInitEvent>(SecureStarterMachine);
        SubscribeLocalEvent<SpaceBlockLatheComponent, LatheGetRecipesEvent>(UnlockRecipes);
        SubscribeLocalEvent<LatheComponent, LatheGetRecipesEvent>(AddScannerRecipes);
        SubscribeLocalEvent<SpaceBlockHubComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeActivatableUIOpenEvent>(OnBeforeOpen);
        SubscribeLocalEvent<SpaceBlockHubComponent, SpaceBlockOrder>(OnOrder);
        SubscribeLocalEvent<SpaceBlockHubComponent, DamageDealtEvent>(OnHubDamage, after: [typeof(DamageableSystem)]);
    }

    private void SecureStarterMachine(Entity<SpaceBlockStarterMachineComponent> machine, ref MapInitEvent args)
    {
        // Both manual work and Quickbuild use the inherited construction graph. Keeping the
        // machine and its internal parts intact also preserves the map's original silo links.
        RemCompDeferred<ConstructionComponent>(machine);
        RemCompDeferred<AnchorableComponent>(machine);
        RemCompDeferred<WiresPanelComponent>(machine);
        // Self-powered starter machines otherwise draw their inherited idle and working loads from nearby LV cables.
        RemCompDeferred<ExtensionCableReceiverComponent>(machine);
    }

    // Let the upstream lathe check materials and run the queue. Unlock the same packs for
    // both the UI and the server's recipe validation, including research and emag recipes.
    private void UnlockRecipes(EntityUid uid, SpaceBlockLatheComponent machine, LatheGetRecipesEvent args)
    {
        _lathes.AddRecipesFromPacks(args.Recipes, args.Comp.DynamicPacks);
        _lathes.AddRecipesFromPacks(args.Recipes, machine.ExtraPacks);
        if (TryComp<EmagLatheRecipesComponent>(uid, out var emag))
        {
            _lathes.AddRecipesFromPacks(args.Recipes, emag.EmagStaticPacks);
            _lathes.AddRecipesFromPacks(args.Recipes, emag.EmagDynamicPacks);
        }
    }

    // Include player-built autolathes without giving them the starter machine's research unlocks.
    private void AddScannerRecipes(EntityUid uid, LatheComponent lathe, LatheGetRecipesEvent args)
    {
        if (lathe.StaticPacks.Contains(AutolatheTools) && ActiveMatch() != null)
            args.Recipes.UnionWith(_prototypes.Index(ScannerPack).Recipes);
    }

    private void Supply(SpaceBlockRuleComponent match, SpaceBlockBase home, SpaceBlockBase enemy)
    {
        if (home.Lost || !TryComp<SpaceBlockHubComponent>(home.Hub, out var hub))
            return;

        // Compensate for half the relative roster gap, up to 50% faster in a 2v1.
        var rate = home.Members > 0 && home.Members < enemy.Members
            ? Math.Min(1.5, 1 + (enemy.Members - home.Members) / (2d * home.Members))
            : 1;
        var changed = rate != hub.Rate;
        var now = Timing.CurTime;
        if (changed)
        {
            // Preserve the fraction of each timer already completed across roster changes.
            var scale = hub.Rate / rate;
            hub.Rate = rate;
            hub.NextSheet = now + (hub.NextSheet - now) * scale;
            foreach (var member in match.Members.Values)
            {
                if (member.Team == hub.Team && member.RespawnAt is { } due && due > now)
                    member.RespawnAt = now + (due - now) * scale;
            }
        }

        if (now >= hub.NextSheet)
        {
            hub.NextSheet = now + TimeSpan.FromSeconds(hub.SheetInterval);
            if (hub.Steel < hub.Capacity)
            {
                hub.Steel++;
                changed = true;
            }
        }

        if (changed && _ui.IsUiOpen(home.Hub, SpaceBlockHubUiKey.Key))
            SendStock((home.Hub, hub));
    }

    private bool CanOrder(Entity<SpaceBlockHubComponent> hub, EntityUid user)
    {
        return GameTicker.RunLevel == GameRunLevel.InRound && !Gone(hub) &&
               TryComp<SpaceBlockPlayerComponent>(user, out var player) && !player.Watching &&
               player.Team == hub.Comp.Team && ActiveMatch() is { } match && match.Base(hub.Comp.Team).Hub == hub.Owner &&
               _actions.CanInteract(user, hub) && _interaction.InRangeUnobstructed(user, hub.Owner);
    }

    private void OnOpenAttempt(Entity<SpaceBlockHubComponent> hub, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!CanOrder(hub, args.User))
            args.Cancel();
    }

    private void OnBeforeOpen(Entity<SpaceBlockHubComponent> hub, ref BeforeActivatableUIOpenEvent args) => SendStock(hub);

    private void SendStock(Entity<SpaceBlockHubComponent> hub)
    {
        var stock = hub.Comp;
        _ui.SetUiState(hub.Owner, SpaceBlockHubUiKey.Key,
            new SpaceBlockStock(stock.Steel, stock.Capacity, stock.SheetInterval, stock.Products));
    }

    private void OnOrder(Entity<SpaceBlockHubComponent> hub, ref SpaceBlockOrder args)
    {
        var stock = hub.Comp;
        if ((uint) args.Index >= stock.Products.Length ||
            !_ui.IsUiOpen(hub.Owner, SpaceBlockHubUiKey.Key, args.Actor) || !CanOrder(hub, args.Actor))
            return;

        var product = stock.Products[args.Index];
        if (product.Cost > stock.Steel)
            return;

        stock.Steel -= product.Cost;
        var item = SpawnAtPosition(product.Item, Transform(args.Actor).Coordinates);
        if (product.Count > 1)
            _stacks.SetCount((item, null), product.Count);
        Deliver(args.Actor, item);
        _audio.PlayEntity(stock.BuySuccessSound, args.Actor, args.Actor);
        SendStock(hub);
    }

    private void Deliver(EntityUid user, EntityUid item)
    {
        if (!TryComp<StackComponent>(item, out var stack))
        {
            _hands.TryPickupAnyHand(user, item);
            return;
        }

        // Fill existing stacks before spending a free hand or backpack slot. A partial merge leaves
        // the remainder on the original entity, which started at the buyer's feet.
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (_stacks.TryMergeStacks((item, stack), held, out _) && stack.Count == 0)
                return;
        }

        var slots = _inventory.GetSlotEnumerator(user);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } bag || !TryComp<StorageComponent>(bag, out var storage) ||
                _locks.IsLocked(bag) || !_storage.CanInsert(bag, item, out _, storage))
                continue;

            foreach (var stored in storage.Container.ContainedEntities)
            {
                if (_stacks.TryMergeStacks((item, stack), stored, out _) && stack.Count == 0)
                    return;
            }
        }

        if (!_hands.TryPickupAnyHand(user, item) && _inventory.TryGetSlotEntity(user, "back", out var back) &&
            TryComp<StorageComponent>(back, out var backpack) && !_locks.IsLocked(back.Value))
            _storage.Insert(back.Value, item, out _, user, backpack);
    }

    private void OnHubDamage(Entity<SpaceBlockHubComponent> hub, ref DamageDealtEvent args)
    {
        if (Gone(hub) || ActiveMatch() is not { } match || !_destructible.TryGetDestroyedAt(hub.Owner, out var maximum))
            return;

        var home = match.Base(hub.Comp.Team);
        var damage = _damage.GetPositiveDamage((hub.Owner, Comp<DamageableComponent>(hub.Owner))).GetTotal();
        var integrity = (int) Math.Ceiling(100 * (1 - damage.Float() / maximum.Value.Float()));
        if (home.Hub != hub.Owner || integrity == home.Integrity)
            return;

        home.Integrity = Math.Clamp(integrity, 0, 100);
        foreach (var member in match.Members.Values)
        {
            if (member.Team == hub.Comp.Team && member.Body is { } body && !Gone(body))
                UpdateStatus(match, body);
        }
    }
}
