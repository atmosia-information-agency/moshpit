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

/// <summary>Cache room fills and wall outlines in survey coordinates. Only the player dot moves.</summary>
internal sealed class MarchMapChart : INavMapChart
{
    private const int RingSegments = 192;
    private static readonly Color SurveyColor = Color.ToSrgb(new Color(255, 228, 107, 235));

    private readonly IEntityManager _entities = IoCManager.Resolve<IEntityManager>();
    private readonly IPlayerManager _players = IoCManager.Resolve<IPlayerManager>();
    private readonly MarchMapState _map;
    private readonly Vector2[] _lines;
    private readonly Vector2[] _surveyRing = new Vector2[2 * (RingSegments + 1)];
    private float _ringScale;
    private readonly List<(Color Color, Vector2[] Vertices)> _rooms = new();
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
        var rooms = Rooms(map);
        foreach (var (tile, (name, color)) in Departments)
        {
            if (!rooms.TryGetValue(tile, out var vertices))
                continue;
            // The flat DrawPrimitives overload applies FromSrgb before the screen renderer's
            // own conversion. Compensate once so the fill matches the StyleBoxFlat swatch.
            _rooms.Add((Color.ToSrgb(color), vertices.ToArray()));
            Key.Add((name, color));
        }
    }

    public void Draw(DrawingHandleScreen handle, Vector2 center, float scale, Color floor, Color walls, bool showDepartments)
    {
        var half = new Vector2((_map.Radius + 0.5f) * scale);
        handle.DrawRect(new UIBox2(center - half, center + half), floor);
        var previous = handle.GetTransform();
        handle.SetTransform(Matrix3x2.CreateScale(scale, -scale) * Matrix3x2.CreateTranslation(center) * previous);
        // DrawPrimitives uses stack space proportional to vertex count. Keep batches bounded
        // even at maximum zoom out, without allocating or transforming vertices per frame.
        if (showDepartments)
        {
            foreach (var (color, vertices) in _rooms)
                DrawBatches(handle, DrawPrimitiveTopology.TriangleList, vertices, color);
        }
        DrawSurveyRing(handle, scale);
        DrawBatches(handle, DrawPrimitiveTopology.LineList, _lines, walls);
        handle.SetTransform(previous);

        if (!_entities.TryGetEntity(_map.Grid, out var grid) ||
            !_entities.TryGetComponent<TransformComponent>(_players.LocalEntity, out var transform) || transform.GridUid != grid)
            return;
        var position = _entities.System<SharedTransformSystem>().GetRelativePosition(transform, grid.Value);
        var offset = position - _map.Origin - new Vector2(0.5f);
        if (Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) <= _map.Radius + 0.5f)
            handle.DrawCircle(center + new Vector2(offset.X, -offset.Y) * scale, MathF.Sqrt(scale) * 2f, Color.Cyan);
    }

    private void DrawSurveyRing(DrawingHandleScreen handle, float scale)
    {
        // Keep the stroke two screen pixels wide, behind walls and fixed to the survey origin.
        if (_ringScale != scale)
        {
            _ringScale = scale;
            var halfWidth = 1f / scale;
            for (var i = 0; i <= RingSegments; i++)
            {
                var (sin, cos) = MathF.SinCos(i * MathF.Tau / RingSegments);
                var direction = new Vector2(cos, sin);
                _surveyRing[2 * i] = direction * (_map.SurveyRadius - halfWidth);
                _surveyRing[2 * i + 1] = direction * (_map.SurveyRadius + halfWidth);
            }
        }
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _surveyRing, SurveyColor);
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

    // One quad per continuous row of room floor, including small rooms and irregular edges.
    private static Dictionary<MarchMapTile, List<Vector2>> Rooms(MarchMapState map)
    {
        var rooms = new Dictionary<MarchMapTile, List<Vector2>>();
        var width = map.Radius * 2 + 1;
        for (var y = 0; y < width; y++)
        for (var x = 0; x < width;)
        {
            var start = x;
            var tile = (MarchMapTile) map.Cells[y * width + x++];
            if (tile is < MarchMapTile.General or > MarchMapTile.Crew)
                continue;
            while (x < width && map.Cells[y * width + x] == (byte) tile)
                x++;
            if (!rooms.TryGetValue(tile, out var vertices))
                rooms.Add(tile, vertices = new List<Vector2>());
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
        return rooms;
    }
}
