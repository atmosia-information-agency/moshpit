using System;
using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.SpaceBlock;

[RegisterComponent, NetworkedComponent]
public sealed partial class SpaceBlockScannerComponent : Component
{
    [DataField] public SoundSpecifier? HitSound;
    [DataField] public SoundSpecifier? MissSound;
    [DataField] public float Range = 90;
    [DataField] public bool ShowArcs;
    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(0.6);
    public TimeSpan NextScan;
}

[Serializable, NetSerializable]
public sealed class SpaceBlockScanEvent(Vector2 aim) : EntityEventArgs
{
    public readonly Vector2 Aim = aim;
}

/// <summary>Counterclockwise span in world radians. Strength falls from 1 to 0 at maximum range.</summary>
[Serializable, NetSerializable]
public readonly record struct SpaceBlockScanArc(float Start, float Sweep, float Strength);

[Serializable, NetSerializable]
public sealed class SpaceBlockScanResult(NetEntity user, NetEntity scanner, SpaceBlockScanArc[] arcs) : EntityEventArgs
{
    public readonly NetEntity User = user;
    public readonly NetEntity Scanner = scanner;
    public readonly SpaceBlockScanArc[] Arcs = arcs;
}
