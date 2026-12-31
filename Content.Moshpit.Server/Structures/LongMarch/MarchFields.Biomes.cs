using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal sealed partial class MarchFields
{
    private readonly double _totalWeight;
    private readonly Dictionary<Vector2i, Site> _sites = new();
    private readonly Dictionary<Vector2i, double[]> _drift = new();
    private readonly Dictionary<Vector2i, double[]> _contours = new();
    private readonly Channel[] _channels;

    private sealed record Site(double X, double Y, MarchBiome Preset, int Theme);
    private readonly record struct Region(int PrimaryTheme, List<(Site Site, double Weight)> Parts);
    private readonly record struct Local(Region Region, double[] Values)
    {
        public double this[MarchParameter key] => Values[(int) key];
        public MarchConnection Connection => new(this[MarchParameter.MergeChance],
            this[MarchParameter.LoopChance], this[MarchParameter.WideChance], this[MarchParameter.WindowChance]);
    }

    private Site SiteAt(int i, int j)
    {
        var key = new Vector2i(i, j);
        if (_sites.TryGetValue(key, out var site))
            return site;

        var draw = SpatialRandom(_seed ^ 0x52dce729, i, j);
        var pick = draw.Next() * _totalWeight;
        var until = 0.0;
        foreach (var preset in _settings.Presets)
        {
            until += preset.Weight;
            if (until <= pick)
                continue;

            // Roll even for fixed themes so changing a theme never moves the site.
            var regional = (int) Math.Floor(draw.Next() * _layout.Rooms.Length);
            return _sites[key] = new Site(i + (draw.Next() - 0.5) * 0.68, j + (draw.Next() - 0.5) * 0.68,
                preset, preset.ThemeIndex ?? regional);
        }
        throw new InvalidOperationException("No weighted Long March biome.");
    }

    private Region RegionAt(double x, double y)
    {
        x /= _settings.RegionSize;
        y /= _settings.RegionSize;
        var band = (double) _settings.Blend / _settings.RegionSize;
        var nearest = double.PositiveInfinity;
        Site primary = default!;
        var nearby = new List<(Site Site, double Distance)>();
        // A nearest lattice point is at most 0.5 away per axis. Allow 0.34 jitter for both sites.
        var reach = 0.84 * Math.Sqrt(2) + 0.34 + band;
        for (var b = (int) Math.Ceiling(y - reach); b <= y + reach; b++)
        for (var a = (int) Math.Ceiling(x - reach); a <= x + reach; a++)
        {
            var site = SiteAt(a, b);
            var dx = x - site.X;
            var dy = y - site.Y;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance < nearest)
            {
                nearest = distance;
                primary = site;
            }
            if (band > 0 && distance < nearest + band)
                nearby.Add((site, distance));
        }

        if (band == 0)
            return new Region(primary.Theme, [(primary, 1)]);

        // Blend every close runner-up, including at a junction of three or more regions.
        var parts = new List<(Site Site, double Weight)>(nearby.Count);
        var total = 0.0;
        foreach (var (site, distance) in nearby)
        {
            var u = 1 - (distance - nearest) / band;
            if (u <= 0)
                continue;
            var weight = Smooth(u);
            parts.Add((site, weight));
            total += weight;
        }
        for (var i = 0; i < parts.Count; i++)
            parts[i] = (parts[i].Site, parts[i].Weight / total);
        return new Region(primary.Theme, parts);
    }

    // Region weights belong to the anchor, but the override roll uses the fitted lower-left corner.
    private Func<int, int, int?> ThemePicker(Region region)
    {
        return (x, y) =>
        {
            var draw = SpatialRandom(_seed ^ 0x79a585b3, x + _origin.X, y + _origin.Y);
            if (draw.Next() * 100 >= _settings.ThemeChance)
                return null;
            var pick = draw.Next();
            foreach (var (site, weight) in region.Parts)
            {
                pick -= weight;
                if (pick < 0)
                    return site.Theme;
            }
            return region.PrimaryTheme;
        };
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    private double[] Knot(Dictionary<Vector2i, double[]> cache, int seed, int i, int j)
    {
        var key = new Vector2i(i, j);
        if (cache.TryGetValue(key, out var values))
            return values;

        var draw = SpatialRandom(seed, i, j);
        values = new double[_channels.Length];
        for (var n = 0; n < values.Length; n++)
            values[n] = draw.Next() * 2 - 1;
        return cache[key] = values;
    }

    private double[] DriftKnot(int i, int j) => Knot(_drift, _seed ^ 0x318bd83d, i, j);

    // Each channel has its own smooth field. Only its sign matters, so the common
    // cubic B-spline normalization factor can be omitted.
    private void Contours(double x, double y, Span<double> signals)
    {
        var i = (int) Math.Floor(x);
        var j = (int) Math.Floor(y);
        Span<double> u = stackalloc double[4];
        Span<double> v = stackalloc double[4];
        Weights(x - i, u);
        Weights(y - j, v);
        signals.Clear();
        for (var b = 0; b < 4; b++)
        for (var a = 0; a < 4; a++)
        {
            var knot = Knot(_contours, _seed ^ 0x4af26315, i + a - 1, j + b - 1);
            var weight = u[a] * v[b];
            for (var n = 0; n < signals.Length; n++)
                signals[n] += knot[n] * weight;
        }

        static void Weights(double t, Span<double> weights)
        {
            var s = 1 - t;
            weights[0] = s * s * s;
            weights[1] = 4 - 6 * t * t + 3 * t * t * t;
            weights[2] = 4 - 6 * s * s + 3 * s * s * s;
            weights[3] = t * t * t;
        }
    }

    private Local Sample(double x, double y, bool withJumps = true)
    {
        var region = RegionAt(x, y);
        var span = Math.Max(_settings.ContourSpan, _settings.DomainSize);
        var domainX = x / span;
        var domainY = y / span;
        Span<double> signals = stackalloc double[_channels.Length];
        if (_settings.ContourSpan > 0)
            Contours(domainX, domainY, signals);
        x /= _settings.DriftSpan;
        y /= _settings.DriftSpan;
        var i = (int) Math.Floor(x);
        var j = (int) Math.Floor(y);
        var u = Smooth(x - i);
        var v = Smooth(y - j);
        var a = DriftKnot(i, j);
        var b = DriftKnot(i + 1, j);
        var c = DriftKnot(i, j + 1);
        var d = DriftKnot(i + 1, j + 1);
        var values = new double[_channels.Length];
        for (var n = 0; n < values.Length; n++)
        {
            var key = (MarchParameter) n;
            var channel = _channels[n];
            var field = channel.Field;
            var noise = ((1 - u) * a[n] + u * b[n]) * (1 - v) + ((1 - u) * c[n] + u * d[n]) * v;
            var value = noise * field.Unit * _settings.Drift / 100;
            foreach (var (site, weight) in region.Parts)
                value += weight * site.Preset.Values[key];
            value = Math.Clamp(value, field.Min, field.Max);
            if (_settings.ContourSpan > 0 && field.Jumps)
            {
                var half = (double) field.Unit * _settings.JumpSize / 200;
                value = Math.Clamp(value + (signals[n] < 0 ? -half : half), field.Min, field.Max);
            }
            else if (withJumps && field.Jumps && _settings.JumpSize > 0 &&
                DomainAt(channel, domainX, domainY) is { } domain && domain.Contains(domainX, domainY))
            {
                // Choose the sign once at the center. A drifting baseline must not flip it within the loop.
                if (domain.Step == null)
                {
                    var size = _settings.DomainSize;
                    var center = Sample(domain.X * size, domain.Y * size, false)[key];
                    var step = domain.Sign * field.Unit * _settings.JumpSize / 100;
                    domain.Step = center + step > field.Max || center + step < field.Min ? -step : step;
                }
                value = Math.Clamp(value + domain.Step.Value, field.Min, field.Max);
            }
            values[n] = value;
        }
        return new Local(region, values);
    }

    private sealed record Channel(int Seed, double X, double Y, MarchVariation Field)
    {
        public readonly Dictionary<Vector2i, Domain?> Cells = new();
    }

    // A loop's radius (<= 0.5) plus jitter (<= 0.23) keeps it inside one 1.5-wide cell.
    private Domain? DomainAt(Channel channel, double x, double y)
    {
        var i = Round((x - channel.X) / 1.5);
        var j = Round((y - channel.Y) / 1.5);
        var key = new Vector2i(i, j);
        if (channel.Cells.TryGetValue(key, out var domain))
            return domain;

        var draw = SpatialRandom(unchecked(channel.Seed + 0x51d7348d), i, j);
        if (draw.Next() * 100 >= _settings.JumpChance)
            return channel.Cells[key] = null;

        var angle = draw.Next() * Math.PI;
        var centerX = channel.X + 1.5 * i + (draw.Next() - 0.5) * 0.46;
        var centerY = channel.Y + 1.5 * j + (draw.Next() - 0.5) * 0.46;
        var radius = 0.3 + draw.Next() * 0.2;
        var aspect = 0.45 + draw.Next() * 0.55;
        var sign = draw.Next() < 0.5 ? -1.0 : 1.0;
        var rim = new double[12];
        for (var k = 0; k < rim.Length; k++)
            rim[k] = draw.Next() < 0.5 ? 0.52 : 1;
        return channel.Cells[key] = new Domain(centerX, centerY, Math.Cos(angle), Math.Sin(angle), radius,
            aspect, sign, rim);
    }

    private sealed record Domain(double X, double Y, double Cos, double Sin, double Radius,
        double Aspect, double Sign, double[] Rim)
    {
        public double? Step;

        public bool Contains(double x, double y)
        {
            var dx = x - X;
            var dy = y - Y;
            var u = dx * Cos + dy * Sin;
            var v = (dy * Cos - dx * Sin) / Aspect;
            var distance = Math.Sqrt(u * u + v * v);
            if (distance > Radius)
                return false;

            // Periodic cubic B-spline noise varies the rim of a single rotated ellipse.
            var angle = (Math.Atan2(v, u) / (2 * Math.PI) + 0.5) * Rim.Length;
            var index = (int) Math.Floor(angle);
            var t = angle - index;
            var s = 1 - t;
            var radius = s * s * s * Rim[index % Rim.Length]
                + (4 - 6 * t * t + 3 * t * t * t) * Rim[(index + 1) % Rim.Length]
                + (4 - 6 * s * s + 3 * s * s * s) * Rim[(index + 2) % Rim.Length]
                + t * t * t * Rim[(index + 3) % Rim.Length];
            return Radius * radius / 6 >= distance;
        }
    }
}
