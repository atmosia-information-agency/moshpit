using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Scanning;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Scanning;

public sealed partial class DirectionalScannerSystem
{
    public DirectionalScanArc[] ScanArcs(MapCoordinates start, EntityUid? skip, float range)
    {
        var grids = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(start.MapId, Box2.CenteredAround(start.Position, new Vector2(2 * range)),
            ref grids, approx: true, includeMap: false);
        var arcs = new List<DirectionalScanArc>();
        var spans = new List<(float Start, float End)>();
        foreach (var grid in grids)
        {
            if (grid.Owner == skip)
                continue;

            // Work in grid axes, in metres relative to the scanner. Empty tiles cast no signal.
            var (_, rotation, inverse) = _transform.GetWorldPositionRotationInvMatrix(grid.Owner);
            var origin = Vector2.Transform(start.Position, inverse);
            var size = grid.Comp.TileSize;
            var nearest = range * range;
            spans.Clear();
            foreach (var tile in _map.GetAllTiles(grid, grid.Comp))
            {
                var min = (Vector2) tile.GridIndices * size - origin;
                var max = min + new Vector2(size);
                var closest = Vector2.Clamp(Vector2.Zero, min, max);
                var distance = closest.LengthSquared();
                if (distance > range * range)
                    continue;

                nearest = MathF.Min(nearest, distance);
                if (min.X < 0 && max.X > 0 && min.Y < 0 && max.Y > 0)
                {
                    spans.Clear();
                    spans.Add((-MathF.PI, MathF.PI));
                    break;
                }

                // Project the two ends of the tile's facing edges, clipped to the range circle.
                var first = closest;
                var last = closest;
                if (min.X >= 0 || max.X <= 0)
                {
                    var limit = MathF.Sqrt(range * range - closest.X * closest.X);
                    var low = MathF.Max(min.Y, -limit);
                    var high = MathF.Min(max.Y, limit);
                    (first.Y, last.Y) = min.X >= 0 ? (low, high) : (high, low);
                }
                if (min.Y >= 0 || max.Y <= 0)
                {
                    var limit = MathF.Sqrt(range * range - closest.Y * closest.Y);
                    var low = MathF.Max(min.X, -limit);
                    var high = MathF.Min(max.X, limit);
                    (first.X, last.X) = min.Y >= 0 ? (high, low) : (low, high);
                }

                var from = MathF.Atan2(first.Y, first.X);
                var to = MathF.Atan2(last.Y, last.X);
                if (from > to)
                {
                    spans.Add((from, MathF.PI));
                    from = -MathF.PI;
                }
                spans.Add((from, to));
            }

            if (spans.Count != 0)
                MergeSpans(spans, (float) rotation.Theta, 1 - MathF.Sqrt(nearest) / range, arcs);
        }
        return arcs.ToArray();
    }

    // Merge only within a grid. Two grids on the same bearing should both register.
    private static void MergeSpans(List<(float Start, float End)> spans, float rotation, float strength,
        List<DirectionalScanArc> arcs)
    {
        spans.Sort();
        var (start, end) = spans[0];
        var first = arcs.Count;
        for (var i = 1; i < spans.Count; i++)
        {
            var span = spans[i];
            if (span.Start > end)
            {
                arcs.Add(new DirectionalScanArc(start + rotation, end - start, strength));
                start = span.Start;
            }
            end = MathF.Max(end, span.End);
        }

        // Reunite a silhouette split at the -π / π seam.
        if (arcs.Count > first && spans[0].Start == -MathF.PI && end == MathF.PI)
        {
            arcs[first] = new DirectionalScanArc(start + rotation, end - start + arcs[first].Sweep, strength);
            return;
        }
        arcs.Add(new DirectionalScanArc(start + rotation, end - start, strength));
    }
}
