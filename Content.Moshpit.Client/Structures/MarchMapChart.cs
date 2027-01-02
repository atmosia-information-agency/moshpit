using System.Collections.Generic;
using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Moshpit.Shared.Structures;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.Moshpit.Client.Structures;

/// <summary>Cache fills and wall outlines relative to the chart center. Only the player marker moves.</summary>
internal sealed class MarchMapChart : INavMapChart
{
    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPlayerManager _players = IoCManager.Resolve<IPlayerManager>();
    private readonly MarchMapState _map;
    private readonly Vector2[] _lines;
    private readonly Vector2[] _playerArrow = new Vector2[3];
    private readonly List<(Color? Color, Vector2[] Vertices)> _fills = new();
    public float Radius => _map.Radius + 0.5f;
    public readonly List<(string Name, Color Color)> Key = new();

    internal static readonly IReadOnlyDictionary<MarchMapTile, (string Name, Color Color)> Departments =
        new Dictionary<MarchMapTile, (string, Color)>
        {
            [MarchMapTile.Medical] = ("march-map-medical", new Color(32, 113, 165)),
            [MarchMapTile.Industrial] = ("march-map-industrial", new Color(179, 110, 30)),
            [MarchMapTile.Security] = ("march-map-security", new Color(175, 55, 67)),
            [MarchMapTile.Electronics] = ("march-map-electronics", new Color(125, 72, 173)),
            [MarchMapTile.Crew] = ("march-map-crew", new Color(41, 118, 79)),
            [MarchMapTile.General] = ("march-map-general", new Color(82, 98, 116)),
        };

    public MarchMapChart(MarchMapState map)
    {
        _map = map;
        _lines = Walls(map);
        var fills = FloorRuns(map);
        if (fills.TryGetValue(MarchMapTile.Passage, out var floor))
            _fills.Add((null, floor.ToArray()));
        foreach (var (tile, (name, color)) in Departments)
        {
            if (!fills.TryGetValue(tile, out var vertices))
                continue;
            // The flat DrawPrimitives overload applies FromSrgb before the screen renderer's
            // own conversion. Compensate once so the fill matches the StyleBoxFlat swatch.
            _fills.Add((Color.ToSrgb(color), vertices.ToArray()));
            Key.Add((name, color));
        }
    }

    public void Draw(DrawingHandleScreen handle, UIBox2 view, Vector2 center, float scale, Color floor, Color walls, bool showDepartments)
    {
        var previous = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(center) * previous);
        // DrawPrimitives uses stack space proportional to vertex count. Keep batches bounded
        // even at maximum zoom out, without allocating or transforming vertices per frame.
        floor = Color.ToSrgb(floor);
        foreach (var (color, vertices) in _fills)
            DrawBatches(handle, DrawPrimitiveTopology.TriangleList, vertices, showDepartments ? color ?? floor : floor);
        DrawBatches(handle, DrawPrimitiveTopology.LineList, _lines, walls);
        handle.SetTransform(previous);

        if (!_entities.TryGetEntity(_map.Grid, out var grid) ||
            !_entities.TryGetComponent<TransformComponent>(_players.LocalEntity, out var transform) || transform.GridUid != grid)
            return;
        var position = _entities.System<SharedTransformSystem>().GetRelativePosition(transform, grid.Value);
        var offset = position - _map.Origin - new Vector2(0.5f);
        DrawPlayer(handle, view, center + new Vector2(offset.X, -offset.Y) * scale, scale);
    }

    private void DrawPlayer(DrawingHandleScreen handle, UIBox2 view, Vector2 player, float scale)
    {
        // The player can be well outside this patch. Point to them without zooming out the floor plan.
        var delta = player - view.Center;
        var half = Vector2.Max(view.Size / 2 - new Vector2(10), Vector2.One);
        var relative = Vector2.Abs(delta / half);
        var extent = MathF.Max(relative.X, relative.Y);
        if (extent <= 1)
        {
            var radius = MathF.Max(4f, MathF.Sqrt(scale) * 2f);
            handle.DrawCircle(player, radius + 1, Color.Black);
            handle.DrawCircle(player, radius, Color.Cyan);
            return;
        }

        var tip = view.Center + delta / extent;
        var forward = Vector2.Normalize(delta);
        var side = new Vector2(-forward.Y, forward.X) * 6;
        var tail = tip - forward * 14;
        _playerArrow[0] = tip;
        _playerArrow[1] = tail + side;
        _playerArrow[2] = tail - side;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _playerArrow, Color.Cyan);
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

    private static void DrawBatches(DrawingHandleScreen handle, DrawPrimitiveTopology topology, Vector2[] vertices, Color color)
    {
        const int batch = 1020; // Whole triangles and line segments.
        for (var i = 0; i < vertices.Length; i += batch)
            handle.DrawPrimitives(topology, vertices.AsSpan(i, Math.Min(batch, vertices.Length - i)), color);
    }

    // One quad per horizontal fill run. Leave unknown cells blank even with departments hidden.
    private static Dictionary<MarchMapTile, List<Vector2>> FloorRuns(MarchMapState map)
    {
        var fills = new Dictionary<MarchMapTile, List<Vector2>>();
        var width = map.Radius * 2 + 1;
        for (var y = 0; y < width; y++)
        for (var x = 0; x < width;)
        {
            var start = x;
            var tile = Fill((MarchMapTile) map.Cells[y * width + x++]);
            while (x < width && Fill((MarchMapTile) map.Cells[y * width + x]) == tile)
                x++;
            if (tile == MarchMapTile.Unknown)
                continue;
            if (!fills.TryGetValue(tile, out var vertices))
                fills.Add(tile, vertices = new List<Vector2>());
            var left = start - map.Radius - 0.5f;
            var right = x - map.Radius - 0.5f;
            var bottom = y - map.Radius - 0.5f;
            vertices.Add(new Vector2(left, bottom));
            vertices.Add(new Vector2(left, bottom + 1));
            vertices.Add(new Vector2(right, bottom + 1));
            vertices.Add(new Vector2(right, bottom + 1));
            vertices.Add(new Vector2(right, bottom));
            vertices.Add(new Vector2(left, bottom));
        }
        return fills;

        static MarchMapTile Fill(MarchMapTile tile) =>
            tile == MarchMapTile.Unknown || Departments.ContainsKey(tile) ? tile : MarchMapTile.Passage;
    }
}
