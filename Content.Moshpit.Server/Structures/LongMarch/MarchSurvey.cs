using System;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>One fixed chart. Read exact partitions within the survey and project the branches beyond it.</summary>
public sealed class MarchSurvey
{
    private readonly MarchGrowth _building;
    private readonly MarchGrowth _forecast;
    private readonly MarchPartitions _actual;
    private readonly MarchPartitions _predicted;
    private readonly StructurePrototype _layout;
    private readonly MarchMaps _maps;
    private readonly Vector2i _origin;
    private readonly byte[] _cells;
    private int _next;

    internal MarchSurvey(int seed, LongMarchPreviewPrototype preset, StructurePrototype layout,
        MarchGrowth building, MarchPartitions actual, Vector2i origin, MarchMaps maps)
    {
        _building = building;
        _layout = layout;
        _maps = maps;
        _origin = origin;
        _actual = actual;
        _forecast = building.Forecast(origin, maps, preset.Architecture, layout);
        _predicted = new MarchPartitions(seed, preset, layout, _forecast, origin);
        var width = 2 * maps.Radius + 1;
        _cells = new byte[width * width];
    }

    /// <summary>Budget both growth and drawing, so opening a map needn't stall the simulation.</summary>
    public byte[]? Advance(int budget)
    {
        var radius = _maps.Radius;
        var limit = (int) Math.Ceiling(Math.Sqrt(2) * radius) + 10;
        if (_forecast.Radius <= limit)
        {
            _forecast.Grow(limit, budget);
            if (_forecast.Radius <= limit)
                return null;
        }
        var width = 2 * radius + 1;
        var end = _next + Math.Min(budget, _cells.Length - _next);
        for (; _next < end; _next++)
        {
            var delta = new Vector2i(_next % width - radius, _next / width - radius);
            _cells[_next] = (byte) (delta.LengthSquared <= _maps.SurveyRadius * _maps.SurveyRadius
                ? Read(_building, _actual, _origin + delta)
                : Read(_forecast, _predicted, delta));
        }
        return _next == _cells.Length ? _cells : null;
    }

    private MarchMapTile Read(MarchGrowth growth, MarchPartitions partitions, Vector2i cell)
    {
        if (!growth.Tiles.TryGetValue(cell, out var owner))
            return MarchMapTile.Unknown;
        if (owner <= 0)
            return partitions.Partition(cell, owner, out _);
        return RoomFloor(growth, _layout, owner);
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
