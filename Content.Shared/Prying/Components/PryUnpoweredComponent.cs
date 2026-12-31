using Robust.Shared.GameStates;

namespace Content.Shared.Prying.Components;

///<summary>
/// Applied to entities that can be pried open without tools while unpowered
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PryUnpoweredComponent : Component
{
    /// <summary>Hand-prying speed relative to the door's base pry time.</summary>
    [DataField]
    public float PryModifier = 1f;
}
