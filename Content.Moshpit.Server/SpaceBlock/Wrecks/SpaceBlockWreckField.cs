using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>Owned by the round rule. An explored site stays spent even if its ship leaves or is destroyed.</summary>
[DataDefinition]
public sealed partial class SpaceBlockWreckField
{
    [DataField(required: true)] public Dictionary<WreckSize, WreckHull> Sizes = new();
    [DataField(required: true)] public WreckKind[] Kinds = [];
    [DataField(required: true)] public int SectorSize;
    [DataField(required: true)] public int GridClearance;
    [DataField(required: true)] public float LoadRadius;
    [DataField(required: true)] public float UnloadRadius;
    [DataField(required: true)] public float ApproachDistance;
    [DataField(required: true)] public float CenterLargeChance;
    [DataField(required: true)] public float OuterLargeChance;
    [DataField(required: true)] public float FalloffDistance;

    // The widest side bounds a hull in every quarter-turn rotation.
    public int CompactWidth;
    public int LargeWidth;
    public int FlagshipWidth;
    public int Seed;
    public Vector2 Armory;
    public float ArenaRadius;
    public TimeSpan NextSurvey;
    public readonly Dictionary<Vector2i, UnvisitedWreck> Loaded = new();
    public readonly HashSet<Vector2i> Visited = new();
    public readonly List<Vector2> Viewers = new();
    public readonly HashSet<Vector2i> Considered = new();
    public readonly PriorityQueue<WreckSite, float> Pending = new();

    public readonly record struct WreckSite(Vector2i Slot, Vector2 Position, WreckKind Kind, int Seed, bool Guarded,
        WreckSize Size, int Width, float Approach);

    public readonly record struct UnvisitedWreck(EntityUid Grid, WreckSite Site, Vector2 Origin, Angle Rotation,
        GameTick LastChange, WreckObject[] Objects, WreckGuardSpawn[] Guards);

    public readonly record struct WreckObject(EntityUid Uid, Vector2i Cell, int Count);

    public void Validate()
    {
        var clearance = (long) GridClearance;
        if (CompactWidth <= 0 || CompactWidth > LargeWidth || clearance < 0 ||
            2 * (CompactWidth + clearance) >= SectorSize || LargeWidth + clearance >= SectorSize)
            throw new InvalidOperationException("SpaceBlock sectors need room for one large or four compact hulls with clearance.");
        if (!(ApproachDistance >= 0 && ApproachRadius(LargeWidth) < LoadRadius &&
            LoadRadius < UnloadRadius && float.IsFinite(UnloadRadius)))
            throw new InvalidOperationException("SpaceBlock wrecks need increasing approach, load and unload radii.");
        if (Kinds.Length == 0 || CenterLargeChance is not (>= 0 and <= 1) || OuterLargeChance is not (>= 0 and <= 1) ||
            !(FalloffDistance > 0 && float.IsFinite(FalloffDistance)))
            throw new InvalidOperationException("Invalid SpaceBlock wreck distribution or empty sector pool.");
    }

    // Measure from the outer row of tile centers, but never leave a deck corner outside the circle.
    private float ApproachRadius(int width) => MathF.Max(ApproachDistance + width / 2, width / MathF.Sqrt(2));

    // Decide the entire sector before considering viewers or live grids. Towing a large hull
    // away must never reveal four new wrecks, and visiting one compact leaves its neighbours intact.
    public IEnumerable<WreckSite> SitesFor(Vector2i sector)
    {
        var random = new Random(HashCode.Combine(Seed, sector.X, sector.Y));
        var origin = (Vector2) sector * SectorSize;
        var distance = Vector2.Distance(origin + new Vector2(SectorSize / 2f), Armory);
        var proximity = Math.Clamp(1 - distance / FalloffDistance, 0, 1);
        var chance = OuterLargeChance + (CenterLargeChance - OuterLargeChance) * proximity;
        // For a large-sector probability p, p / (p + 4(1-p)) of the wrecks are large.
        // Solve for p to preserve the configured chance when all slots fit.
        var first = sector * 2;
        if (random.NextSingle() < 4 * chance / (1 + 3 * chance) &&
            Fit(first, origin, SectorSize, WreckSize.Large, LargeWidth) is { } large)
        {
            yield return large;
            yield break;
        }

        // Near the flagship or the arena rim a compact hull may still fit.
        var half = SectorSize / 2f;
        for (var x = 0; x < 2; x++)
        for (var y = 0; y < 2; y++)
        {
            var offset = new Vector2i(x, y);
            if (Fit(first + offset, origin + (Vector2) offset * half, half, WreckSize.Compact, CompactWidth) is { } small)
                yield return small;
        }

        WreckSite? Fit(Vector2i slot, Vector2 start, float side, WreckSize size, int width)
        {
            var inset = (width + GridClearance) / 2f;
            var position = start + new Vector2(inset) +
                new Vector2(random.NextSingle(), random.NextSingle()) * (side - 2 * inset);
            var delta = Vector2.Abs(position - Armory);
            // Quarter turns can put the widest side on either axis.
            var corner = delta + new Vector2(width / 2f);
            if (corner.LengthSquared() > ArenaRadius * ArenaRadius ||
                Math.Max(delta.X, delta.Y) < (FlagshipWidth + width) / 2f + GridClearance)
                return null;

            return new WreckSite(slot, position, Kinds[random.Next(Kinds.Length)], random.Next(),
                random.NextSingle() < Sizes[size].GuardChance, size, width, ApproachRadius(width));
        }
    }

    public void Survey()
    {
        Pending.Clear();
        Considered.Clear();
        var reach = (int) MathF.Ceiling(LoadRadius / SectorSize);
        foreach (var viewer in Viewers)
        {
            var x = (int) MathF.Floor(viewer.X / SectorSize);
            var y = (int) MathF.Floor(viewer.Y / SectorSize);
            for (var i = x - reach; i <= x + reach; i++)
            for (var j = y - reach; j <= y + reach; j++)
            {
                var sector = new Vector2i(i, j);
                if (!Considered.Add(sector))
                    continue;
                foreach (var site in SitesFor(sector))
                {
                    if (Visited.Contains(site.Slot) || Loaded.ContainsKey(site.Slot))
                        continue;
                    if (TryGetLoadDistanceSquared(site, out var distance))
                        Pending.Enqueue(site, distance);
                }
            }
        }
    }

    public bool TryGetLoadDistanceSquared(WreckSite site, out float distance)
    {
        distance = NearestSquared(site.Position);
        return distance <= LoadRadius * LoadRadius && distance > site.Approach * site.Approach;
    }

    public float NearestSquared(Vector2 point)
    {
        var nearest = float.PositiveInfinity;
        foreach (var viewer in Viewers)
            nearest = Math.Min(nearest, Vector2.DistanceSquared(point, viewer));
        return nearest;
    }
}
