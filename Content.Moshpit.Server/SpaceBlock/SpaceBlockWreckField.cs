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
    private const int Inset = 9;
    public const int LoadRadius = 136;
    public const int UnloadRadius = 176;
    public const int VisitRadius = 22;
    public int Seed;
    public Vector2 RedStart;
    public Vector2 BlueStart;
    public Vector2 Armory;
    public float StartRadius;
    public TimeSpan NextSurvey;
    public readonly Dictionary<Vector2i, UnvisitedWreck> Loaded = new();
    public readonly HashSet<Vector2i> Visited = new();
    public readonly List<Vector2> Viewers = new();
    public readonly HashSet<Vector2i> Considered = new();
    public readonly PriorityQueue<WreckSite, float> Pending = new();

    public readonly record struct WreckSite(Vector2i Sector, Vector2 Position, WreckKind Kind, int Seed, bool Guarded);

    public readonly record struct UnvisitedWreck(EntityUid Grid, WreckSite Site, Vector2 Origin, Angle Rotation,
        GameTick LastChange, WreckObject[] Objects);

    public readonly record struct WreckObject(EntityUid Uid, Vector2i Cell, int Count);

    private static readonly WreckKind[] Kinds = Enum.GetValues<WreckKind>();

    // Matching starter wrecks share the same roll even though their layouts differ.
    public bool StarterGuarded(WreckKind kind) => new Random(HashCode.Combine(Seed, kind)).NextSingle() < GuardChance;

    public WreckSite SiteFor(Vector2i sector)
    {
        // Independent random streams keep hulls, orientation and cargo stable across unloads and
        // different exploration orders. The exclusive upper bound puts adjacent centers at least
        // 2 * Inset + 1 metres apart, leaving a 6 m gap between even the widest 13 m hulls.
        var random = new Random(HashCode.Combine(Seed, sector.X, sector.Y));
        var position = (Vector2) sector * SectorSize +
            new Vector2(random.Next(Inset, SectorSize - Inset), random.Next(Inset, SectorSize - Inset));
        return new WreckSite(sector, position, Kinds[random.Next(Kinds.Length)], random.Next(),
            random.NextSingle() < GuardChance);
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
                if (distance > LoadRadius * LoadRadius || distance < VisitRadius * VisitRadius ||
                    Vector2.DistanceSquared(site.Position, RedStart) < StartRadius * StartRadius ||
                    Vector2.DistanceSquared(site.Position, BlueStart) < StartRadius * StartRadius ||
                    Vector2.DistanceSquared(site.Position, Armory) < 24 * 24)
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
