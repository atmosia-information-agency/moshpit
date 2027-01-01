using System;
using Content.Shared.Actions;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;

namespace Content.Moshpit.Shared.LongMarch;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class LongMarchStatusComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>Absolute match deadlines, independent of the attached entity's pause state.</summary>
    [AutoNetworkedField] public TimeSpan NextDawn;
    [AutoNetworkedField] public TimeSpan NextNight;
    [AutoNetworkedField] public int Nights;
    [AutoNetworkedField] public int? ChargeSecondsLeft;
    [AutoNetworkedField] public bool Charging;
    [AutoNetworkedField] public bool Waiting;
    public EntityUid? MapAction;
}

/// <summary>Reachable floor around the streamed beacon, only replicated in its PVS.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class MarchBeaconComponent : Component
{
    [AutoNetworkedField] public Vector2i[] Floor = [];
}

[ByRefEvent]
public sealed partial class OpenMentalMapEvent : InstantActionEvent;
