using System.Collections.Generic;
using System.IO;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

[Prototype]
public sealed partial class RoomArrangementPrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ArrangementProp[] Props = [];
    public Vector2i Size { get; private set; }

    void ISerializationHooks.AfterDeserialization()
    {
        if (Props.Length == 0)
            throw new InvalidDataException($"Room arrangement {ID} has no props.");

        var occupied = new HashSet<Vector2i>();
        var max = Vector2i.Zero;
        foreach (var prop in Props)
        {
            var offset = prop.Offset;
            if (offset.X < 0 || offset.Y < 0 || !occupied.Add(offset))
                throw new InvalidDataException($"Invalid or duplicate offset {offset} in room arrangement {ID}.");
            if (prop.Facing is < 0 or > 3)
                throw new InvalidDataException($"Invalid facing {prop.Facing} in room arrangement {ID}.");
            max = Vector2i.ComponentMax(max, offset);
        }
        Size = max + Vector2i.One;
    }
}

[DataDefinition]
public sealed partial class ArrangementProp
{
    [DataField(required: true)] public EntProtoId Entity;
    [DataField(required: true)] public Vector2i Offset;
    // Quarter turns from south before the entire group rotates.
    [DataField] public int Facing;
}
