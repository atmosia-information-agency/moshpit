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
    // Exactly one jump model supplies its spatial scale.
    [DataField] public int ContourSpan;
    [DataField] public int DomainSize;
    [DataField] public int PatchSpan;
    [DataField] public int JumpChance;
    [DataField(required: true)] public int JumpSize;
    [DataField(required: true)] public int ThemeChance;
    [DataField(required: true)] public Dictionary<MarchParameter, MarchVariation> Fields = new();
    [DataField(required: true)] public MarchBiome[] Presets = [];
    // Omit for the original nine-channel diffusion model.
    [DataField] public MarchMix? Mix;
    [DataField] public MarchDistricts? Districts;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Coherence <= 0 || RoomSpread < 0 || MinHall is <= 0 or > MaxSpan || RegionSize <= 0 || Blend < 0 ||
            Blend > RegionSize || DriftSpan <= 0 || Drift < 0 || JumpSize < 0 ||
            ContourSpan < 0 || DomainSize < 0 || PatchSpan < 0 ||
            (ContourSpan > 0 ? 1 : 0) + (DomainSize > 0 ? 1 : 0) + (PatchSpan > 0 ? 1 : 0) != 1 ||
            ContourSpan > 0 && JumpChance != 0 || JumpChance is < 0 or > 100 ||
            ThemeChance is < 0 or > 100 || CrossingSpacing != 0 && CrossingSpacing is < 3 or > MaxSpan ||
            !double.IsFinite(CirculationBias) || !double.IsFinite(EndBias) || !double.IsFinite(FlankBias))
            throw new InvalidDataException("Invalid Long March architecture spans, strengths or chances.");

        if (Districts == null && Mix != null && (Mix.Style is MarchStyle.Walled or MarchStyle.Open ||
            Mix.Style == null && (Mix.StyleWeights.GetValueOrDefault(MarchStyle.Walled) > 0 ||
                                  Mix.StyleWeights.GetValueOrDefault(MarchStyle.Open) > 0)))
            throw new InvalidDataException("Long March street and walled styles require district settings.");

        var parameters = Enum.GetValues<MarchParameter>();
        foreach (var key in parameters)
        {
            if (Mix == null && key >= MarchParameter.Reach)
                break;
            if (!Fields.TryGetValue(key, out var field) || !double.IsFinite(field.Min) || !double.IsFinite(field.Max) ||
                field.Min > field.Max || !double.IsFinite(field.Unit) || field.Unit < 0)
                throw new InvalidDataException($"Missing or invalid Long March variation for {key}.");
            var valid = key switch
            {
                MarchParameter.HallLength => field.Min >= MinHall,
                MarchParameter.HallWidth => field.Min >= 1 && field.Max <= MaxSpan,
                MarchParameter.RoomScale => field.Min >= 0,
                MarchParameter.Bias => field.Min >= -100 && field.Max <= 100,
                MarchParameter.Reach or MarchParameter.Density => field.Min > 0 && field.Max <= MaxSpan,
                MarchParameter.MinRoom => field.Min >= 1 && field.Max <= MaxSpan,
                MarchParameter.CrossingSpacing => field.Min == 0 && field.Max is >= 3 and <= MaxSpan,
                _ when key >= MarchParameter.ContinueHall => field.Min >= -1 && field.Max <= 1,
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
                if (key >= MarchParameter.Reach)
                    break;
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
    Reach,
    Density,
    MinRoom,
    ContinueHall,
    BranchHall,
    HallAfterRoom,
    RoomAfterHall,
    Alignment,
    OpenHalls,
    CrossingSpacing,
    Doors,
}

public enum MarchStyle : byte
{
    Continuous,
    Clusters,
    Wings,
    Courts,
    Walled,
    Open,
}

[DataDefinition]
public sealed partial class MarchMix : ISerializationHooks
{
    // Omit Style to roll against continuous growth, weighted by the local preset's hall chance.
    [DataField] public MarchStyle? Style;
    [DataField] public Dictionary<MarchStyle, int> StyleWeights = new();
    [DataField] public bool Extrapolate;
    [DataField] public bool GeneralDrift;
    [DataField(required: true)] public int Threshold;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Threshold is < 0 or > 100)
            throw new InvalidDataException("Invalid Long March preference threshold.");
        foreach (var (style, weight) in StyleWeights)
        {
            if (style == MarchStyle.Continuous || weight < 0)
                throw new InvalidDataException($"Invalid Long March style weight for {style}.");
        }
    }
}

[DataDefinition]
public sealed partial class MarchVariation
{
    [DataField(required: true)] public double Min;
    [DataField(required: true)] public double Max;
    [DataField(required: true)] public double Unit;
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
