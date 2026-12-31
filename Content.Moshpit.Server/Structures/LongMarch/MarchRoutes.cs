using System;
using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>Estimate the fraction of a local trip spent doubling back to reach a find.</summary>
public sealed class MarchRoutes
{
    private readonly int _radius;
    private readonly int _width;
    private readonly int[] _directions;
    private readonly int[] _queue;
    private readonly int[] _distance;
    private readonly int[] _fromExit;

    public MarchRoutes(int radius)
    {
        _radius = radius;
        // One sentinel row and column on each side keep both exit searches inside the array.
        _width = radius * 2 + 3;
        _directions = [1, _width, -1, -_width];
        _queue = new int[_width * _width];
        _distance = new int[_queue.Length];
        _fromExit = new int[_queue.Length];
    }

    public double Detour(IReadOnlyDictionary<Vector2i, int> tiles, Vector2i at)
    {
        // Flood the original floor plan, treating doors as open and ignoring movable furniture.
        // Every pair of exits on this walking-distance frontier costs 2 * radius via the find.
        Array.Fill(_distance, -1);
        var center = _queue.Length / 2;
        _queue[0] = center;
        _distance[center] = 0;
        var corner = at - Vector2i.One * (_radius + 1);
        var count = 1;
        for (var i = 0; i < count; i++)
        {
            var cell = _queue[i];
            if (_distance[cell] == _radius)
            {
                // Two sweeps approximate the longest shortest walk between exits. A through
                // route can use all 2R steps. A single narrow approach forces a return trip.
                var far = FarthestExit(cell);
                var other = FarthestExit(far);
                return 1 - _fromExit[other] / (2.0 * _radius);
            }
            foreach (var step in _directions)
            {
                var next = cell + step;
                if (_distance[next] != -1)
                    continue;
                var point = corner + new Vector2i(next % _width, next / _width);
                if (!tiles.TryGetValue(point, out var owner) || owner == 0)
                {
                    _distance[next] = -2;
                    continue;
                }
                _distance[next] = _distance[cell] + 1;
                _queue[count++] = next;
            }
        }
        return 1;
    }

    private int FarthestExit(int start)
    {
        Array.Fill(_fromExit, -1);
        _queue[0] = start;
        _fromExit[start] = 0;
        var count = 1;
        var far = start;
        for (var i = 0; i < count; i++)
        {
            var cell = _queue[i];
            if (_distance[cell] == _radius)
                far = cell;
            foreach (var step in _directions)
            {
                var next = cell + step;
                if (_distance[next] < 0 || _fromExit[next] >= 0)
                    continue;
                _fromExit[next] = _fromExit[cell] + 1;
                _queue[count++] = next;
            }
        }
        return far;
    }
}
