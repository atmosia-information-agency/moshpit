using System;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Lock;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockHubComponent : Component
{
    [DataField(required: true)] public SpaceBlockTeam Team;
    [DataField(required: true)] public SpaceBlockProduct[] Products = [];
    [DataField] public SoundSpecifier? BuySuccessSound;
    [DataField] public int Steel = 60;
    [DataField] public int Capacity = 120;
    [DataField] public int SecondsPerSheet = 3;
    public EntityUid Rule;
    public double Rate = 1;
    public double SheetInterval => SecondsPerSheet / Rate;
    public TimeSpan NextSheet;
}

public sealed partial class SpaceBlockHubSystem : EntitySystem
{
    private const int PointsPerDiamond = 30;

    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private LockSystem _locks = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeDamageChangedEvent>(OnHubHit);
        SubscribeLocalEvent<SpaceBlockHubComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeActivatableUIOpenEvent>(OnBeforeOpen);
        SubscribeLocalEvent<SpaceBlockHubComponent, SpaceBlockOrder>(OnOrder);
        SubscribeLocalEvent<SpaceBlockHubComponent, InteractUsingEvent>(OnDeposit);
    }

    private void OnHubHit(Entity<SpaceBlockHubComponent> hub, ref BeforeDamageChangedEvent args)
    {
        if (TryComp<SpaceBlockPlayerComponent>(args.Origin, out var player) && player.Team == hub.Comp.Team)
            args.Cancelled = true;
    }

    public void SetRate(Entity<SpaceBlockHubComponent> hub, double rate)
    {
        var now = _timing.CurTime;
        hub.Comp.NextSheet = now + (hub.Comp.NextSheet - now) * (hub.Comp.Rate / rate);
        hub.Comp.Rate = rate;
        if (_ui.IsUiOpen(hub.Owner, SpaceBlockHubUiKey.Key))
            SendStock(hub);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return;

        var now = _timing.CurTime;
        var hubs = EntityQueryEnumerator<SpaceBlockHubComponent>();
        while (hubs.MoveNext(out var uid, out var hub))
        {
            if (now < hub.NextSheet || !hub.Rule.IsValid() || !_ticker.IsGameRuleActive(hub.Rule))
                continue;

            hub.NextSheet = now + TimeSpan.FromSeconds(hub.SheetInterval);
            if (hub.Steel >= hub.Capacity)
                continue;

            hub.Steel++;
            if (_ui.IsUiOpen(uid, SpaceBlockHubUiKey.Key))
                SendStock((uid, hub));
        }
    }

    private bool CanOrder(Entity<SpaceBlockHubComponent> hub, EntityUid user)
    {
        return _ticker.RunLevel == GameRunLevel.InRound && !TerminatingOrDeleted(hub) &&
               !EntityManager.IsQueuedForDeletion(hub) &&
               TryComp<SpaceBlockPlayerComponent>(user, out var player) && !player.Watching &&
               player.Team == hub.Comp.Team && hub.Comp.Rule.IsValid() && _ticker.IsGameRuleActive(hub.Comp.Rule) &&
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

    private void OnDeposit(Entity<SpaceBlockHubComponent> hub, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack) || stack.StackTypeId != "Diamond" ||
            stack.Unlimited || stack.Count <= 0 || EntityManager.IsQueuedForDeletion(args.Used) ||
            _hands.GetActiveItem(args.User) != args.Used || !CanOrder(hub, args.User))
            return;

        args.Handled = true;
        var stock = hub.Comp;
        // Only take whole diamonds that fit at full value. Leave the remainder in hand.
        var count = Math.Min(stack.Count, (stock.Capacity - stock.Steel) / PointsPerDiamond);
        if (count <= 0)
        {
            _popup.PopupEntity(Loc.GetString("spaceblock-shop-no-room", ("points", PointsPerDiamond)), hub, args.User);
            return;
        }

        if (!_stacks.TryUse((args.Used, stack), count))
            return;

        var points = count * PointsPerDiamond;
        stock.Steel += points;
        _popup.PopupEntity(Loc.GetString("spaceblock-shop-deposited", ("points", points),
            ("balance", stock.Steel), ("capacity", stock.Capacity)), hub, args.User);
        if (_ui.IsUiOpen(hub.Owner, SpaceBlockHubUiKey.Key))
            SendStock(hub);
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
}
