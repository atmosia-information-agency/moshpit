using System;
using System.Collections.Generic;
using System.IO;
using Content.Moshpit.Server.NPC.Hunting;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.LongMarch;

[DataDefinition]
public sealed partial class MarchWaves : ISerializationHooks
{
    [DataField(required: true)] public TimeSpan Day;
    [DataField(required: true)] public TimeSpan Night;
    [DataField(required: true)] public TimeSpan[] Warnings = [];
    [DataField(required: true)] public TimeSpan MainAt;
    [DataField(required: true)] public TimeSpan ClosingAt;
    [DataField(required: true)] public TimeSpan GroupSpacing;
    [DataField(required: true)] public int LightDivisor;
    [DataField(required: true)] public MarchWave[] Nights = [];
    [DataField(required: true)] public TimeSpan ChargeTime;
    [DataField(required: true)] public int ChargeRange;
    [DataField] public TimeSpan SurveyInterval = TimeSpan.FromMilliseconds(250);
    [DataField(required: true)] public MarchWave[] Extraction = [];
    [DataField(required: true)] public float GroupRadius;
    [DataField(required: true)] public int MinRange;
    [DataField(required: true)] public int MaxRange;
    [DataField(required: true)] public int Clearance;
    [DataField(required: true)] public TimeSpan RetryWindow;
    [DataField(required: true)] public TimeSpan RetryInterval;
    [DataField(required: true)] public EntProtoId<MarchHunterComponent> Drone;
    [DataField(required: true)] public EntProtoId<MarchHunterComponent> Runner;
    [DataField(required: true)] public SoundSpecifier WarningSound = default!;
    [DataField(required: true)] public SoundSpecifier NightSound = default!;
    [DataField(required: true)] public SoundSpecifier DawnSound = default!;
    [DataField(required: true)] public SoundSpecifier ApproachSound = default!;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Day <= TimeSpan.Zero || MainAt <= TimeSpan.Zero || ClosingAt <= MainAt || Night <= ClosingAt ||
            ChargeTime <= TimeSpan.Zero || ChargeRange < 1 || SurveyInterval <= TimeSpan.Zero ||
            !float.IsFinite(GroupRadius) || GroupRadius <= 0 || Clearance < 1 ||
            MinRange < Clearance || MaxRange < MinRange || MaxRange > MarchHunterSystem.MaxWaveRange ||
            RetryInterval <= TimeSpan.Zero || RetryWindow < RetryInterval || GroupSpacing <= RetryWindow ||
            LightDivisor < 3 || Nights.Length == 0 || Extraction.Length == 0)
            throw new InvalidDataException("Invalid Long March wave timing, scaling or range.");

        var last = Day;
        foreach (var warning in Warnings)
        {
            if (warning <= TimeSpan.Zero || warning >= last)
                throw new InvalidDataException("Long March warnings must count down during the day.");
            last = warning;
        }
        foreach (var wave in Nights)
        {
            if (wave.At != TimeSpan.Zero || MainAt + (wave.Groups - 1) * GroupSpacing >= ClosingAt)
                throw new InvalidDataException("Long March night groups must fit between the opening and closing attacks.");
        }
        last = TimeSpan.MinValue;
        foreach (var wave in Extraction)
        {
            if (wave.At < TimeSpan.Zero || wave.At >= ChargeTime || wave.At <= last)
                throw new InvalidDataException("Long March extraction attacks must be in charge order.");
            last = wave.At;
        }
    }
}

[DataDefinition]
public sealed partial class MarchWave : ISerializationHooks
{
    [DataField] public TimeSpan At;
    [DataField(required: true)] public float PerExplorer;
    [DataField] public int Groups = 1;
    [DataField] public int Runners;

    void ISerializationHooks.AfterDeserialization()
    {
        if (!(PerExplorer > 0 && float.IsFinite(PerExplorer)) || Groups < 1 || Runners < 0)
            throw new InvalidDataException("Invalid Long March pack size or composition.");
    }
}

/// <summary>One clock per assault. Night uses elapsed night time, extraction uses defended time.</summary>
public sealed class MarchAssault
{
    // Keep the preset's offsets intact. Night and extraction run on independent clocks.
    public double TimeScale = 1;
    public readonly Queue<MarchPack> Pending = new();
    public readonly List<EntityUid> Hunters = new();
    public int Limit;
    public Vector2i? Entry;
    public TimeSpan RetryAt;

    public void Schedule(TimeSpan at, int size, int runners = 0, bool reuse = false)
    {
        Pending.Enqueue(new MarchPack(at * TimeScale, size, runners, reuse));
    }
}

public readonly record struct MarchPack(TimeSpan At, int Size, int Runners = 0, bool Reuse = false);
