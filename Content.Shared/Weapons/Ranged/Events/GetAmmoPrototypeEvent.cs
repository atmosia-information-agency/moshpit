using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Raised on a gun to query its current ammo prototype without taking a shot.
/// Providers that cannot determine the prototype leave it null.
/// </summary>
[ByRefEvent]
public struct GetAmmoPrototypeEvent
{
    public EntProtoId? Prototype;
}
