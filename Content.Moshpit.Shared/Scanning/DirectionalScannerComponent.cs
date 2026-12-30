using System;
using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Scanning;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class DirectionalScannerComponent : Component
{
    [DataField] public SoundSpecifier? HitSound;
    [DataField] public SoundSpecifier? MissSound;
    [DataField(required: true)] public float Range;
    [DataField] public float NearPitchScale = 1;
    [DataField] public bool ShowArcs;
    [DataField(required: true)] public TimeSpan Cooldown;
    [DataField] public TimeSpan ArcPersistence;
    [AutoPausedField] public TimeSpan NextScan;
}

[Serializable, NetSerializable]
public sealed class DirectionalScanEvent(Vector2 aim) : EntityEventArgs
{
    public readonly Vector2 Aim = aim;
}

/// <summary>Counterclockwise span in world radians. Strength falls from 1 to 0 at maximum range.</summary>
[Serializable, NetSerializable]
public readonly record struct DirectionalScanArc(float Start, float Sweep, float Strength);

[Serializable, NetSerializable]
public sealed class DirectionalScanResult(NetEntity user, NetEntity scanner, DirectionalScanArc[] arcs) : EntityEventArgs
{
    public readonly NetEntity User = user;
    public readonly NetEntity Scanner = scanner;
    public readonly DirectionalScanArc[] Arcs = arcs;
}
