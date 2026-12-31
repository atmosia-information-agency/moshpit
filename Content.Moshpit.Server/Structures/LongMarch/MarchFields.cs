using System;
using System.Collections.Generic;
using System.IO;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>Room Lab's continuous diffusion. Only the hall decision consumes a growth draw.</summary>
internal sealed partial class MarchFields
{
    private readonly int _seed;
    private readonly MarchArchitecture _settings;
    private readonly StructurePrototype _layout;
    private readonly Vector2i _origin;
    private readonly Local? _survey;
    private readonly Dictionary<Vector2i, double[]> _noise = new();
    private readonly Dictionary<Vector2i, double[]> _rows = new();
    private readonly Dictionary<Vector2i, double[]> _knots = new();

    public MarchFields(int seed, MarchArchitecture settings, StructurePrototype layout, Vector2i? survey = null)
    {
        _seed = seed;
        _settings = settings;
        _layout = layout;
        if (layout.MinRoom is <= 0 or > MarchArchitecture.MaxSpan || layout.Rooms.Length == 0)
            throw new InvalidDataException($"Invalid Long March room minimum or empty deck in {layout.ID}.");
        foreach (var preset in settings.Presets)
        {
            if (preset.ThemeIndex >= layout.Rooms.Length)
                throw new InvalidDataException($"Long March theme index {preset.ThemeIndex} is outside the deck in {layout.ID}.");
            _totalWeight += preset.Weight;
        }

        var keys = Enum.GetValues<MarchParameter>();
        _channels = new Channel[keys.Length];
        for (var n = 0; n < keys.Length; n++)
        {
            var channelSeed = seed ^ unchecked((int) ((n + 1) * 0x9e3779b1));
            var draw = new MarchRandom(channelSeed);
            _channels[n] = new Channel(channelSeed, draw.Next() * 1.5, draw.Next() * 1.5, settings.Fields[keys[n]]);
        }
        if (survey is { } origin)
        {
            _origin = origin;
            _survey = Sample(origin.X, origin.Y);
        }
    }

    public double HallChance(Vector2i at) => Sample(at.X, at.Y)[MarchParameter.HallChance];

    public MarchBiome Biome(Vector2i at)
    {
        var parts = RegionAt(at.X, at.Y).Parts;
        var primary = parts[0];
        foreach (var part in parts)
        {
            if (part.Weight > primary.Weight)
                primary = part;
        }
        return primary.Site.Preset;
    }

    public MarchProposal Initial()
    {
        var field = Diffusion(0, 0);
        var local = Sample(0, 0);
        var scale = local[MarchParameter.RoomScale];
        return new MarchProposal(false, RoomSpan(field.Width, scale), RoomSpan(field.Height, scale), 0,
            local.Connection, ThemePicker(local.Region));
    }

    public MarchProposal Propose(int x, int y, int dir, MarchPiece parent, MarchRandom random)
    {
        // A station map holds the regional mixture, drift and enclosed jumps fixed. The
        // continuous noise that shapes each proposal still uses the original world coordinates.
        var local = _survey ?? Sample(x, y);
        var field = Diffusion(x + _origin.X, y + _origin.Y);
        var normalX = dir is 0 or 2;
        var parentHall = parent.Theme == -1;
        var end = parentHall && normalX == (parent.Width > parent.Height);
        var rate = local[MarchParameter.HallChance] / 100;
        var bias = (field.Circulation - 0.5) * _settings.CirculationBias;
        if (parentHall)
            bias += end ? _settings.EndBias : _settings.FlankBias;
        var roll = random.Next();
        var hall = roll < rate + bias * rate * (1 - rate);
        var horizontal = parentHall ? normalX : field.Axis > 0.5;
        if (hall)
        {
            var preference = local[MarchParameter.Bias];
            if (SpatialRandom(_seed ^ 0x7f4a7c15, x + _origin.X, y + _origin.Y).Next() * 100 < Math.Abs(preference))
                horizontal = preference > 0;

            // Strong regional alignment can turn every side branch into another parallel hall.
            // Cap that case only. End extensions and perpendicular branches keep their full odds.
            if (parentHall && parent.Width != parent.Height && !end && horizontal != normalX)
                hall = roll * 100 < _settings.ParallelHallCap;
        }

        int across;
        int depth;
        if (hall)
        {
            var limit = Round(local[MarchParameter.HallWidth]);
            var lanes = end && horizontal == normalX
                ? Math.Min(Math.Min(parent.Width, parent.Height), limit)
                : 1 + (int) Math.Floor(field.Breadth * limit);
            var length = Span(field.Run, _settings.MinHall, local[MarchParameter.HallLength] - _settings.MinHall);
            (across, depth) = horizontal == normalX ? (lanes, length) : (length, lanes);
        }
        else
        {
            var scale = local[MarchParameter.RoomScale];
            across = RoomSpan(normalX ? field.Height : field.Width, scale);
            depth = RoomSpan(normalX ? field.Width : field.Height, scale);
        }

        // Count along the parent wall in the direction a positive fit offset would move the bay.
        var along = normalX ? parent.Height : parent.Width;
        var offset = dir switch
        {
            0 => y - parent.Y,
            1 => parent.X + along - 1 - x,
            2 => parent.Y + along - 1 - y,
            3 => x - parent.X,
            _ => throw new ArgumentOutOfRangeException(nameof(dir)),
        };
        if (!hall && !parentHall && Math.Abs(along - across) <= 1)
            across = along;
        var start = -(offset % (across + 1));
        return new MarchProposal(hall, across, depth, start, local.Connection, hall ? null : ThemePicker(local.Region));
    }

