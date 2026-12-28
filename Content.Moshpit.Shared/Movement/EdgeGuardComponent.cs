using System;
using Content.Shared.Actions;
using Robust.Shared.Analyzers;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Movement;

/// <summary>Limit manual movement over unsupported edges. Zero range requires continuous support.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class EdgeGuardComponent : Component
{
    [DataField, AutoNetworkedField] public bool Enabled = true;
    [DataField, AutoNetworkedField] public float SafeDistance;

    public EntityUid? Action;
    public TimeSpan NextPopup;
}

[ByRefEvent]
public sealed partial class ToggleEdgeGuardEvent : InstantActionEvent;

[ByRefEvent]
public readonly record struct EdgeGuardToggledEvent(bool Enabled);
