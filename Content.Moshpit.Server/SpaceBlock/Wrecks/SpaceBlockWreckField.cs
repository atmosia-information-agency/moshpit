using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

[DataDefinition]
public sealed partial class WreckStarters
{
    [DataField(required: true)] public WreckKind[] Flanks = [];
    [DataField(required: true)] public float FlankJitter;
    [DataField(required: true)] public WreckKind[] Outer = [];
    [DataField(required: true)] public float MinOut;
    [DataField(required: true)] public float MaxOut;
    [DataField(required: true)] public float MinAcross;
    [DataField(required: true)] public float MaxAcross;
    [DataField(required: true)] public WreckKind Midpoint;

    // Reserve room for all four starter sites even after crews tow them away.
    public float Reach(float flankDistance) => MathF.Ceiling(MathF.Max(
        new Vector2(flankDistance, FlankJitter).Length(), new Vector2(MaxOut, MaxAcross).Length()));

    public float OutwardLimit(SpaceBlockWreckField field, float flankDistance)
    {
        // Separate each pair across the bridge axis, and the two pairs along it.
        var radius = field.CompactWidth / MathF.Sqrt(2);
        if (Flanks.Length != 2 || Outer.Length != 2 || !(FlankJitter >= 0 && flankDistance > radius &&
            MinAcross > radius && MaxAcross >= MinAcross && MinOut > FlankJitter + 2 * radius && float.IsFinite(MaxOut)))
            throw new InvalidOperationException("SpaceBlock needs two non-overlapping pairs of starter wrecks.");

        // On the shortest duel rolls, leave room for the outer corner of each starter hull.
        var limit = field.ArenaRadius - radius;
        var hub = field.ArenaRadius / 2;
        var maxOut = MathF.Min(MaxOut, MathF.Sqrt(limit * limit - MaxAcross * MaxAcross) - hub);
        if (!(maxOut >= MinOut && hub - FlankJitter > radius + field.FlagshipWidth / MathF.Sqrt(2) &&
            new Vector2(hub + FlankJitter, flankDistance).Length() <= limit))
            throw new InvalidOperationException("SpaceBlock starter wrecks must clear the flagship and arena edge.");
        return maxOut;
    }
}

/// <summary>Owned by the round rule. An explored sector stays spent even if its ship leaves or is destroyed.</summary>
[DataDefinition]
public sealed partial class SpaceBlockWreckField
{
    [DataField(required: true)] public Dictionary<WreckSize, WreckHull> Sizes = new();
    [DataField(required: true)] public WreckKind[] Kinds = [];
    [DataField(required: true)] public int SectorSize;
    [DataField(required: true)] public int SectorMargin;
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
    public Vector2 RedStart;
    public Vector2 BlueStart;
    public Vector2 Armory;
    public float ArenaRadius;
    public float StartRadius;
    public TimeSpan NextSurvey;
    public readonly Dictionary<Vector2i, UnvisitedWreck> Loaded = new();
    public readonly HashSet<Vector2i> Visited = new();
    public readonly List<Vector2> Viewers = new();
    public readonly HashSet<Vector2i> Considered = new();
    public readonly PriorityQueue<WreckSite, float> Pending = new();

    public readonly record struct WreckSite(Vector2i Sector, Vector2 Position, WreckKind Kind, int Seed, bool Guarded,
        WreckSize Size, int Width, float Approach);

    public readonly record struct UnvisitedWreck(EntityUid Grid, WreckSite Site, Vector2 Origin, Angle Rotation,
        GameTick LastChange, WreckObject[] Objects, WreckGuardSpawn[] Guards);

    public readonly record struct WreckObject(EntityUid Uid, Vector2i Cell, int Count);

    public void Validate()
    {
        if (CompactWidth <= 0 || CompactWidth > LargeWidth || SectorMargin < 1 ||
            LargeWidth + 2L * SectorMargin > SectorSize || GridClearance < 0 || GridClearance >= 2L * SectorMargin)
            throw new InvalidOperationException("SpaceBlock wrecks need room for hulls and clearance between sectors.");
        if (!(ApproachDistance >= 0 && ApproachRadius(LargeWidth) < LoadRadius &&
            LoadRadius < UnloadRadius && float.IsFinite(UnloadRadius)))
            throw new InvalidOperationException("SpaceBlock wrecks need increasing approach, load and unload radii.");
        if (Kinds.Length == 0 || CenterLargeChance is not (>= 0 and <= 1) || OuterLargeChance is not (>= 0 and <= 1) ||
            !(FalloffDistance > 0 && float.IsFinite(FalloffDistance)))
            throw new InvalidOperationException("Invalid SpaceBlock wreck distribution or empty sector pool.");
    }

    // Measure from the outer row of tile centers, but never leave a deck corner outside the circle.
    private float ApproachRadius(int width) => MathF.Max(ApproachDistance + width / 2, width / MathF.Sqrt(2));

    // Matching starter wrecks share the same roll even though their layouts differ.
    public bool StarterGuarded(WreckKind kind, WreckSize size) =>
        new Random(HashCode.Combine(Seed, kind)).NextSingle() < Sizes[size].GuardChance;

    public WreckSite SiteFor(Vector2i sector)
    {
        // A sector's size and clearance never depend on which neighbour loads first. Bias the
        // central battle area toward larger targets and keep occasional large finds farther out.
        var random = new Random(HashCode.Combine(Seed, sector.X, sector.Y));
        var origin = (Vector2) sector * SectorSize;
        var distance = Vector2.Distance(origin + new Vector2(SectorSize / 2f), Armory);
        var proximity = Math.Clamp(1 - distance / FalloffDistance, 0, 1);
        var chance = OuterLargeChance + (CenterLargeChance - OuterLargeChance) * proximity;
        var size = random.NextSingle() < chance ? WreckSize.Large : WreckSize.Compact;
        var width = size == WreckSize.Large ? LargeWidth : CompactWidth;
        var inset = width / 2 + SectorMargin;
        var position = origin + new Vector2(random.Next(inset, SectorSize - inset), random.Next(inset, SectorSize - inset));
        return new WreckSite(sector, position, Kinds[random.Next(Kinds.Length)], random.Next(),
            random.NextSingle() < Sizes[size].GuardChance, size, width, ApproachRadius(width));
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
                if (Visited.Contains(sector) || Loaded.ContainsKey(sector) || !Considered.Add(sector))
                    continue;
                var site = SiteFor(sector);
                var distance = NearestSquared(site.Position);
                var delta = Vector2.Abs(site.Position - Armory);
                var clearance = (FlagshipWidth + site.Width) / 2 + 2 * SectorMargin;
                // Hulls rotate in quarter turns. Their farthest possible corner must be playable.
                var corner = delta + new Vector2(site.Width / 2f);
                if (corner.LengthSquared() > ArenaRadius * ArenaRadius ||
                    distance > LoadRadius * LoadRadius || distance <= site.Approach * site.Approach ||
                    Vector2.DistanceSquared(site.Position, RedStart) < StartRadius * StartRadius ||
                    Vector2.DistanceSquared(site.Position, BlueStart) < StartRadius * StartRadius ||
                    Math.Max(delta.X, delta.Y) < clearance)
                    continue;
                Pending.Enqueue(site, distance);
            }
        }
    }

    public float NearestSquared(Vector2 point)
    {
        var nearest = float.PositiveInfinity;
        foreach (var viewer in Viewers)
            nearest = Math.Min(nearest, Vector2.DistanceSquared(point, viewer));
        return nearest;
    }
}
