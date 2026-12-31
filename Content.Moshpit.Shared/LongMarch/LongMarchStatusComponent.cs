using System;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;

namespace Content.Moshpit.Shared.LongMarch;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class LongMarchStatusComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>Absolute match deadline, independent of the attached entity's pause state.</summary>
    [AutoNetworkedField] public TimeSpan NextDawn;

    [AutoNetworkedField] public bool Waiting;
}
