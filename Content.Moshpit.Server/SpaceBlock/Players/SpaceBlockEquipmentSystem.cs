using Content.Moshpit.Shared.Movement;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Implants;
using Content.Shared.Inventory;
using Content.Shared.Pinpointer;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>Raised on each new playable body after team assignment and before mind transfer.</summary>
[ByRefEvent]
public readonly record struct SpaceBlockSpawnEvent(
    SpaceBlockMember Member, SpaceBlockBase Home, ICommonSession? Session, EntityUid? EnemyHub);

[RegisterComponent]
public sealed partial class HubPinpointerComponent : Component
{
    [DataField] public bool TargetHome;
    [DataField] public bool Activate;
}

public sealed partial class SpaceBlockEquipmentSystem : EntitySystem
{
    [Dependency] private EdgeGuardSystem _edgeGuard = default!;
    [Dependency] private SpaceBlockLoadoutSystem _loadouts = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private SubdermalImplantSystem _implants = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPinpointerSystem _pinpointers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, SpaceBlockSpawnEvent>(Equip);
        SubscribeLocalEvent<EdgeGuardComponent, SpaceBlockSpawnEvent>(RestoreEdgeGuard);
    }

    private void RestoreEdgeGuard(Entity<EdgeGuardComponent> body, ref SpaceBlockSpawnEvent args)
    {
        if (args.Member.EdgeGuard is { } enabled)
            _edgeGuard.SetEnabled(body, enabled);
    }

    private void Equip(Entity<SpaceBlockPlayerComponent> body, ref SpaceBlockSpawnEvent args)
    {
        var member = args.Member;
        _loadouts.Equip(body, _loadouts.GetOutfit(member.Profile, args.Session, member.Team), member.Team);
        _spawning.EquipStartingGear(body, args.Home.Gear);
        if (args.Home.RadioImplant is { } implant)
            _implants.AddImplant(body, implant);

        var pockets = _inventory.GetSlotEnumerator(body.Owner, SlotFlags.POCKET);
        while (pockets.NextItem(out var item))
        {
            if (!TryComp<HubPinpointerComponent>(item, out var tracking) || !TryComp<PinpointerComponent>(item, out var pin))
                continue;

            var target = tracking.TargetHome ? args.Home.Hub : args.EnemyHub;
            if (target is { } hub)
                _pinpointers.SetTarget((item, pin), hub);
            if (tracking.Activate && !pin.IsActive)
                _pinpointers.TogglePinpointer((item, pin));
        }
    }
}
