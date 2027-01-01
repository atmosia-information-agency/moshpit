using Content.Moshpit.Shared.LongMarch;
using Content.Server.Implants;
using Content.Shared.Inventory;
using Content.Shared.Pinpointer;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

[RegisterComponent]
public sealed partial class LongMarchPinpointerComponent : Component;

public sealed partial class LongMarchEquipmentSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPinpointerSystem _pinpointers = default!;
    [Dependency] private LongMarchLoadoutSystem _loadouts = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private SubdermalImplantSystem _implants = default!;

    public void Equip(EntityUid mob, HumanoidCharacterProfile profile, ICommonSession session, EntityUid beacon)
    {
        var outfit = _loadouts.GetOutfit(profile, session);
        _spawning.EquipRoleLoadout(mob, outfit, ProtoMan.Index(outfit.Role));
        // The uniform and bag must be equipped before filling pockets and storage.
        var catalog = _loadouts.Catalog;
        _spawning.EquipStartingGear(mob, catalog.Gear);
        _implants.AddImplant(mob, catalog.RadioImplant);

        var pockets = _inventory.GetSlotEnumerator(mob, SlotFlags.POCKET);
        while (pockets.NextItem(out var item))
        {
            if (!HasComp<LongMarchPinpointerComponent>(item) || !TryComp<PinpointerComponent>(item, out var pin))
                continue;
            _pinpointers.SetTarget((item, pin), beacon);
            if (!pin.IsActive)
                _pinpointers.TogglePinpointer((item, pin));
        }
    }

    public void ClearPointers(EntityUid beacon)
    {
        var query = AllEntityQuery<LongMarchPinpointerComponent, PinpointerComponent>();
        while (query.MoveNext(out var uid, out _, out var pin))
        {
            if (pin.Target == beacon)
                _pinpointers.SetTarget((uid, pin), null);
        }
    }
}
