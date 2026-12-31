using System;
using System.Collections.Generic;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Maps;
using Content.Shared.Preferences;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.LongMarch;

[CVarDefs]
public sealed class LongMarchCVars
{
    /// <summary>Set a nonzero seed to replay the same building and extraction direction.</summary>
    public static readonly CVarDef<int> Seed = CVarDef.Create("longmarch.seed", 0, CVar.SERVERONLY);
}

[RegisterComponent]
public sealed partial class LongMarchRuleComponent : Component
{
    [DataField(required: true)] public ProtoId<GameMapPrototype> Arena;
    [DataField(required: true)] public ProtoId<LongMarchPreviewPrototype> Building;
    [DataField(required: true)] public EntProtoId Extraction;
    [DataField(required: true)] public int Distance;
    [DataField(required: true)] public float Radius;
    [DataField(required: true)] public TimeSpan DawnInterval;
    [DataField(required: true)] public TimeSpan ReconnectGrace;

    [DataField] public MarchEncounters? Encounters;

    public int Seed;
    public EntityUid Grid;
    public EntityUid Beacon;
    public TimeSpan NextDawn;
    public readonly Dictionary<NetUserId, LongMarchMember> Members = new();
    public int Respawns;
    public string? ExtractedBy;
    public bool Wiped;
}

public sealed class LongMarchMember(HumanoidCharacterProfile profile)
{
    public readonly HumanoidCharacterProfile Profile = profile;
    public EntityUid? Body;
    public EntityUid? Remains;
    public TimeSpan? ReconnectUntil;
}
