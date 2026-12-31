using System;
using System.Collections.Generic;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Moshpit.Shared.LongMarch;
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

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class LongMarchRuleComponent : Component
{
    [DataField(required: true)] public ProtoId<GameMapPrototype> Arena;
    [DataField(required: true)] public ProtoId<LongMarchPreviewPrototype> Building;
    [DataField(required: true)] public EntProtoId<MarchBeaconComponent> Extraction;
    [DataField(required: true)] public int Distance;
    [DataField(required: true)] public MarchWaves Waves = default!;
    [DataField(required: true)] public TimeSpan ReconnectGrace;
    [DataField(required: true)] public MarchEncounters Encounters = default!;

    public int Seed;
    public EntityUid Grid;
    public EntityUid Beacon;
    [AutoPausedField] public TimeSpan NextNight;
    [AutoPausedField] public TimeSpan NextDawn;
    public int Nights;
    public int NextWarning;
    public bool Night;
    public EntityUid? Focus;
    public int SpawnSequence;
    public readonly MarchAssault NightAttack = new();
    public readonly MarchAssault ExtractionAttack = new();
    public TimeSpan? Charged;
    public bool Charging;
    [AutoPausedField] public TimeSpan NextSurvey;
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
    // Session grace uses server time, not the pause state of the body or match.
    public TimeSpan? ReconnectUntil;
}
