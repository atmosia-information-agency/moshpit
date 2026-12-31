using Content.Moshpit.Shared.LongMarch;
using Content.Server.Pinpointer;
using Content.Server.Popups;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Pinpointer;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

/// <summary>Track the explorer across bodies. Only the resulting bearing goes to clients.</summary>
[RegisterComponent, Access(typeof(LongMarchEquipmentSystem))]
public sealed partial class LongMarchPinpointerComponent : Component
{
    public EntityUid Beacon;
    public LongMarchMember? Selected;
}

public sealed partial class LongMarchEquipmentSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPinpointerSystem _pinpointers = default!;
    [Dependency] private LongMarchLoadoutSystem _loadouts = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private PopupSystem _popup = default!;

    public void Equip(EntityUid mob, HumanoidCharacterProfile profile, ICommonSession session, EntityUid beacon)
    {
        var outfit = _loadouts.GetOutfit(profile, session);
        _spawning.EquipRoleLoadout(mob, outfit, ProtoMan.Index(outfit.Role));
        // The uniform and bag must be equipped before filling pockets and storage.
        _spawning.EquipStartingGear(mob, _loadouts.Catalog.Gear);

        var pockets = _inventory.GetSlotEnumerator(mob, SlotFlags.POCKET);
        while (pockets.NextItem(out var item))
        {
            if (!TryComp<LongMarchPinpointerComponent>(item, out var tracker) ||
                !TryComp<PinpointerComponent>(item, out var pin))
                continue;

            tracker.Beacon = beacon;
            _pinpointers.SetTarget((item, pin), beacon);
            if (!pin.IsActive)
                _pinpointers.TogglePinpointer((item, pin));
        }
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<LongMarchPinpointerComponent> tracker, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(tracker) && tracker.Comp.Beacon != EntityUid.Invalid &&
            TryComp<PinpointerComponent>(tracker, out var pin))
            _pinpointers.SetTarget((tracker.Owner, pin), null);
    }

    [SubscribeLocalEvent(before: [typeof(PinpointerSystem)])]
    private void OnUse(Entity<LongMarchPinpointerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || _ticker.RunLevel != GameRunLevel.InRound ||
            !TryComp<ActorComponent>(args.User, out var actor) || !TryComp<PinpointerComponent>(ent, out var pin))
            return;

        foreach (var (_, match) in _ticker.GetActiveGameRules<LongMarchRuleComponent>())
        {
            if (match.Beacon != ent.Comp.Beacon ||
                !match.Members.TryGetValue(actor.PlayerSession.UserId, out var self) || self.Body != args.User)
                continue;

            args.Handled = true;
            var next = NextTarget(match, self, ent.Comp.Selected);
            ent.Comp.Selected = next;
            if (!pin.IsActive)
                _pinpointers.TogglePinpointer((ent.Owner, pin));
            _pinpointers.SetTarget((ent.Owner, pin), next?.Body ?? next?.Remains ?? match.Beacon);
            _popup.PopupEntity(TargetLabel(next), args.User, args.User);
            return;
        }
    }

    private LongMarchMember? NextTarget(LongMarchRuleComponent match, LongMarchMember self, LongMarchMember? current)
    {
        // Extraction separates the last and first members, even when playing alone.
        foreach (var member in match.Members.Values)
        {
            if (current != null)
            {
                if (current == member)
                    current = null;
                continue;
            }
            if (member != self && (member.Body ?? member.Remains) is { } body &&
                !TerminatingOrDeleted(body) && !EntityManager.IsQueuedForDeletion(body))
                return member;
        }
        return null;
    }

    // A replacement body can still have a placeholder identity on the dawn tick.
    private string TargetLabel(LongMarchMember? member) => member == null
        ? Loc.GetString("long-march-track-extraction")
        : Loc.GetString("long-march-track-explorer", ("name", member.Profile.Name));

    [SubscribeLocalEvent]
    private void OnExamine(Entity<LongMarchPinpointerComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && Exists(ent.Comp.Beacon))
            args.PushText(TargetLabel(ent.Comp.Selected));
    }

    [SubscribeLocalEvent]
    private void OnPowerVerb(Entity<LongMarchPinpointerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || !TryComp<PinpointerComponent>(ent, out var pin))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(pin.IsActive ? "item-toggle-deactivate" : "item-toggle-activate"),
            Act = () =>
            {
                if (TryComp<PinpointerComponent>(ent, out var current))
                    _pinpointers.TogglePinpointer((ent.Owner, current));
            },
        });
    }

    // Refresh all devices once per dawn or roster removal, including dropped ones.
    public void RefreshPointers(LongMarchRuleComponent match, LongMarchMember? removed = null, bool ending = false)
    {
        var pointers = AllEntityQuery<LongMarchPinpointerComponent, PinpointerComponent>();
        while (pointers.MoveNext(out var uid, out var tracker, out var pin))
        {
            if (tracker.Beacon != match.Beacon)
                continue;
            if (ending)
            {
                tracker.Beacon = EntityUid.Invalid;
                tracker.Selected = null;
                _pinpointers.SetTarget((uid, pin), null);
                continue;
            }
            if (tracker.Selected is not { } member)
                continue;
            if (member == removed)
            {
                tracker.Selected = null;
                _pinpointers.SetTarget((uid, pin), match.Beacon);
            }
            else if (member.Body is { } body)
                _pinpointers.SetTarget((uid, pin), body);
        }
    }
}
