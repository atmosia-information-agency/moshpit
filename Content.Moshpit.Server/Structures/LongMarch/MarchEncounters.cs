using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Moshpit.Server.NPC.Hunting;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.Structures.LongMarch;

[DataDefinition]
public sealed partial class MarchEncounters : ISerializationHooks
{
    [DataField(required: true)] public int SafeSections;
    [DataField] public int RampDistance;
    [DataField(required: true)] public double ExtractionMultiplier;
    [DataField(required: true)] public Dictionary<EntProtoId<MarchHunterComponent>, double> Chances = new();

    void ISerializationHooks.AfterDeserialization()
    {
        foreach (var chance in Chances.Values)
        {
            if (chance is not (>= 0 and <= 1))
                throw new InvalidDataException("Invalid Long March encounter probability.");
        }
        if (SafeSections < 0 || RampDistance < 0 || !ValidMultiplier(ExtractionMultiplier))
            throw new InvalidDataException("Invalid Long March safe area or combined encounter probability.");
    }

    public bool ValidMultiplier(double multiplier) => multiplier >= 1 && Chances.Values.Sum() * multiplier <= 1;

    /// <summary>Leave the start in any direction to reach base odds. Further increases require progress toward extraction.</summary>
    public double Multiplier(Vector2 center, Vector2 destination)
    {
        var distance = center.Length();
        if (distance < RampDistance)
            return distance / RampDistance;

        var remaining = destination.Length() - RampDistance;
        var progress = Math.Max(0, 1 - Vector2.Distance(center, destination) / remaining);
        return 1 + progress * (ExtractionMultiplier - 1);
    }
}

/// <summary>Use the original destination even after the beacon snaps to a nearby free tile.</summary>
internal sealed record LiveMarch(EntityUid Beacon, MarchEncounters Encounters, Vector2 Destination)
{
    public EntProtoId<MarchHunterComponent>? Roll(int seed, Vector2i section, Vector2i center, out MarchRandom random)
    {
        random = new MarchRandom(unchecked((seed ^ 0x572a19) + section.X * 73856093 + section.Y * 19349663));
        if (Math.Max(Math.Abs(section.X), Math.Abs(section.Y)) <= Encounters.SafeSections)
            return null;

        var roll = random.Next() / Encounters.Multiplier(center, Destination);
        foreach (var (mob, chance) in Encounters.Chances)
        {
            roll -= chance;
            if (roll < 0)
                return mob;
        }
        return null;
    }
}
