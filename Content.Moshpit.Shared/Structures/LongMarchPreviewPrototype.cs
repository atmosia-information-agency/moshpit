using System;
using System.Collections.Generic;
using System.IO;
using Content.Shared.Doors.Components;
using Content.Shared.Storage.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

/// <summary>Server planning inputs shared by Long March matches and paused previews.</summary>
[Prototype]
public sealed partial class LongMarchPreviewPrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ProtoId<StructurePrototype> Layout;
    [DataField(required: true)] public MarchArchitecture Architecture = default!;
    [DataField(required: true)] public MarchFurnishing Furnishing = default!;
    [DataField(required: true)] public MarchLighting Lighting = default!;
    [DataField] public MarchMaps? Maps;
    [DataField] public MarchHallwayClosets? HallwayClosets;
    [DataField] public MarchDetourLoot? Detours;
    [DataField] public MarchFinds? Finds;
    [DataField] public ProtoId<MarchStockPrototype>? Stock;
    [DataField] public ProtoId<MarchPowerPrototype>? Power;
    [DataField] public MarchDoors? Doors;
    [DataField] public bool CorridorWindows;
    [DataField(required: true)] public double LootChance;
    [DataField(required: true)] public Dictionary<RoomTheme, MarchDrop[]> Loot = new();

    void ISerializationHooks.AfterDeserialization()
    {
        if (LootChance is not (>= 0 and <= 1))
            throw new InvalidDataException($"Invalid loot probability on {ID}.");
        Validate(Loot);
        if (Finds is { } finds)
        {
            if (finds.AlternativeChance is not (>= 0 and <= 1) || finds.JackpotChance is not (>= 0 and <= 1))
                throw new InvalidDataException($"Invalid alternative or jackpot probability on {ID}.");
            foreach (var theme in finds.Alternatives.Keys)
            {
                if (!Loot.ContainsKey(theme))
                    throw new InvalidDataException($"Alternative finds require a base pool for {theme} on {ID}.");
            }
            Validate(finds.Alternatives);
            Validate("jackpot", finds.Jackpots);
        }
        if (Detours != null)
        {
            if (Detours.Radius is < 1 or > 64 || Detours.Chance is not (>= 0 and <= 1))
                throw new InvalidDataException($"Invalid detour search distance or reward probability on {ID}.");
            Validate(Detours.Loot);
        }
    }

    private void Validate(Dictionary<RoomTheme, MarchDrop[]> loot)
    {
        foreach (var (theme, drops) in loot)
            Validate(theme.ToString(), drops);
    }

    private void Validate(string pool, MarchDrop[] drops)
    {
        var total = 0;
        foreach (var drop in drops)
        {
            if (drop.Weight <= 0 || drop.Items.Length == 0)
                throw new InvalidDataException($"Invalid {pool} drop on {ID}.");
            total = checked(total + drop.Weight);
        }
        if (total == 0)
            throw new InvalidDataException($"Empty {pool} loot pool on {ID}.");
    }
}

/// <summary>Two independent rolls after a worktop wins its bay's ordinary supply check.</summary>
[DataDefinition]
public sealed partial class MarchFinds
{
    [DataField(required: true)] public double AlternativeChance;
    [DataField(required: true)] public Dictionary<RoomTheme, MarchDrop[]> Alternatives = new();
    [DataField(required: true)] public double JackpotChance;
    [DataField(required: true)] public MarchDrop[] Jackpots = [];
}

[DataDefinition]
public sealed partial class MarchDoors : ISerializationHooks
{
    [DataField] public double JunctionChance;
    [DataField(required: true)] public double OpenChance;
    [DataField(required: true)] public double UtilityChance;
    [DataField(required: true)] public EntProtoId<DoorComponent>[] Utility = [];
    [DataField(required: true)] public Dictionary<RoomTheme, EntProtoId<DoorComponent>[]> Department = new();

    void ISerializationHooks.AfterDeserialization()
    {
        if (JunctionChance is not (>= 0 and <= 1) || OpenChance is not (>= 0 and <= 1) ||
            UtilityChance is not (>= 0 and <= 1) || Utility.Length == 0)
            throw new InvalidDataException("Invalid Long March door chance or empty utility door pool.");
        foreach (var (theme, doors) in Department)
        {
            if (doors.Length == 0)
                throw new InvalidDataException($"Empty Long March door pool for {theme}.");
        }
    }
}

