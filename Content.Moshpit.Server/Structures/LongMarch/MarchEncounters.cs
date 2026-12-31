using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Content.Moshpit.Server.NPC.Hunting;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.Structures.LongMarch;

[DataDefinition]
public sealed partial class MarchEncounters : ISerializationHooks
{
    [DataField(required: true)] public int SafeSections;
    [DataField(required: true)] public double ExtractionMultiplier;
    [DataField(required: true)] public Dictionary<EntProtoId<MarchHunterComponent>, double> Chances = new();

    void ISerializationHooks.AfterDeserialization()
    {
        var total = 0d;
        foreach (var chance in Chances.Values)
        {
            if (chance is not (>= 0 and <= 1))
                throw new InvalidDataException("Invalid Long March encounter probability.");
            total += chance;
        }
        if (SafeSections < 0 || !(ExtractionMultiplier >= 1 && total * ExtractionMultiplier <= 1))
            throw new InvalidDataException("Invalid Long March safe area or combined encounter probability.");
    }
}

/// <summary>Use the original destination even after the beacon snaps to a nearby free tile.</summary>
internal sealed class MarchEncounterPlan(MarchEncounters settings, Vector2 destination)
{
    public EntProtoId<MarchHunterComponent>? Roll(int seed, Vector2i section, Vector2i center, out MarchRandom random)
    {
        random = new MarchRandom(unchecked((seed ^ 0x572a19) + section.X * 73856093 + section.Y * 19349663));
        if (Math.Max(Math.Abs(section.X), Math.Abs(section.Y)) <= settings.SafeSections)
            return null;

        var progress = Math.Max(0, 1 - Vector2.Distance(center, destination) / destination.Length());
        var roll = random.Next() / (1 + progress * (settings.ExtractionMultiplier - 1));
        foreach (var (mob, chance) in settings.Chances)
        {
            roll -= chance;
            if (roll < 0)
                return mob;
        }
        return null;
    }
}
