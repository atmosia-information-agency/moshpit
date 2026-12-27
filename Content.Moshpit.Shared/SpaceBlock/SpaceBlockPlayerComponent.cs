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

/// <summary>Personal HUD state. No enemy positions or out-of-view entity references.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SpaceBlockPlayerComponent : Component
{
    [AutoNetworkedField] public SpaceBlockTeam? Team;
    [AutoNetworkedField] public int HomeIntegrity = 100;
    [AutoNetworkedField] public bool RedLost;
    [AutoNetworkedField] public bool BlueLost;
    [AutoNetworkedField] public TimeSpan? Deadline;
    [AutoNetworkedField] public SpaceBlockMusic Music;
    [AutoNetworkedField] public TimeSpan? RespawnAt;
    [AutoNetworkedField] public TimeSpan ProtectionUntil;
    [AutoNetworkedField] public bool Watching;
    [AutoNetworkedField] public bool EdgeGuard;
    [AutoNetworkedField] public int OpenMeters;

    // Per life, server only. Replicate the distance in whole metres for the HUD.
    public Vector2? OpenOrigin;
    public float FurthestDisplacement;
}
