using System.Collections.Generic;
using System.IO;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

/// <summary>Section layouts used inside open streets and walled districts.</summary>
[DataDefinition]
public sealed partial class MarchDistricts : ISerializationHooks
{
    [DataField(required: true)] public int Size;
    [DataField(required: true)] public int MaxSize;
    [DataField(required: true)] public Dictionary<StructureMethod, int> Weights = new();

    void ISerializationHooks.AfterDeserialization()
    {
        var total = 0;
        foreach (var weight in Weights.Values)
        {
            if (weight < 0)
                throw new InvalidDataException("Invalid Long March district layout weight.");
            total = checked(total + weight);
        }
        // Limit the synchronous section builder's work per front expansion.
        if (total == 0 || Size <= 0 || Size > MaxSize || MaxSize is < 15 or > 127 || MaxSize % 2 == 0)
            throw new InvalidDataException("Invalid Long March district size, odd maximum or layout weights.");
    }
}
