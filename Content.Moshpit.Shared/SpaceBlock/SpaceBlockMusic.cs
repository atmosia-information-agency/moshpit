using System;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Utility;

namespace Content.Moshpit.Shared.SpaceBlock;

[Prototype]
public sealed partial class SpaceBlockSongPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ResPath Path;
    [DataField(required: true)] public float Decibels;
    [DataField(required: true)] public TimeSpan FadeIn;

    // Robust uses 10 * log10(gain), while OpenAL applies gain to sample amplitudes (20 * log10).
    public float Volume => Decibels / 2f;
}

/// <summary>Everyone receives the same song and clock, including new bodies and spectators.</summary>
[Serializable, NetSerializable]
public readonly record struct SpaceBlockMusic(ProtoId<SpaceBlockSongPrototype> Song, TimeSpan Start);
