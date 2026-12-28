using System;
using System.Numerics;
using Robust.Shared.Analyzers;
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

/// <summary>Team access and movement prediction apply to bodies in view.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpaceBlockPlayerComponent : Component
{
    [AutoNetworkedField] public SpaceBlockTeam? Team;
    [AutoNetworkedField] public bool Watching;
    [AutoNetworkedField] public bool EdgeGuard;
}

/// <summary>Only the attached player should receive remote hub health and respawn information.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpaceBlockStatusComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField] public int HomeIntegrity = 100;
    [AutoNetworkedField] public bool RedLost;
    [AutoNetworkedField] public bool BlueLost;
    [AutoNetworkedField] public TimeSpan? Deadline;
    [AutoNetworkedField] public SpaceBlockMusic Music;
    [AutoNetworkedField] public TimeSpan? RespawnAt;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpaceBlockExposureComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField] public int OpenMeters;

    // Per life, server only. Replicate the distance in whole metres for the HUD.
    public Vector2? OpenOrigin;
    public float FurthestDisplacement;
}
