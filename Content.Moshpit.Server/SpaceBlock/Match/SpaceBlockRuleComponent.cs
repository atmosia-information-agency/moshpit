using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Access;
using Content.Shared.Guidebook;
using Content.Shared.Maps;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockRuleComponent : Component
{
    [DataField(required: true)] public ProtoId<GameMapPrototype> Arena;
    [DataField(required: true)] public SpaceBlockLayout[] Layouts = [];
    [DataField(required: true)] public SpaceBlockPlacement Placement = default!;
    [DataField] public double RosterGapCompensation;
    [DataField] public double MaxRosterBonus;
    [DataField] public ComponentRegistry PlayerComponents = new();
    [DataField(required: true)] public EntProtoId<SpectatorCameraComponent> SpectatorCamera;
    [DataField] public ProtoId<GuideEntryPrototype>? Guide;
    [DataField] public TimeSpan ShopSignDuration;
    [DataField(required: true)] public TimeSpan RespawnDelay;
    [DataField(required: true)] public TimeSpan ReconnectGrace;
    [DataField(required: true)] public TimeSpan LastStand;
    [DataField(required: true)] public TimeSpan SuddenDeath;

    [DataField(required: true)] public SpaceBlockBase Red = default!;
    [DataField(required: true)] public SpaceBlockBase Blue = default!;
    public readonly Dictionary<NetUserId, SpaceBlockMember> Members = new();
    public TimeSpan? Deadline;
    public SpaceBlockResult? Result;
    public string? TimeoutSummary;

    public SpaceBlockBase Base(SpaceBlockTeam team) => team == SpaceBlockTeam.Red ? Red : Blue;
    public bool JoiningClosed => Red.Lost || Blue.Lost;
}

[DataDefinition]
public sealed partial class SpaceBlockPlacement
{
    [DataField(required: true)] public float CenterSpread;
    [DataField(required: true)] public float AlignmentChance;
    [DataField] public int MaxLateralOffset;
}

[DataDefinition]
public sealed partial class SpaceBlockLayout
{
    [DataField] public int MaxPlayers = int.MaxValue;
    [DataField(required: true)] public float MinSeparation;
    [DataField(required: true)] public float MaxSeparation;
    [DataField(required: true)] public float WreckDistance;
    [DataField(required: true)] public int HubHealth;
    [DataField] public SpaceBlockSupply[] Supplies = [];
}

[DataDefinition]
public sealed partial class SpaceBlockSupply
{
    [DataField(required: true)] public EntProtoId Item;
    [DataField(required: true)] public Vector2i Offset;
}

[DataDefinition]
public sealed partial class SpaceBlockBase
{
    [DataField(required: true)] public ProtoId<NpcFactionPrototype> Faction;
    [DataField] public Dictionary<ProtoId<ContentTileDefinition>, ProtoId<ContentTileDefinition>> Tiles = new();
    [DataField] public Dictionary<EntProtoId<SpaceBlockTeamMarkerComponent>, EntProtoId> Markers = new();
    [DataField] public ProtoId<AccessLevelPrototype>? Access;
    [DataField(required: true)] public ProtoId<StartingGearPrototype> Gear;
    [DataField] public EntProtoId? RadioImplant;

    public EntityUid Grid;
    public EntityUid Hub;
    public readonly List<EntityUid> Sentries = new();
    public bool Lost;
    public int Integrity = 100;
    // Connected team members, including those waiting for a respawn.
    public int Members;
    public readonly List<Vector2> SpawnPoints = new();
    public Vector2 HubPosition;
    public int NextSpawn;
}

public sealed class SpaceBlockMember(SpaceBlockTeam team, HumanoidCharacterProfile profile)
{
    public readonly SpaceBlockTeam Team = team;
    public readonly HumanoidCharacterProfile Profile = profile;
    public EntityUid? Body;
    public required TimeSpan ShopSignFadeAt { get; init; }
    public bool? EdgeGuard;
    public TimeSpan? RespawnAt;
    public TimeSpan? ReconnectUntil;
}

public enum SpaceBlockResult : byte
{
    Red,
    Blue,
    Draw,
}
