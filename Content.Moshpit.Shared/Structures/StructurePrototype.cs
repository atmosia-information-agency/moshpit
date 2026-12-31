using System.Collections.Generic;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

public enum StructureMethod : byte { Partition, Graph, Accretion, Wfc, Diffusion }

[Prototype]
public sealed partial class StructurePreviewPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ProtoId<StructurePrototype> DefaultLayout;
    [DataField(required: true)] public ProtoId<StructurePrototype> InfiniteLayout;
    [DataField(required: true)] public ProtoId<LongMarchPreviewPrototype> LongMarch;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Ground;
    [DataField(required: true)] public int Margin;
}

/// <summary>Dimensions include the perimeter. All positions are relative to the center tile.</summary>
[Prototype("structureLayout")]
public sealed partial class StructurePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public Vector2i Size;
    // With no weights the generator partitions a fixed footprint.
    [DataField] public Dictionary<StructureMethod, int>? LayoutWeights;
    [DataField] public int TargetRooms;
    [DataField] public int MinRoom = 4;
    [DataField] public int MaxRoom = 8;
    [DataField] public int Entrances = 2;
    [DataField] public int Impacts;
    [DataField] public float DamageTileChance;
    [DataField] public ProtoId<ContentTileDefinition>[] DamagedTiles = [];
    [DataField] public int Recess;
    [DataField(required: true)] public EntProtoId Wall;
    [DataField(required: true)] public EntProtoId Window;
    [DataField] public EntProtoId? ExteriorWall;
    [DataField] public EntProtoId? ReinforcedWindow;
    [DataField] public EntProtoId? InteriorDoor;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Passage;
    [DataField] public ProtoId<ContentTileDefinition>? HallwayTrim;
    [DataField] public float AnnexChance;
    [DataField] public float DoorChance = 0.4f;
    [DataField] public float ThemeBias;
    [DataField] public int Workshops;
    [DataField] public WorkshopStock? Stock;
    [DataField] public RoomSupplies? Supplies;
    [DataField] public ProtoId<RoomArrangementPrototype>[] BorrowLayouts = [];
    [DataField] public ProtoId<RoomArrangementPrototype>[] Nooks = [];
    [DataField(required: true)] public Compartment[] Rooms = [];
}

[DataDefinition]
public sealed partial class Compartment
{
    [DataField] public RoomTheme Theme;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Floor;
    [DataField(required: true)] public EntProtoId[] Fixtures = [];
    [DataField] public ProtoId<ContentTileDefinition>? Trim;
    [DataField] public ProtoId<ContentTileDefinition>? Accent;
    [DataField] public ProtoId<RoomArrangementPrototype>[] Layouts = [];
}

public enum RoomTheme : byte { General, Medical, Industrial, Security, Electronics, Crew }

/// <summary>One small find per room with a suitable worktop.</summary>
[DataDefinition]
public sealed partial class RoomSupplies
{
    [DataField(required: true)] public HashSet<EntProtoId> Worktops = new();
    [DataField(required: true)] public Dictionary<RoomTheme, EntProtoId[]> Items = new();
}

[DataDefinition]
public sealed partial class WorkshopStock
{
    [DataField] public Dictionary<RoomTheme, HashSet<EntProtoId>> Preferences = new();
    [DataField(required: true)] public EntProtoId[] Machines = [];
    [DataField(required: true)] public EntProtoId[] Boards = [];
    [DataField(required: true)] public EntProtoId[] Tools = [];
    [DataField(required: true)] public EntProtoId[] Materials = [];
    [DataField(required: true)] public EntProtoId[] Details = [];
    [DataField(required: true)] public EntProtoId Locker;
    [DataField(required: true)] public EntProtoId[] Crates = [];
    [DataField(required: true)] public HashSet<EntProtoId> Worktops = new();
}
