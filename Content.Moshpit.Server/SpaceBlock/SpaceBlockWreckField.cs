using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>Owned by the round rule. An explored sector stays spent even if its ship leaves or is destroyed.</summary>
public sealed class SpaceBlockWreckField
{
    private const float GuardChance = 0.75f;
    public const int SectorSize = 33;
    // The widest side bounds a hull in every quarter-turn rotation.
    public int CompactWidth;
    public int LargeWidth;
    public int FlagshipWidth;
    public const int LoadRadius = 136;
    public const int UnloadRadius = 176;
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
        WreckSize Size, int Width)
    {
        public int Approach => 16 + Width / 2;
    }

    public readonly record struct UnvisitedWreck(EntityUid Grid, WreckSite Site, Vector2 Origin, Angle Rotation,
        GameTick LastChange, WreckObject[] Objects, WreckGuardSpawn[] Guards);

    public readonly record struct WreckObject(EntityUid Uid, Vector2i Cell, int Count);

    private static readonly WreckKind[] Kinds = Enum.GetValues<WreckKind>();

    // Matching starter wrecks share the same roll even though their layouts differ.
    public bool StarterGuarded(WreckKind kind) =>
        kind == WreckKind.Armory || new Random(HashCode.Combine(Seed, kind)).NextSingle() < GuardChance;

    public WreckSite SiteFor(Vector2i sector)
    {
        // A sector's size and clearance never depend on which neighbour loads first. Bias the
        // central battle area toward larger targets and keep occasional large finds farther out.
        var random = new Random(HashCode.Combine(Seed, sector.X, sector.Y));
        var origin = (Vector2) sector * SectorSize;
        var distance = Vector2.Distance(origin + new Vector2(SectorSize / 2f), Armory);
        var chance = 0.06f + 0.54f * Math.Clamp(1 - distance / 160f, 0, 1);
        var large = random.NextSingle() < chance;
        var width = large ? LargeWidth : CompactWidth;
        var inset = width / 2 + 3;
        var position = origin + new Vector2(random.Next(inset, SectorSize - inset), random.Next(inset, SectorSize - inset));
        return new WreckSite(sector, position, Kinds[random.Next(Kinds.Length)], random.Next(),
            large || random.NextSingle() < GuardChance, large ? WreckSize.Large : WreckSize.Compact, width);
    }

    public void Survey()
    {
        Pending.Clear();
        Considered.Clear();
        foreach (var viewer in Viewers)
        {
            var x = (int) MathF.Floor(viewer.X / SectorSize);
            var y = (int) MathF.Floor(viewer.Y / SectorSize);
            const int reach = (LoadRadius + SectorSize - 1) / SectorSize;
            for (var i = x - reach; i <= x + reach; i++)
            for (var j = y - reach; j <= y + reach; j++)
            {
                var sector = new Vector2i(i, j);
                if (Visited.Contains(sector) || Loaded.ContainsKey(sector) || !Considered.Add(sector))
                    continue;
                var site = SiteFor(sector);
                var distance = NearestSquared(site.Position);
                var delta = Vector2.Abs(site.Position - Armory);
                var clearance = (FlagshipWidth + site.Width) / 2 + 6;
                // Hulls rotate in quarter turns. Their farthest possible corner must be playable.
                var corner = delta + new Vector2(site.Width / 2f);
                if (corner.LengthSquared() > ArenaRadius * ArenaRadius ||
                    distance > LoadRadius * LoadRadius || distance < site.Approach * site.Approach ||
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
