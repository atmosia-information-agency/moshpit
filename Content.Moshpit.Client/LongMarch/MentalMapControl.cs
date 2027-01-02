using System.Collections.Generic;
using System.Numerics;
using Content.Client.Stylesheets.Fonts;
using Content.Moshpit.Client.Structures;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Structures;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Moshpit.Client.LongMarch;

internal readonly record struct MentalMapPin(MarchMapPoint Point, string Icon, Color Color, string Label, string ShortLabel);

internal sealed class MentalMapControl : Control
{
    private const int ChunkSize = MarchMapChunk.Size;
    private const int AtlasSize = 1024;
    private static readonly Color Background = new(12, 19, 28);
    private static readonly Color Tag = new(5, 11, 20, 230);
    private static readonly Color Bearing = new(163, 255, 216);
    private readonly IClyde _clyde = IoCManager.Resolve<IClyde>();
    private readonly Font _font;
    private readonly Font _icons;
    private readonly Dictionary<Vector2i, byte[]> _cached = new();
    private int _stride;
    private readonly Rgba32[] _pixels = new Rgba32[ChunkSize * ChunkSize];
    private OwnedTexture? _atlas;
    private readonly List<(MentalMapPin Pin, Vector2 At)> _visible = new();
    private readonly List<(UIBox2 Box, MentalMapPin Pin, string Text)> _labels = new();
    private IReadOnlyList<MentalMapPin> _pins = [];
    private (Vector2 Center, Vector2 Player, Vector2i Size, float Scale, float UIScale)? _layout;
    private Vector2? _press;
    private Vector2 _startCenter;
    private bool _dragged;
    public float ZoomLevel { get; set; } = 12;
    public bool Compact;
    public int? Target;
    private Vector2 _center;
    private Vector2 Midpoint => (Vector2) PixelSize / 2;
    private float MinZoom => MathF.Max(0.05f, MathF.Max(Width, Height) / ((AtlasSize - 2) * ChunkSize));
    private float Scale => MathF.Max(ZoomLevel, MinZoom) * UIScale;
    // Discrete steps keep the font cache bounded while the camera zooms.
    private float LabelScale => UIScale * MathF.Min(Compact ? 0.8f : 1f,
        ZoomLevel switch { >= 7 => 1f, >= 3 => 0.9f, >= 1 => 0.8f, _ => 0.7f });
    private float IconScale => UIScale * MathF.Min(Compact ? 0.75f : 1f,
        ZoomLevel switch { >= 7 => 1f, >= 3 => 0.8f, >= 1 => 0.65f, _ => 0.5f });

    public Dictionary<Vector2i, byte[]> Chunks = new();
    public int Self;
    public Vector2 Player;
    public bool Following = true;
    public Vector2? Destination;
    public event Action? Panned;
    private UIBox2 View => PixelSizeBox;
    public int? Selected;
    public Vector2? Waypoint;
    public event Action<int?, Vector2>? Picked;

    public MentalMapControl()
    {
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
        VerticalExpand = true;
        HorizontalExpand = true;
        var fonts = new NotoFontFamilyStack(IoCManager.Resolve<IResourceCache>());
        _font = fonts.GetFont(10, FontKind.Bold);
        _icons = fonts.GetFont(13, FontKind.Bold);
    }

    public void SetPins(IReadOnlyList<MentalMapPin> pins)
    {
        _pins = pins;
        _layout = null;
    }

    public void CenterOn(Vector2 position) => _center = position;

    public void Overview()
    {
        if (_pins.Count == 0)
            return;
        var min = _pins[0].Point.Position;
        var max = min;
        foreach (var pin in _pins)
        {
            min = Vector2.Min(min, pin.Point.Position);
            max = Vector2.Max(max, pin.Point.Position);
        }
        // Station maps can reveal disconnected rooms far beyond the expedition's markers.
        foreach (var index in Chunks.Keys)
        {
            var corner = (Vector2) index * ChunkSize;
            min = Vector2.Min(min, corner);
            max = Vector2.Max(max, corner + new Vector2(ChunkSize));
        }
        _center = (min + max) / 2;
        var size = Vector2.Max(max - min, Vector2.One);
        ZoomLevel = Math.Clamp(MathF.Min((Width - 80) / size.X, (Height - 80) / size.Y), MinZoom, 12f);
    }

