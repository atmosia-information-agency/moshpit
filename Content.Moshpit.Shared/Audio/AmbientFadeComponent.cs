using System;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Audio;

/// <summary>Reduce a continuous ambient loop as the local listener gets used to it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AmbientFadeComponent : Component
{
    [DataField(required: true)] public float Reduction;
    [DataField(required: true)] public float FadeSeconds;
    [DataField(required: true)] public float RecoverySeconds;

    // Local to the listener. Only the prototype settings are shared.
    public TimeSpan? LastSample;
    public float Exposure;
}
