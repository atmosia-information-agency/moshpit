using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Inventory;
using Content.Shared.Pinpointer;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchEquipmentSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPinpointerSystem _pinpointers = default!;
    [Dependency] private LongMarchLoadoutSystem _loadouts = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;

    public void Equip(EntityUid mob, HumanoidCharacterProfile profile, ICommonSession session, EntityUid beacon)
    {
        var outfit = _loadouts.GetOutfit(profile, session);
        _spawning.EquipRoleLoadout(mob, outfit, ProtoMan.Index(outfit.Role));
        // The uniform and bag must be equipped before filling pockets and storage.
        _spawning.EquipStartingGear(mob, _loadouts.Catalog.Gear);

        var pockets = _inventory.GetSlotEnumerator(mob, SlotFlags.POCKET);
        while (pockets.NextItem(out var item))
        {
            if (!TryComp<PinpointerComponent>(item, out var pin))
                continue;

            _pinpointers.SetTarget((item, pin), beacon);
            if (!pin.IsActive)
                _pinpointers.TogglePinpointer((item, pin));
        }
    }
}
