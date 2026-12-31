using System;
using System.Collections.Generic;
using System.IO;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

/// <summary>Continuous diffusion with half-Cauchy spans and biome jumps. Chances are percentages.</summary>
[DataDefinition]
public sealed partial class MarchArchitecture : ISerializationHooks
{
    // A numerical guard for integer geometry, not a preferred room or corridor length.
    public const int MaxSpan = 1_000_000;

    [DataField(required: true)] public int Coherence;
    [DataField(required: true)] public int RoomSpread;
    [DataField(required: true)] public int MinHall;
    [DataField(required: true)] public double CirculationBias;
    [DataField(required: true)] public double EndBias;
    [DataField(required: true)] public double FlankBias;
    // Zero disables cross-passages. Otherwise reserve space for a wall on each side.
    [DataField] public int CrossingSpacing;
    [DataField(required: true)] public int RegionSize;
    [DataField(required: true)] public int Blend;
    [DataField(required: true)] public int Drift;
    [DataField(required: true)] public int DriftSpan;
    // Use either continuous contour lines or isolated, closed domains.
    [DataField] public int ContourSpan;
    [DataField] public int DomainSize;
    [DataField] public int JumpChance;
    [DataField(required: true)] public int JumpSize;
    [DataField(required: true)] public int ThemeChance;
    [DataField(required: true)] public Dictionary<MarchParameter, MarchVariation> Fields = new();
    [DataField(required: true)] public MarchBiome[] Presets = [];

    void ISerializationHooks.AfterDeserialization()
    {
        if (Coherence <= 0 || RoomSpread < 0 || MinHall is <= 0 or > MaxSpan || RegionSize <= 0 || Blend < 0 ||
            Blend > RegionSize || DriftSpan <= 0 || Drift < 0 || JumpSize < 0 ||
            ContourSpan < 0 || DomainSize < 0 || (ContourSpan > 0) == (DomainSize > 0) ||
            ContourSpan > 0 && JumpChance != 0 || JumpChance is < 0 or > 100 ||
            ThemeChance is < 0 or > 100 || CrossingSpacing != 0 && CrossingSpacing is < 3 or > MaxSpan ||
            !double.IsFinite(CirculationBias) || !double.IsFinite(EndBias) || !double.IsFinite(FlankBias))
            throw new InvalidDataException("Invalid Long March architecture spans, strengths or chances.");

        var parameters = Enum.GetValues<MarchParameter>();
        foreach (var key in parameters)
        {
            if (!Fields.TryGetValue(key, out var field) || field.Min > field.Max || field.Unit < 0)
                throw new InvalidDataException($"Missing or invalid Long March variation for {key}.");
            var valid = key switch
            {
                MarchParameter.HallLength => field.Min >= MinHall,
                MarchParameter.HallWidth => field.Min >= 1 && field.Max <= MaxSpan,
                MarchParameter.RoomScale => field.Min >= 0,
                MarchParameter.Bias => field.Min >= -100 && field.Max <= 100,
                _ => field.Min >= 0 && field.Max <= 100,
            };
            if (!valid)
                throw new InvalidDataException($"Invalid Long March bounds for {key}.");
        }

        var enabled = false;
        for (var i = 0; i < Presets.Length; i++)
        {
            var preset = Presets[i];
            if (preset.Weight < 0 || preset.ThemeIndex < 0)
                throw new InvalidDataException($"Invalid weight or theme index for Long March biome {i}.");
            enabled |= preset.Weight > 0;
            foreach (var key in parameters)
            {
                var field = Fields[key];
                if (!preset.Values.TryGetValue(key, out var value) || value < field.Min || value > field.Max)
                    throw new InvalidDataException($"Missing or out-of-range {key} for Long March biome {i}.");
            }
        }
        if (!enabled)
            throw new InvalidDataException("Long March needs a biome with positive weight.");
    }
}

// Channel order determines the independent drift and jump seeds in Room Lab.
public enum MarchParameter : byte
{
    HallChance,
    HallLength,
    HallWidth,
    Bias,
    RoomScale,
    MergeChance,
    LoopChance,
    WideChance,
    WindowChance,
}

[DataDefinition]
public sealed partial class MarchVariation
{
    [DataField(required: true)] public int Min;
    [DataField(required: true)] public int Max;
    [DataField(required: true)] public int Unit;
    [DataField] public bool Jumps = true;
}

[DataDefinition]
public sealed partial class MarchBiome
{
    [DataField(required: true)] public int Weight;
    // Omit to roll a fresh preferred card for every region of this biome.
    [DataField] public int? ThemeIndex;
    [DataField(required: true)] public Dictionary<MarchParameter, int> Values = new();
}