    public void Zoom(float steps) => Zoom(steps, Midpoint);

    private void Zoom(float steps, Vector2 pixel)
    {
        if (Following)
            pixel = Midpoint;
        var anchor = World(pixel);
        ZoomLevel = Math.Clamp(ZoomLevel * MathF.Pow(1.3f, steps), MinZoom, 36f);
        _center += anchor - World(pixel);
    }

    private static Vector2 Flip(Vector2 value) => new(value.X, -value.Y);
    private Vector2 World(Vector2 pixel) => _center + Flip(pixel - Midpoint) / Scale;
    private Vector2 Screen(Vector2 world) => Midpoint + Flip(world - _center) * Scale;

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        Zoom(args.Delta.Y, args.RelativePixelPosition);
        args.Handle();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function == EngineKeyFunctions.UIClick)
        {
            _press = args.RelativePixelPosition;
            _startCenter = _center;
            _dragged = false;
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.UIRightClick)
        {
            // Select the ground even under a player, marker or its label.
            Picked?.Invoke(null, World(args.RelativePixelPosition));
            args.Handle();
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (_press is not { } press)
            return;

        var delta = args.RelativePixelPosition - press;
        if (!_dragged && delta.Length() > 4 * UIScale)
        {
            _dragged = true;
            Panned?.Invoke();
        }
        if (_dragged)
            _center = _startCenter - Flip(delta) / Scale;
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || _press == null)
            return;

        args.Handle();
        _press = null;
        var at = args.RelativePixelPosition;
        if (_dragged || !View.Contains(at))
            return;

        foreach (var (box, pin, _) in _labels)
        {
            if (!box.Contains(at))
                continue;
            Picked?.Invoke(pin.Point.Id, World(at));
            return;
        }

        int? nearest = null;
        var distance = 12 * IconScale;
        foreach (var (pin, position) in _visible)
        {
            var candidate = Vector2.Distance(position, at);
            if (candidate >= distance)
                continue;
            distance = candidate;
            nearest = pin.Point.Id;
        }
        Picked?.Invoke(nearest, World(at));
    }

    protected override void ExitedTree()
    {
        _press = null;
        _atlas?.Dispose();
        _atlas = null;
        _cached.Clear();
        base.ExitedTree();
    }

    public byte CellAt(Vector2 position)
    {
        var index = (position / ChunkSize).Floored();
        if (!Chunks.TryGetValue(index, out var cells))
            return 0;

        var local = position.Floored() - index * ChunkSize;
        return cells[local.Y * ChunkSize + local.X];
    }

    private static Color CellColor(byte cell)
    {
        var color = TerrainColor(MarchMapChunk.Terrain(cell));
        return MarchMapChunk.IsCharted(cell) ? Color.InterpolateBetween(color, Background, 0.4f) : color;
    }

    public static Color TerrainColor(MarchMapTile terrain) => terrain switch
    {
        MarchMapTile.Passage => new Color(51, 72, 90),
        MarchMapTile.Wall => new Color(152, 174, 193),
        MarchMapTile.Door => new Color(247, 179, 69),
        MarchMapTile.Window => new Color(72, 205, 231),
        MarchMapTile.Machine => new Color(181, 133, 237),
        _ => MarchMapChart.Departments.TryGetValue(terrain, out var department) ? department.Color : Background,
    };

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        handle.DrawRect(PixelSizeBox, Background);
        DrawTerrain(handle);
        DrawGrid(handle);
        DrawBearing(handle);
        DrawPins(handle);
        if (Waypoint is { } waypoint)
        {
            var at = Screen(waypoint);
            var radius = new Vector2(9 * IconScale);
            handle.DrawRect(new UIBox2(at - radius, at + radius), Color.Gold, false);
            handle.DrawCircle(at, 2 * UIScale, Color.Gold);
        }
    }

    private void DrawTerrain(DrawingHandleScreen handle)
    {
        _atlas ??= _clyde.CreateBlankTexture<Rgba32>((AtlasSize, AtlasSize));
        var min = (World(PixelSizeBox.BottomLeft) / ChunkSize).Floored();
        var max = (World(PixelSizeBox.TopRight) / ChunkSize).Floored();
        // A far view can span thousands of metres. Reduce each page to 8, 4, 2 or 1 pixels
        // per side as necessary, keeping a single bounded texture even on a long detour.
        var stride = 1;
        var span = Math.Max(max.X - min.X, max.Y - min.Y) + 1;
        while (stride < ChunkSize && (span * ChunkSize > AtlasSize * stride || Scale * stride < 0.5f))
            stride *= 2;
        if (stride != _stride)
        {
            _stride = stride;
            _cached.Clear();
        }

        // Iterate only discovered pages for sparse overviews, or probe a small local viewport.
        if ((max.X - min.X + 1) * (max.Y - min.Y + 1) > Chunks.Count)
        {
            foreach (var (index, cells) in Chunks)
            {
                if (index.X >= min.X && index.X <= max.X && index.Y >= min.Y && index.Y <= max.Y)
                    DrawChunk(handle, index, cells);
            }
            return;
        }

        for (var y = min.Y; y <= max.Y; y++)
        for (var x = min.X; x <= max.X; x++)
        {
            var index = new Vector2i(x, y);
            if (Chunks.TryGetValue(index, out var cells))
                DrawChunk(handle, index, cells);
        }
    }

    private void DrawChunk(DrawingHandleScreen handle, Vector2i index, byte[] cells)
    {
        var width = ChunkSize / _stride;
        var mask = AtlasSize / width - 1;
        var slot = new Vector2i(index.X & mask, index.Y & mask);
        var offset = slot * width;
        if (!_cached.TryGetValue(slot, out var cached) || cached != cells)
        {
            for (var row = 0; row < width; row++)
            for (var col = 0; col < width; col++)
            {
                var start = (row * ChunkSize + col) * _stride;
                _pixels[(width - 1 - row) * width + col] = Pixel(cells, start);
            }
            _atlas!.SetSubImage<Rgba32>(offset, (width, width), _pixels.AsSpan(0, width * width));
            _cached[slot] = cells;
        }
        var topLeft = Screen(new Vector2(index.X, index.Y + 1) * ChunkSize);
        handle.DrawTextureRectRegion(_atlas!, UIBox2.FromDimensions(topLeft, new Vector2(Scale * ChunkSize)),
            UIBox2.FromDimensions(offset, new Vector2(width)));
    }

    private Rgba32 Pixel(byte[] cells, int start)
    {
        if (_stride == 1)
            return new Rgba32(CellColor(cells[start]).RGBA);

        // Ignore unexplored samples so narrow branches stay visible at overview scale.
        var r = 0;
        var g = 0;
        var b = 0;
        var count = 0;
        for (var y = 0; y < _stride; y++)
        for (var x = 0; x < _stride; x++)
        {
            var cell = cells[start + y * ChunkSize + x];
            if (cell == 0)
                continue;
            var color = CellColor(cell);
            r += color.RByte;
            g += color.GByte;
            b += color.BByte;
            count++;
        }
        return count == 0 ? new Rgba32(Background.RGBA) : new Rgba32((byte) (r / count), (byte) (g / count), (byte) (b / count));
    }

    private void DrawBearing(DrawingHandleScreen handle)
    {
        if (Destination is not { } target)
            return;
        var start = Screen(Player);
        var end = Screen(target);
        var delta = end - start;
        if (delta.LengthSquared() < 1)
            return;
        handle.DrawLine(start, end, Bearing.WithAlpha(0.65f));
        if (View.Contains(end) || !View.Contains(start))
            return;

        var edge = new Vector2(9 * UIScale);
        var bounds = Vector2.Max(Midpoint - edge, Vector2.One);
        var offset = Vector2.Clamp(start - Midpoint, -bounds, bounds);
        var extent = bounds - offset * new Vector2(MathF.Sign(delta.X), MathF.Sign(delta.Y));
        var t = MathF.Min(extent.X / MathF.Abs(delta.X), extent.Y / MathF.Abs(delta.Y));
        var tip = Midpoint + offset + delta * t;
        var direction = Vector2.Normalize(delta) * 9 * UIScale;
        var side = new Vector2(-direction.Y, direction.X) * 0.6f;
        handle.DrawLine(tip, tip - direction + side, Bearing);
        handle.DrawLine(tip, tip - direction - side, Bearing);
    }

    private void DrawGrid(DrawingHandleScreen handle)
    {
        var step = Scale * (ZoomLevel switch { < 0.25f => 500, < 1 => 100, < 4 => 50, _ => 10 });
        var origin = Screen(Vector2.Zero);
        var grid = new Color(192, 220, 244, 30);
        for (var x = origin.X % step; x < PixelWidth; x += step)
            handle.DrawLine(new Vector2(x, 0), new Vector2(x, PixelHeight), grid);
        for (var y = origin.Y % step; y < PixelHeight; y += step)
            handle.DrawLine(new Vector2(0, y), new Vector2(PixelWidth, y), grid);
    }

    private void DrawPins(DrawingHandleScreen handle)
    {
        var view = (_center, Player, PixelSize, Scale, UIScale);
        var padding = new Vector2(Compact ? 2 : 4, 1) * LabelScale;
        if (_layout != view)
        {
            LayoutPins(handle, padding);
            _layout = view;
        }

        // The first pin has priority for both hit testing and drawing on top of a stack.
        for (var i = _visible.Count - 1; i >= 0; i--)
        {
            var (pin, at) = _visible[i];
            if (pin.Point.Id == Selected)
                handle.DrawCircle(at, IconScale * 13, Color.ToSrgb(Color.Gold));
            handle.DrawCircle(at, IconScale * 11, Color.ToSrgb(Tag));
            var size = handle.GetDimensions(_icons, pin.Icon, IconScale);
            handle.DrawString(_icons, at - size / 2, pin.Icon, IconScale, pin.Color);
        }

        foreach (var (box, pin, text) in _labels)
        {
            handle.DrawRect(box, Tag);
            handle.DrawString(_font, box.TopLeft + padding, text, LabelScale, pin.Color);
        }
    }

    // Reserve all icon positions first. Only the labels that fit are clickable;
    // the searchable roster still exposes every member of a crowded group.
    private void LayoutPins(DrawingHandleScreen handle, Vector2 padding)
    {
        _visible.Clear();
        _labels.Clear();
        foreach (var pin in _pins)
        {
            var at = Screen(pin.Point.Id == Self ? Player : pin.Point.Position);
            if (View.Contains(at))
                _visible.Add((pin, at));
        }

        foreach (var (pin, at) in _visible)
        {
            if (ZoomLevel < 1 && pin.Point.Id != Selected && pin.Point.Id != Self &&
                pin.Point.Kind is MarchPointKind.Explorer or MarchPointKind.Fallen)
                continue;
            if (Compact && pin.Point.Id != Selected && pin.Point.Id != Target &&
                pin.Point.Kind != MarchPointKind.Critical && (pin.Point.Id == Self || Width < 400 || ZoomLevel < 3))
                continue;
            var text = Compact ? pin.ShortLabel : pin.Label;
            var size = handle.GetDimensions(_font, text, LabelScale) + 2 * padding;
            var gap = 14 * IconScale;
            var right = at + new Vector2(gap, -size.Y / 2);
            var left = at - new Vector2(gap + size.X, size.Y / 2);
            var above = at - new Vector2(size.X / 2, gap + size.Y);
            var below = at + new Vector2(-size.X / 2, gap);
            if (!Place(right) && !Place(left) && !Place(above))
                Place(below);

            bool Place(Vector2 topLeft)
            {
                var box = UIBox2.FromDimensions(topLeft, size);
                if (!Fits(box))
                    return false;
                _labels.Add((box, pin, text));
                return true;
            }
        }
    }

    private bool Fits(UIBox2 box)
    {
        if (!View.Contains(box.TopLeft) || !View.Contains(box.BottomRight))
            return false;
        foreach (var (other, _, _) in _labels)
        {
            if (box.Intersects(other))
                return false;
        }
        var radius = new Vector2(11 * IconScale);
        foreach (var (_, at) in _visible)
        {
            if (box.Intersects(new UIBox2(at - radius, at + radius)))
                return false;
        }
        return true;
    }
}
