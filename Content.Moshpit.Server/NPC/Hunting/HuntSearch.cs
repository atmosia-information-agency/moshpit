using System;
using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.NPC.Hunting;

internal readonly record struct HuntStep(Vector2i Cell, EntityUid? Obstacle);
internal readonly record struct HuntTraffic(float Crowding, float Help);
internal readonly record struct HuntCost(float Work, HuntTraffic Traffic, EntityUid? Obstacle);

/// <summary>
/// Resumable bidirectional A* over loaded floor. Walking and obstacle work are both priced in seconds.
/// Each search samples a tile once. The follower checks the live obstacle again before entering it.
/// </summary>
internal sealed class HuntSearch
{
    private struct Path(double cost)
    {
        public double Cost = cost;
        public Vector2i From;
        public bool Closed;
    }

    private struct Cell(HuntCost tile)
    {
        public readonly HuntCost Tile = tile;
        public Path Forward = new(double.PositiveInfinity);
        public Path Backward = new(double.PositiveInfinity);
    }

    private readonly Dictionary<Vector2i, Cell> _cells = new();
    private readonly PriorityQueue<Vector2i, (double Total, double Remaining)> _forward = new();
    private readonly PriorityQueue<Vector2i, (double Total, double Remaining)> _backward = new();
    private bool _reverse;
    private double _best = double.PositiveInfinity;
    private Vector2i _meeting;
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
        if (_cells.Count == 0)
        {
            if (Start == Goal)
                return true;
            var goal = work(Goal);
            if (!float.IsFinite(goal.Work))
                return true;
            _cells.Add(Start, new Cell(default) { Forward = new Path(0) });
            _cells.Add(Goal, new Cell(goal) { Backward = new Path(0) });
            _forward.Enqueue(Start, default);
            _backward.Enqueue(Goal, default);
        }

        // A meeting gives an upper bound. Each queue's cheapest estimate is a lower
        // bound, so either side can prove the route optimal without draining the other.
        while (_forward.TryPeek(out _, out var forward) && _backward.TryPeek(out _, out var backward) &&
               forward.Total < _best && backward.Total < _best)
        {
            if (budget-- <= 0)
                return false;

            var reverse = _reverse;
            _reverse = !reverse;
            var frontier = reverse ? _backward : _forward;
            var target = reverse ? Start : Goal;
            var here = frontier.Dequeue();
            var current = _cells[here];
            ref var path = ref (reverse ? ref current.Backward : ref current.Forward);
            if (path.Closed)
                continue;
            path.Closed = true;
            var distance = path.Cost;
            _cells[here] = current;

            var east = Visit(here + Vector2i.Right, false);
            var west = Visit(here - Vector2i.Right, false);
            var north = Visit(here + Vector2i.Up, false);
            var south = Visit(here - Vector2i.Up, false);
            // Never cut between solid corners or try to operate a door diagonally.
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
                if (!float.IsFinite(cell.Tile.Work))
                    return false;

                // Price the tile the hunter enters, even when tracing the edge backwards.
                var entered = reverse ? current.Tile : cell.Tile;
                var clear = cell.Tile.Obstacle == null;
                ref var side = ref (reverse ? ref cell.Backward : ref cell.Forward);
                if (side.Closed || diagonal && entered.Obstacle != null)
                    return clear;

                var walk = (diagonal ? Math.Sqrt(2) : 1) * _step;
                var cost = distance + walk * (1 + entered.Traffic.Crowding) + entered.Work;
                if (cost >= side.Cost)
                    return clear;

                side.Cost = cost;
                side.From = here;
                _cells[next] = cell;
                var total = cell.Forward.Cost + cell.Backward.Cost;
                if (total < _best)
                {
                    _best = total;
                    _meeting = next;
                }
                var dx = Math.Abs(target.X - next.X);
                var dy = Math.Abs(target.Y - next.Y);
                var remaining = (Math.Max(dx, dy) + (Math.Sqrt(2) - 1) * Math.Min(dx, dy)) * _step;
                frontier.Enqueue(next, (cost + remaining, remaining));
                return clear;
            }
        }

        if (double.IsFinite(_best))
            BuildRoute(route);
        return true;
    }

    private void BuildRoute(List<HuntStep> route)
    {
        var here = _meeting;
        while (here != Goal)
        {
            here = _cells[here].Backward.From;
            route.Add(new HuntStep(here, _cells[here].Tile.Obstacle));
        }
        route.Reverse();
        here = _meeting;
        while (here != Start)
        {
            var cell = _cells[here];
            route.Add(new HuntStep(here, cell.Tile.Obstacle));
            here = cell.Forward.From;
        }
    }
}
