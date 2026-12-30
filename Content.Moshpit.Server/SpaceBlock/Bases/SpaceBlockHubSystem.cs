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
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockHubComponent : Component
{
    [DataField(required: true)] public SpaceBlockTeam Team;
    [DataField(required: true)] public SpaceBlockProduct[] Products = [];
    [DataField] public SoundSpecifier? BuySuccessSound;
    [DataField(required: true)] public int Capacity;
    // Used only to illustrate deposits in the shop. The actual held item supplies its value.
    [DataField] public EntProtoId<HubPointValueComponent>? DepositExample;
    public EntityUid Rule;

    [DataField, Access(typeof(SpaceBlockHubSystem)), ViewVariables(VVAccess.ReadOnly)]
    public int Points;

    [Access(typeof(SpaceBlockHubSystem)), ViewVariables(VVAccess.ReadOnly)]
    public double Rate = 1;
}

/// <summary>Value per unit of the held stack, or per item for non-stackable goods.</summary>
[RegisterComponent]
public sealed partial class HubPointValueComponent : Component
{
    [DataField(required: true)] public int Points;
}

/// <summary>Optional passive income. Hubs without this component rely entirely on deposits.</summary>
[RegisterComponent]
[AutoGenerateComponentPause]
public sealed partial class HubIncomeComponent : Component
{
    [DataField(required: true)] public TimeSpan Interval;
    [AutoPausedField] public TimeSpan NextGrant;
}