    // Nearby parallel dividers share a crossing along their length. Jitter it inside each
    // band so crossing several halls is easy without repeating one line across the map.
    public bool Crossing(Vector2i cell, bool horizontal)
    {
        var spacing = _settings.CrossingSpacing;
        if (spacing == 0)
            return false;
        var world = cell + _origin;
        var x = (int) Math.Floor((double) world.X / spacing);
        var y = (int) Math.Floor((double) world.Y / spacing);
        var along = horizontal ? world.X - x * spacing : world.Y - y * spacing;
        var margin = Math.Max(1, spacing / 4);
        var roll = SpatialRandom(_seed ^ (horizontal ? 0x375abe6 : 0x7ab31), x, y).Next();
        return along == margin + (int) (roll * (spacing - 2 * margin));
    }

    private int RoomSpan(double quantile, double scale)
    {
        return Span(quantile, _layout.MinRoom, _settings.RoomSpread * (scale / 100));
    }

    private static int Span(double quantile, int minimum, double spread)
    {
        var tail = Math.Tan(quantile * Math.PI / 2);
        return minimum + Round(Math.Min(MarchArchitecture.MaxSpan - minimum, spread * tail));
    }

    private static int Round(double value) => (int) Math.Floor(value + 0.5);

    private static MarchRandom SpatialRandom(int seed, int x, int y)
    {
        return new MarchRandom(unchecked(seed + x * 73856093 + y * 19349663));
    }

    private double[] Source(int x, int y)
    {
        var key = new Vector2i(x, y);
        if (_noise.TryGetValue(key, out var values))
            return values;

        var draw = SpatialRandom(_seed, x, y);
        values = new double[6];
        for (var k = 0; k < values.Length; k += 2)
        {
            var angle = 2 * Math.PI * draw.Next();
            var radius = Math.Sqrt(-2 * Math.Log(1 - draw.Next()));
            values[k] = Math.Cos(angle) * radius;
            values[k + 1] = Math.Sin(angle) * radius;
        }
        return _noise[key] = values;
    }

    private double[] Knot(int x, int y, bool horizontal = false)
    {
        var key = new Vector2i(x, y);
        var cache = horizontal ? _rows : _knots;
        if (cache.TryGetValue(key, out var values))
            return values;

        // Three [1/4, 1/2, 1/4] passes per axis. The sum of squared weights is 924.
        ReadOnlySpan<int> weights = [1, 6, 15, 20, 15, 6, 1];
        values = new double[6];
        for (var i = -3; i <= 3; i++)
        {
            var source = horizontal ? Source(x + i, y) : Knot(x, y + i, true);
            var weight = weights[i + 3] / Math.Sqrt(924);
            for (var k = 0; k < values.Length; k++)
                values[k] += weight * source[k];
        }
        return cache[key] = values;
    }

    private (double Width, double Height, double Axis, double Run, double Breadth, double Circulation) Diffusion(
        double x, double y)
    {
        x /= _settings.Coherence;
        y /= _settings.Coherence;
        var i = (int) Math.Floor(x);
        var j = (int) Math.Floor(y);
        var u = x - i;
        var v = y - j;
        var a = Knot(i, j);
        var b = Knot(i + 1, j);
        var c = Knot(i, j + 1);
        var d = Knot(i + 1, j + 1);

        // Adjacent knots have correlation 6/7. Restore unit variance before the normal CDF approximation.
        var sigma = Math.Sqrt((1 - 2 * u * (1 - u) / 7) * (1 - 2 * v * (1 - v) / 7));
        double Quantile(int k)
        {
            var z = ((a[k] * (1 - u) + b[k] * u) * (1 - v) + (c[k] * (1 - u) + d[k] * u) * v) / sigma;
            return Math.Min(1 - Math.ScaleB(1, -52), 0.5 + 0.5 * Math.Tanh(0.79788456 * (z + 0.044715 * z * z * z)));
        }

        return (Quantile(0), Quantile(1), Quantile(2), Quantile(3), Quantile(4), Quantile(5));
    }
}
