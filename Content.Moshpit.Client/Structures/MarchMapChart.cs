using System.Collections.Generic;
using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Pinpointer;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Moshpit.Client.Structures;

/// <summary>Translate a device's fixed plan into station map linework and department beacons.</summary>
internal sealed class MarchMapChart : INavMapChart
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPlayerManager _players = IoCManager.Resolve<IPlayerManager>();
    private readonly MarchMapState _map;
    private readonly Vector2[] _lines;
    public IReadOnlyList<NavMapSystem.NavMapBeacon> Beacons { get; }

    public MarchMapChart(MarchMapState map)
    {
        _map = map;
        _lines = Walls(map);
        Beacons = Departments(map);
    }

    public void Draw(DrawingHandleScreen handle, Vector2 center, float scale, Color floor, Color walls)
    {
        var half = new Vector2((_map.Radius + 0.5f) * scale);
        handle.DrawRect(new UIBox2(center - half, center + half), floor);
        var previous = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(center) * previous);
        // DrawPrimitives uses stack space proportional to vertex count. Keep batches bounded
        // even at maximum zoom out, without allocating or transforming vertices per frame.
        const int batch = 1024;
        for (var i = 0; i < _lines.Length; i += batch)
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _lines.AsSpan(i, Math.Min(batch, _lines.Length - i)), walls);
        handle.SetTransform(previous);

        if (!_entities.TryGetEntity(_map.Grid, out var grid) ||
            !_entities.TryGetComponent<TransformComponent>(_players.LocalEntity, out var transform) || transform.GridUid != grid)
            return;
        var position = _entities.System<SharedTransformSystem>().GetRelativePosition(transform, grid.Value);
        var offset = position - _map.Origin - new Vector2(0.5f);
        if (Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) <= _map.Radius + 0.5f)
            handle.DrawCircle(center + new Vector2(offset.X, -offset.Y) * scale, MathF.Sqrt(scale) * 2f, Color.Cyan);
    }

    private static Vector2[] Walls(MarchMapState map)
    {
        var width = map.Radius * 2 + 1;
        var lines = new List<Vector2>();
        for (var y = 0; y < width; y++)
        for (var x = 0; x < width; x++)
        {
            var i = y * width + x;
            var tile = (MarchMapTile) map.Cells[i];
            if (tile is not (MarchMapTile.Wall or MarchMapTile.Window or MarchMapTile.Door))
                continue;
            var at = new Vector2(x - map.Radius, y - map.Radius);
            var edge = tile == MarchMapTile.Door ? 0.335f : 0.5f;
            var sw = at - new Vector2(edge);
            var ne = at + new Vector2(edge);
            var nw = new Vector2(sw.X, ne.Y);
            var se = new Vector2(ne.X, sw.Y);
            if (x == 0 || !Joined(i - 1)) Line(sw, nw);
            if (x == width - 1 || !Joined(i + 1)) Line(se, ne);
            if (y == 0 || !Joined(i - width)) Line(sw, se);
            if (y == width - 1 || !Joined(i + width)) Line(nw, ne);
            if (tile == MarchMapTile.Wall)
                Line(nw, se);
            else if (tile == MarchMapTile.Door)
                Line(new Vector2(at.X, sw.Y), new Vector2(at.X, ne.Y));

            bool Joined(int index) => tile != MarchMapTile.Door && map.Cells[index] == (byte) tile;
        }
        return lines.ToArray();

        void Line(Vector2 start, Vector2 end)
        {
            lines.Add(start);
            lines.Add(end);
        }
    }

    private static List<NavMapSystem.NavMapBeacon> Departments(MarchMapState map)
    {
        // For each connected patch, choose the actual room tile closest to the centroid.
        // This keeps labels out of the passage in the middle of an L-shaped department.
        var width = map.Radius * 2 + 1;
        var visited = new bool[map.Cells.Length];
        var patch = new List<int>();
        var candidates = new List<(MarchMapTile Tile, Vector2 At)>();
        for (var i = 0; i < map.Cells.Length; i++)
        {
            var tile = (MarchMapTile) map.Cells[i];
            if (visited[i] || tile < MarchMapTile.Medical)
                continue;
            patch.Clear();
            Add(i);
            var sum = Vector2.Zero;
            for (var j = 0; j < patch.Count; j++)
            {
                var cell = patch[j];
                sum += Position(cell);
                if (cell % width != 0) Add(cell - 1);
                if (cell % width != width - 1) Add(cell + 1);
                if (cell >= width) Add(cell - width);
                if (cell < map.Cells.Length - width) Add(cell + width);
            }
            var center = sum / patch.Count;
            var nearest = Position(i);
            foreach (var cell in patch)
            {
                var at = Position(cell);
                if (Vector2.DistanceSquared(at, center) < Vector2.DistanceSquared(nearest, center))
                    nearest = at;
            }
            candidates.Add((tile, nearest));

            void Add(int index)
            {
                if (visited[index] || map.Cells[index] != (byte) tile)
                    return;
                visited[index] = true;
                patch.Add(index);
            }
        }

        // Number nearby landmarks first. Leave room for the label at the default zoom.
        candidates.Sort((a, b) => a.At.LengthSquared().CompareTo(b.At.LengthSquared()));
        var beacons = new List<NavMapSystem.NavMapBeacon>();
        var counts = new Dictionary<MarchMapTile, int>();
        foreach (var (tile, at) in candidates)
        {
            var (key, color) = tile switch
            {
                MarchMapTile.Medical => ("march-map-medical", new Color(90, 205, 255)),
                MarchMapTile.Industrial => ("march-map-industrial", new Color(255, 175, 65)),
                MarchMapTile.Security => ("march-map-security", new Color(255, 99, 99)),
                MarchMapTile.Electronics => ("march-map-electronics", new Color(214, 143, 255)),
                MarchMapTile.Crew => ("march-map-crew", new Color(133, 229, 130)),
                _ => throw new ArgumentOutOfRangeException(nameof(tile)),
            };
            var number = counts.GetValueOrDefault(tile) + 1;
            if (number > 4 || at.LengthSquared() < 36 || beacons.Exists(b =>
                    Vector2.DistanceSquared(b.Position, at) < (b.Color == color ? 42 * 42 : 16 * 16)))
                continue;
            counts[tile] = number;
            beacons.Add(new NavMapSystem.NavMapBeacon(default, color, Loc.GetString(key, ("number", number)), at));
        }
        return beacons;

        Vector2 Position(int index) => new(index % width - map.Radius, index / width - map.Radius);
    }
}
