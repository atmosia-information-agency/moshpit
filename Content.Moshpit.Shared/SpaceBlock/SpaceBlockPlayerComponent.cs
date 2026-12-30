using System;
using Content.Shared.Access;
using Content.Shared.Guidebook;
using Robust.Shared.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.SpaceBlock;

[Serializable, NetSerializable]
public enum SpaceBlockTeam : byte
{
    Red,
    Blue,
}

/// <summary>Team access applies to bodies in view.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpaceBlockPlayerComponent : Component
{
    [AutoNetworkedField] public SpaceBlockTeam? Team;
    [AutoNetworkedField] public ProtoId<AccessLevelPrototype>? Access;
    [AutoNetworkedField] public bool Watching;
}

/// <summary>Only the attached player should receive remote hub health and respawn information.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpaceBlockStatusComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField] public ProtoId<GuideEntryPrototype>? Guide;
    [AutoNetworkedField] public NetEntity? ShopHub;
    [AutoNetworkedField] public TimeSpan ShopSignFadeAt;
    [AutoNetworkedField] public int HomeIntegrity = 100;
    [AutoNetworkedField] public bool NearBoundary;
    [AutoNetworkedField] public bool RedLost;
    [AutoNetworkedField] public bool BlueLost;
    [AutoNetworkedField] public TimeSpan? Deadline;
    [AutoNetworkedField] public SpaceBlockMusic? Music;
    [AutoNetworkedField] public TimeSpan? RespawnAt;
}
