using System.Collections.Generic;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

public enum StructureMethod : byte { Partition, Graph, Accretion, Wfc, Diffusion }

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
    [DataField] public int Recess;
    [DataField] public EntProtoId Wall = "WallSolid";
    [DataField] public EntProtoId Window = "Window";
    [DataField] public EntProtoId? ExteriorWall;
    [DataField] public EntProtoId? ReinforcedWindow;
    [DataField] public EntProtoId? InteriorDoor;
    [DataField] public ProtoId<ContentTileDefinition> Passage = "FloorSteel";
    [DataField] public ProtoId<ContentTileDefinition>? HallwayTrim;
    [DataField] public float AnnexChance;
    [DataField] public float DoorChance = 0.4f;
    [DataField] public float ThemeBias;
    [DataField] public int Workshops;
    [DataField] public WorkshopStock? Stock;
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
    [DataField] public RoomArrangement[] Layouts = [];
}

public enum RoomTheme : byte { General, Medical, Industrial, Security, Electronics, Crew }

public enum RoomArrangement : byte
{
    Mess, Games, Dispatch, Booth, Console, Waiting, Parts, Sorting,
    Ward, Triage, Armory, Workshop, Office, Solar, Gallery, Dining,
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
    [DataField(required: true)] public EntProtoId[] Crates = [];
}
