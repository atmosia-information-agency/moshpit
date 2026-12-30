using Robust.Shared.GameStates;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// Limits the radius at which radar on this map can detect other grids.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RadarRangeLimitComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public float Range;

    [DataField, AutoNetworkedField]
    public float? HandheldRange;

    [DataField, AutoNetworkedField]
    public bool UnlimitedPoweredConsoles;
}
