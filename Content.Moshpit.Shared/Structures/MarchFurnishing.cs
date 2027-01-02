using System.Collections.Generic;
using System.IO;
using Content.Shared.Lathe;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

[DataDefinition]
public sealed partial class MarchFurnishing : ISerializationHooks
{
    // Nominal side length in tiles. Each room divides into the nearest whole number of bays.
    [DataField(required: true)] public int BaySize;
    [DataField(required: true)] public Dictionary<RoomTheme, MarchRoomUse[]> Uses = new();
    [DataField(required: true)] public int BiasSpan;
    [DataField(required: true)] public double LocalWeight;
    // Thresholds count target props in one bay, not tiles in the entire room.
    [DataField(required: true)] public int LargeThreshold;
    [DataField(required: true)] public double LargeChance;
    [DataField(required: true)] public int BankThreshold;
    [DataField(required: true)] public double BankChance;
    [DataField(required: true)] public double AlignChance;

    void ISerializationHooks.AfterDeserialization()
    {
        if (BaySize <= 0 || BiasSpan <= 0 || !double.IsFinite(LocalWeight) || LocalWeight < 1 ||
            LargeThreshold < 0 || BankThreshold < 0)
            throw new InvalidDataException("Invalid Long March bay size, bias or furnishing threshold.");
        if (LargeChance is not (>= 0 and <= 1) || BankChance is not (>= 0 and <= 1) || AlignChance is not (>= 0 and <= 1))
            throw new InvalidDataException("Long March furnishing chances must be between zero and one.");
        foreach (var (theme, uses) in Uses)
        {
            if (uses.Length == 0)
                throw new InvalidDataException($"No Long March room uses for {theme}.");
            foreach (var use in uses)
            {
                if (use.Weight <= 0 || use.Density is not (>= 0 and <= 1) || use.WallBias is not (>= 0 and <= 1))
                    throw new InvalidDataException($"Invalid Long March room weight, density or wall bias for {theme}.");
            }
        }
    }
}

public enum MarchFloorPattern : byte { Plain, Inset, Edge, Aisle, Rug }

[DataDefinition]
public sealed partial class MarchRoomUse
{
    [DataField(required: true)] public int Weight;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Floor;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Accent;
    [DataField(required: true)] public MarchFloorPattern Pattern;
    [DataField(required: true)] public double Density;
    [DataField(required: true)] public ProtoId<RoomArrangementPrototype>[] Layouts = [];
    // If a large arrangement didn't fit, try this defining group once before repeating the others.
    [DataField] public ProtoId<RoomArrangementPrototype>? Centerpiece;
    [DataField] public ProtoId<RoomArrangementPrototype>[] LargeLayouts = [];
    [DataField(required: true)] public EntProtoId[] Fixtures = [];
    [DataField] public MarchFabrication? Fabrication;
    [DataField] public bool Banks;
    [DataField] public double WallBias = 0.3;
}

[DataDefinition]
public sealed partial class MarchFabrication : ISerializationHooks
{
    [DataField(required: true)] public double Chance;
    [DataField(required: true)] public HashSet<EntProtoId> Sites = new();
    [DataField(required: true)] public EntProtoId<LatheComponent>[] Machines = [];

    void ISerializationHooks.AfterDeserialization()
    {
        if (Chance is not (>= 0 and <= 1) || Sites.Count == 0 || Machines.Length == 0)
            throw new InvalidDataException("Invalid fabrication probability or empty sites or machines.");
    }
}
