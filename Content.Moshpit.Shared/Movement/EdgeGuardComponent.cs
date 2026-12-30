using System;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Shared.Movement;

/// <summary>Limit manual movement over unsupported edges. Zero range requires continuous support.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(EdgeGuardSystem))]
public sealed partial class EdgeGuardComponent : Component
{
    [DataField, AutoNetworkedField, ViewVariables(VVAccess.ReadOnly)] public bool Enabled = true;
    [DataField, AutoNetworkedField] public float SafeDistance;

    [DataField] public EntProtoId<InstantActionComponent>? ToggleAction;
    public EntityUid? Action;
    [AutoPausedField] public TimeSpan NextPopup;
}

[ByRefEvent]
public sealed partial class ToggleEdgeGuardEvent : InstantActionEvent;

[ByRefEvent]
public readonly record struct EdgeGuardToggledEvent(bool Enabled);
