using System;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>Read one disk from the original building plan, without loading sections or spawning entities.</summary>
public sealed class MarchSurvey
{
    private readonly MarchGrowth _building;
    private readonly MarchPartitions _walls;
    private readonly StructurePrototype _layout;
    private readonly Vector2i _origin;
    private readonly int _radius;
    private readonly int _limit;
    private readonly byte[] _cells;
    private int _next;

    internal MarchSurvey(StructurePrototype layout, MarchGrowth building, MarchPartitions walls,
        Vector2i origin, int radius, int limit)
    {
        _building = building;
        _layout = layout;
        _origin = origin;
        _radius = radius;
        _limit = limit;
        _walls = walls;
        var width = 2 * radius + 1;
        _cells = new byte[width * width];
    }

    /// <summary>Budget both growth and drawing, so opening a map needn't stall the simulation.</summary>
    public byte[]? Advance(int budget)
    {
        _building.Grow(_limit, budget);
        if (_building.Radius <= _limit)
            return null;

        var width = 2 * _radius + 1;
        var end = _next + Math.Min(budget, _cells.Length - _next);
        for (; _next < end; _next++)
        {
            var delta = new Vector2i(_next % width - _radius, _next / width - _radius);
            if (delta.LengthSquared > _radius * _radius)
                continue;
            var cell = _origin + delta;
            if (_building.Tiles.TryGetValue(cell, out var owner))
            {
                _cells[_next] = (byte) (owner <= 0
                    ? _walls.Partition(cell, owner, out _)
                    : RoomFloor(_building, _layout, owner));
            }
        }
        return _next == _cells.Length ? _cells : null;
    }

    internal static MarchMapTile RoomFloor(MarchGrowth growth, StructurePrototype layout, int owner)
    {
        var theme = growth.Piece(owner).Theme;
        if (theme < 0)
            return MarchMapTile.Passage;
        return layout.Rooms[theme].Theme switch
        {
            RoomTheme.Medical => MarchMapTile.Medical,
            RoomTheme.Industrial => MarchMapTile.Industrial,
            RoomTheme.Security => MarchMapTile.Security,
            RoomTheme.Electronics => MarchMapTile.Electronics,
            RoomTheme.Crew => MarchMapTile.Crew,
            _ => MarchMapTile.General,
        };
    }
}