[DataDefinition]
public sealed partial class MarchDetourLoot
{
    [DataField(required: true)] public int Radius;
    [DataField(required: true)] public double Chance;
    [DataField(required: true)] public Dictionary<RoomTheme, MarchDrop[]> Loot = new();
}

[DataDefinition]
public sealed partial class MarchHallwayClosets : ISerializationHooks
{
    [DataField(required: true)] public Dictionary<EntProtoId<EntityStorageComponent>, int> Fixtures = new();
    [DataField(required: true)] public double Chance;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Chance is not (>= 0 and <= 1) || Fixtures.Count == 0)
            throw new InvalidDataException("Invalid Long March hallway closet chance or empty pool.");
        foreach (var weight in Fixtures.Values)
        {
            if (weight <= 0)
                throw new InvalidDataException("Invalid Long March hallway closet weight.");
        }
    }
}

[DataDefinition]
public sealed partial class MarchMaps : ISerializationHooks
{
    [DataField(required: true)] public EntProtoId<MarchMapComponent> Wall;
    [DataField(required: true)] public EntProtoId<MarchMapComponent> Handheld;
    /// <summary>Maximum walking distance to a map in the starting room, including the wall tile.</summary>
    [DataField(required: true)] public int SpawnRange;
    [DataField(required: true)] public double Chance;
    [DataField] public int Separation;
    [DataField(required: true)] public int Radius;
    /// <summary>Choose a survey center uniformly from tiles this far or closer to the map's spawn tile.</summary>
    [DataField(required: true)] public int MaxOffset;

    void ISerializationHooks.AfterDeserialization()
    {
        // Bound the chart message to 255 x 255 bytes and keep squared offsets in range.
        if (SpawnRange < 1 || SpawnRange > Radius ||
            Chance is not (>= 0 and <= 1) || Separation < 0 || Separation > Radius ||
            Radius is < 1 or > 127 || MaxOffset is < 0 or > 32767)
            throw new InvalidDataException("Invalid Long March station map chance or radii.");
    }
}

[DataDefinition]
public sealed partial class MarchDrop
{
    // Optional label used in the offline loot survey. The game spawns the actual items.
    [DataField] public string? Name;
    [DataField(required: true)] public int Weight;
    [DataField(required: true)] public EntProtoId[] Items = [];
}

[DataDefinition]
public sealed partial class MarchLighting : ISerializationHooks
{
    [DataField(required: true)] public EntProtoId Tube;
    [DataField(required: true)] public EntProtoId Post;
    [DataField(required: true)] public EntProtoId Burned;
    [DataField(required: true)] public Dictionary<RoomTheme, EntProtoId> Department = new();
    [DataField(required: true)] public int Spacing;
    [DataField(required: true)] public int Separation;
    [DataField(required: true)] public double OutageChance;
    [DataField(required: true)] public double BurnedChance;
    [DataField] public MarchBlackouts? Blackouts;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Spacing <= 0 || Separation <= 0 || Separation > Spacing ||
            OutageChance is not (>= 0 and <= 1) || BurnedChance is not (>= 0 and <= 1))
            throw new InvalidDataException("Invalid Long March light spacing or outage chance.");
    }
}

[DataDefinition]
public sealed partial class MarchBlackouts : ISerializationHooks
{
    // Spacing of the regional samples in tiles, and the chance each uses the blackout profile.
    [DataField(required: true)] public int Span;
    [DataField(required: true)] public double Chance;
    [DataField(required: true)] public double FixtureChance;
    [DataField(required: true)] public double OutageChance;
    [DataField(required: true)] public double BurnedChance;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Span <= 0 || Chance is not (>= 0 and <= 1) || FixtureChance is not (>= 0 and <= 1) ||
            OutageChance is not (>= 0 and <= 1) || BurnedChance is not (>= 0 and <= 1))
            throw new InvalidDataException("Invalid Long March blackout span or probability.");
    }
}
