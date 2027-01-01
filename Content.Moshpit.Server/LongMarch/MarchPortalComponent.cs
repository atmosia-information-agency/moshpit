using System;
using System.Collections.Generic;
using System.IO;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.LongMarch;

[ByRefEvent]
public readonly record struct MarchPortalUseEvent(EntityUid User);

/// <summary>One machine, whether packed or anchored. Folding never resets damage, name or cooldown.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MarchPortalComponent : Component, ISerializationHooks
{
    [DataField(required: true)] public TimeSpan DeployTime;
    [DataField(required: true)] public TimeSpan FoldTime;
    [DataField(required: true)] public TimeSpan Duration;
    [DataField(required: true)] public TimeSpan Cooldown;
    [DataField(required: true)] public SoundSpecifier OpenSound = default!;
    [DataField(required: true)] public SoundSpecifier ReceiveSound = default!;
    [DataField(required: true)] public Color ReadyColor;
    [DataField(required: true)] public Color ActiveColor;
    [DataField(required: true)] public Color CoolingColor;

    [DataField, ViewVariables(VVAccess.ReadOnly)] public string Label = string.Empty;
    [DataField, ViewVariables(VVAccess.ReadOnly)] public EntityUid? Partner;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, ViewVariables(VVAccess.ReadOnly)]
    public TimeSpan ActiveUntil;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, ViewVariables(VVAccess.ReadOnly)]
    public TimeSpan ReadyAt;

    internal bool RefreshOnResume;

    /// <summary>Arrivals cannot return until they have left this tile.</summary>
    [DataField] public HashSet<EntityUid> Arrivals = new();

    void ISerializationHooks.AfterDeserialization()
    {
        if (DeployTime <= TimeSpan.Zero || FoldTime <= TimeSpan.Zero || Duration <= TimeSpan.Zero || Cooldown <= TimeSpan.Zero)
            throw new InvalidDataException("March portal action times, duration and cooldown must be positive.");
    }
}
