using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Maps;
using Content.Shared.Preferences;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockHubComponent : Component
{
    [DataField(required: true)] public SpaceBlockTeam Team;
    [DataField(required: true)] public SpaceBlockProduct[] Products = [];
    [DataField] public SoundSpecifier? BuySuccessSound;
    [DataField] public int Steel = 60;
    [DataField] public int Capacity = 120;
    [DataField] public int SecondsPerSheet = 3;
    public double Rate = 1;
    public double SheetInterval => SecondsPerSheet / Rate;
    public TimeSpan NextSheet;
}

[RegisterComponent]
public sealed partial class SpaceBlockRuleComponent : Component
{
    [DataField(required: true)] public ProtoId<GameMapPrototype> Arena;
    [DataField(required: true)] public SpaceBlockLayout Duel = default!;
    [DataField(required: true)] public SpaceBlockLayout Small = default!;
    [DataField(required: true)] public SpaceBlockLayout Standard = default!;
    [DataField] public TimeSpan RespawnDelay = TimeSpan.FromSeconds(12);
    [DataField] public TimeSpan SpawnProtection = TimeSpan.FromSeconds(3);
    [DataField] public TimeSpan ReconnectGrace = TimeSpan.FromSeconds(30);
    [DataField] public TimeSpan LastStand = TimeSpan.FromMinutes(2);
    [DataField] public TimeSpan SuddenDeath = TimeSpan.FromMinutes(5);

    [DataField(required: true)] public Dictionary<WreckKind, WreckProfile> Wrecks = new();
    [DataField(required: true)] public WreckLoot Loot = default!;
    public readonly SpaceBlockWreckField Field = new();
    public readonly SpaceBlockBase Red = new();
    public readonly SpaceBlockBase Blue = new();
    public readonly Dictionary<NetUserId, SpaceBlockMember> Members = new();
    public readonly Dictionary<NetUserId, EntityUid> Cameras = new();
    public TimeSpan? Deadline;
    public SpaceBlockMusic Music;
    public TimeSpan NextSong;
    public SpaceBlockMusic? Finale;
    public SpaceBlockResult? Result;
    public string? TimeoutSummary;

    public SpaceBlockBase Base(SpaceBlockTeam team) => team == SpaceBlockTeam.Red ? Red : Blue;
    public bool JoiningClosed => Red.Lost || Blue.Lost;
}

[DataDefinition]
public sealed partial class SpaceBlockLayout
{
    [DataField(required: true)] public float MinSeparation;
    [DataField(required: true)] public float MaxSeparation;
    [DataField(required: true)] public float WreckDistance;
    [DataField(required: true)] public int HubHealth;
    [DataField(required: true)] public int Sledgehammers;
    [DataField(required: true)] public int Pistols;
}

public sealed class SpaceBlockBase
{
    public EntityUid Grid;
    public EntityUid Hub;
    public EntityUid Sentry;
    public TimeSpan NextScan;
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
    public bool EdgeGuard = true;
    public TimeSpan? RespawnAt;
    public TimeSpan? ReconnectUntil;
}

public enum SpaceBlockResult : byte
{
    Red,
    Blue,
    Draw,
}
