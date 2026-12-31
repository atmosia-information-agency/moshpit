using System;
using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.NPC.Hunting;

internal readonly record struct HuntStep(Vector2i Cell, EntityUid? Obstacle);
internal readonly record struct HuntTraffic(float Crowding, float Help);
internal readonly record struct HuntCost(float Work, HuntTraffic Traffic, EntityUid? Obstacle);

/// <summary>
/// Resumable A* over loaded floor. Walking and obstacle work are both priced in seconds.
/// Each search samples a tile once. The follower checks the live obstacle again before entering it.
/// </summary>
internal sealed class HuntSearch
{
    private struct Cell(HuntCost tile)
    {
        public readonly HuntCost Tile = tile;
        public float Cost = float.PositiveInfinity;
        public Vector2i From;
        public bool Closed;
    }

    private readonly Dictionary<Vector2i, Cell> _cells = new();
    private readonly PriorityQueue<Vector2i, (float Total, float Remaining)> _frontier = new();
    private readonly float _step;
    public readonly Vector2i Start;
    public readonly Vector2i Goal;

    private readonly bool _refreshed;

    public HuntSearch(Vector2i start, Vector2i goal, float speed, bool refreshed = false)
    {
        Start = start;
        Goal = goal;
        _refreshed = refreshed;
        _step = 1 / speed;
        _cells[start] = new Cell(default) { Cost = 0 };
        _frontier.Enqueue(start, default);
    }

    // A long search may have priced a corridor before a packmate committed to it.
    // Refresh at most once, still within the shared planning budget.
    public bool NeedsRefresh(List<HuntStep> route, Func<Vector2i, EntityUid?, HuntTraffic> traffic)
    {
        if (_refreshed)
            return false;
        foreach (var step in route)
        {
            if (step.Cell != Goal && _cells[step.Cell].Tile.Traffic != traffic(step.Cell, step.Obstacle))
                return true;
        }
        return false;
    }

    /// <summary>Returns true on success or exhaustion. A successful route is stored in reverse order.</summary>
    public bool Advance(int budget, Func<Vector2i, HuntCost> work, List<HuntStep> route)
    {
        while (budget-- > 0 && _frontier.TryDequeue(out var here, out _))
        {
            var current = _cells[here];
            if (current.Closed)
                continue;
            if (here == Goal)
            {
                while (here != Start)
                {
                    var step = _cells[here];
                    route.Add(new HuntStep(here, step.Tile.Obstacle));
                    here = step.From;
                }
                return true;
            }
            current.Closed = true;
            _cells[here] = current;

            var east = Visit(here + Vector2i.Right, false);
            var west = Visit(here - Vector2i.Right, false);
            var north = Visit(here + Vector2i.Up, false);
            var south = Visit(here - Vector2i.Up, false);
            // Never cut between two solid corners or try to operate a door diagonally.
            if (east && north) Visit(here + Vector2i.UpRight, true);
            if (east && south) Visit(here + Vector2i.DownRight, true);
            if (west && north) Visit(here + Vector2i.UpLeft, true);
            if (west && south) Visit(here + Vector2i.DownLeft, true);

            bool Visit(Vector2i next, bool diagonal)
            {
                if (!_cells.TryGetValue(next, out var cell))
                {
                    cell = new Cell(work(next));
                    _cells.Add(next, cell);
                }
                var clear = cell.Tile.Obstacle == null && float.IsFinite(cell.Tile.Work);
                var walk = (diagonal ? MathF.Sqrt(2) : 1) * _step;
                var cost = current.Cost + walk * (1 + cell.Tile.Traffic.Crowding) + cell.Tile.Work;
                if (cell.Closed || cost >= cell.Cost || diagonal && !clear)
                    return clear;

                cell.Cost = cost;
                cell.From = here;
                _cells[next] = cell;
                var dx = Math.Abs(Goal.X - next.X);
                var dy = Math.Abs(Goal.Y - next.Y);
                var remaining = (Math.Max(dx, dy) + (MathF.Sqrt(2) - 1) * Math.Min(dx, dy)) * _step;
                _frontier.Enqueue(next, (cost + remaining, remaining));
                return clear;
            }
        }
        return _frontier.Count == 0;
    }
}
