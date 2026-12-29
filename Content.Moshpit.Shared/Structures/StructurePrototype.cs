using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

/// <summary>Dimensions include the perimeter. All positions are relative to the center tile.</summary>
[Prototype("structureLayout")]
public sealed partial class StructurePrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public Vector2i Size;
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
    [DataField(required: true)] public Compartment[] Rooms = [];
}

[DataDefinition]
public sealed partial class Compartment
{
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Floor;
    [DataField(required: true)] public EntProtoId[] Fixtures = [];
    [DataField] public EntProtoId[] Islands = [];
}