public sealed partial class SpaceBlockHubSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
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
        SubscribeLocalEvent<SpaceBlockHubComponent, MapInitEvent>(OnHubInit);
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeDamageChangedEvent>(OnHubHit);
        SubscribeLocalEvent<SpaceBlockHubComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeActivatableUIOpenEvent>(OnBeforeOpen);
        SubscribeLocalEvent<SpaceBlockHubComponent, SpaceBlockOrder>(OnOrder);
        SubscribeLocalEvent<SpaceBlockHubComponent, InteractUsingEvent>(OnDeposit);
        SubscribeLocalEvent<HubIncomeComponent, MapInitEvent>(OnIncomeInit);
        SubscribeLocalEvent<HubIncomeComponent, ComponentShutdown>(OnIncomeShutdown);
    }

    private void OnHubInit(Entity<SpaceBlockHubComponent> hub, ref MapInitEvent args)
    {
        var stock = hub.Comp;
        if (stock.Points < 0 || stock.Points > stock.Capacity)
            throw new InvalidOperationException($"{ToPrettyString(hub)} has {stock.Points} points for capacity {stock.Capacity}.");

        foreach (var product in stock.Products)
        {
            if (!ValidProduct(product, stock.Capacity))
                throw new InvalidOperationException($"{ToPrettyString(hub)} has invalid product {product.Item}: " +
                    $"cost {product.Cost} for capacity {stock.Capacity}, count {product.Count?.ToString() ?? "default"}.");
        }
    }

    private bool ValidProduct(SpaceBlockProduct product, int capacity)
    {
        if (product.Cost <= 0 || product.Cost > capacity ||
            !ProtoMan.TryIndex(product.Item, out var item) || item.Abstract)
            return false;

        if (!item.TryComp<StackComponent>(out var stack, Factory))
            return product.Count == null;

        var count = product.Count ?? stack.Count;
        return (product.Count == null || !stack.Unlimited) && count > 0 && count <= _stacks.GetMaxCount(stack);
    }

    private void OnHubHit(Entity<SpaceBlockHubComponent> hub, ref BeforeDamageChangedEvent args)
    {
        if (TryComp<SpaceBlockPlayerComponent>(args.Origin, out var player) && player.Team == hub.Comp.Team &&
            hub.Comp.Rule.IsValid() && _ticker.IsGameRuleActive(hub.Comp.Rule))
            args.Cancelled = true;
    }

    private void OnIncomeInit(Entity<HubIncomeComponent> income, ref MapInitEvent args)
    {
        if (income.Comp.Interval <= TimeSpan.Zero)
            throw new InvalidOperationException("Hub income requires a positive interval.");

        if (!TryComp<SpaceBlockHubComponent>(income, out var hub))
            return;

        income.Comp.NextGrant = HubTime(income.Owner) + income.Comp.Interval / hub.Rate;
        RefreshStock((income.Owner, hub));
    }

    private void OnIncomeShutdown(Entity<HubIncomeComponent> income, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(income) && TryComp<SpaceBlockHubComponent>(income, out var hub))
            RefreshStock((income.Owner, hub));
    }

    // Map initialization and roster changes can run mid-pause. AutoPausedField will add the full pause on resume.
    private TimeSpan HubTime(EntityUid hub) => _timing.CurTime - _metadata.GetPauseTime(hub);

    public void SetPoints(Entity<SpaceBlockHubComponent> hub, int points)
    {
        if (points < 0 || points > hub.Comp.Capacity)
            throw new ArgumentOutOfRangeException(nameof(points));

        hub.Comp.Points = points;
        RefreshStock(hub);
    }

    public void SetRate(Entity<SpaceBlockHubComponent> hub, double rate)
    {
        if (!double.IsFinite(rate) || rate <= 0)
            throw new ArgumentOutOfRangeException(nameof(rate));

        if (TryComp<HubIncomeComponent>(hub, out var income))
        {
            var now = HubTime(hub.Owner);
            income.NextGrant = now + (income.NextGrant - now) * (hub.Comp.Rate / rate);
        }
        hub.Comp.Rate = rate;
        RefreshStock(hub);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return;

        var now = _timing.CurTime;
        var hubs = EntityQueryEnumerator<HubIncomeComponent, SpaceBlockHubComponent>();
        while (hubs.MoveNext(out var uid, out var income, out var hub))
        {
            if (now < income.NextGrant || !hub.Rule.IsValid() || !_ticker.IsGameRuleActive(hub.Rule))
                continue;

            income.NextGrant = now + income.Interval / hub.Rate;
            if (hub.Points >= hub.Capacity)
                continue;

            SetPoints((uid, hub), hub.Points + 1);
        }
    }

    private void RefreshStock(Entity<SpaceBlockHubComponent> hub)
    {
        if (_ui.IsUiOpen(hub.Owner, SpaceBlockHubUiKey.Key))
            SendStock(hub);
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
        double? interval = TryComp<HubIncomeComponent>(hub, out var income) && income.LifeStage < ComponentLifeStage.Stopping
            ? income.Interval.TotalSeconds / stock.Rate
            : null;
        int? exampleValue = null;
        if (stock.DepositExample is { } example && ProtoMan.Index(example).TryComp<HubPointValueComponent>(out var value, Factory))
            exampleValue = value.Points;
        _ui.SetUiState(hub.Owner, SpaceBlockHubUiKey.Key,
            new SpaceBlockStock(stock.Points, stock.Capacity, interval, stock.Products, stock.DepositExample?.Id, exampleValue));
    }

    private void OnDeposit(Entity<SpaceBlockHubComponent> hub, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<HubPointValueComponent>(args.Used, out var value) || value.Points <= 0 ||
            EntityManager.IsQueuedForDeletion(args.Used) || _hands.GetActiveItem(args.User) != args.Used ||
            !CanOrder(hub, args.User))
            return;

        if (TryComp<StackComponent>(args.Used, out var stack) && (stack.Unlimited || stack.Count <= 0))
            return;

        args.Handled = true;
        var stock = hub.Comp;
        // Never consume an item for partial credit. Leave excess units in the active hand.
        var count = Math.Min(stack?.Count ?? 1, (stock.Capacity - stock.Points) / value.Points);
        if (count <= 0)
        {
            _popup.PopupEntity(Loc.GetString("spaceblock-shop-no-room", ("points", value.Points)), hub, args.User);
            return;
        }

        var points = count * value.Points;
        if (stack == null)
            QueueDel(args.Used);
        else if (!_stacks.TryUse((args.Used, stack), count))
            return;

        SetPoints(hub, stock.Points + points);
        _popup.PopupEntity(Loc.GetString("spaceblock-shop-deposited", ("points", points),
            ("balance", stock.Points), ("capacity", stock.Capacity)), hub, args.User);
    }

    private void OnOrder(Entity<SpaceBlockHubComponent> hub, ref SpaceBlockOrder args)
    {
        var stock = hub.Comp;
        if ((uint) args.Index >= stock.Products.Length ||
            !_ui.IsUiOpen(hub.Owner, SpaceBlockHubUiKey.Key, args.Actor) || !CanOrder(hub, args.Actor))
            return;

        var product = stock.Products[args.Index];
        if (product.Cost > stock.Points || !ValidProduct(product, stock.Capacity))
            return;

        var item = SpawnAtPosition(product.Item, Transform(args.Actor).Coordinates);
        if (product.Count is { } count)
            _stacks.SetCount((item, null), count);
        SetPoints(hub, stock.Points - product.Cost);
        Deliver(args.Actor, item);
        _audio.PlayEntity(stock.BuySuccessSound, args.Actor, args.Actor);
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
