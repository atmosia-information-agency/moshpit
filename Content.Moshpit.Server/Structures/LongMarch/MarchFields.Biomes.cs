using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal readonly record struct MarchLocal(MarchStyle Style, int MinRoom, MarchConnection Connection,
    Func<int, int, int?> PickTheme, double[] Values)
{
    public double this[MarchParameter key] => (int) key < Values.Length ? Values[(int) key] : 0;
    public double Reach => Values.Length > (int) MarchParameter.Reach ? this[MarchParameter.Reach] : 1;
    public double Density => Values.Length > (int) MarchParameter.Density ? this[MarchParameter.Density] : 1;
    public double Doors => this[MarchParameter.Doors];
}

internal sealed partial class MarchFields
{
    private readonly double _totalWeight;
    private readonly Dictionary<Vector2i, Site> _sites = new();
    private readonly Dictionary<Vector2i, double[]> _drift = new();
    private readonly Dictionary<Vector2i, double[]> _contours = new();
    private readonly Channel[] _channels;
    private readonly Dictionary<Vector2i, Patch> _patches = new();
    private readonly List<(Site Site, double Distance)> _nearby = new();

    private sealed record Site(double X, double Y, MarchBiome Preset, int Theme, MarchStyle Style)
    {
        public Region? Interior;
    }

    private readonly record struct Region(MarchStyle Style, List<(Site Site, double Weight)> Parts,
        Func<int, int, int?> PickTheme);

    private MarchStyle PickStyle(MarchBiome preset, MarchRandom draw)
    {
        if (_settings.Mix is not { } mix)
            return MarchStyle.Continuous;
        if (mix.Style is { } fixedStyle)
            return fixedStyle;

        // The original biome weight total belongs to continuous growth. Scale the other styles
        // by circulation, so deep banks of departments are less likely to be split by streets.
        var circulation = preset.Values[MarchParameter.HallChance] / 100.0;
        var total = _totalWeight;
        var styles = Enum.GetValues<MarchStyle>();
        foreach (var style in styles)
            total += circulation * mix.StyleWeights.GetValueOrDefault(style);
        var pick = draw.Next() * total;
        var until = _totalWeight;
        foreach (var style in styles)
        {
            until += circulation * mix.StyleWeights.GetValueOrDefault(style);
            if (pick < until)
                return style;
        }
        throw new InvalidOperationException("No weighted Long March style.");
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
                preset, preset.ThemeIndex ?? regional, PickStyle(preset, draw));
        }
        throw new InvalidOperationException("No weighted Long March biome.");
    }

    private Region RegionAt(double x, double y)
    {
        x /= _settings.RegionSize;
        y /= _settings.RegionSize;
        var band = (double) _settings.Blend / _settings.RegionSize;
        var nearest = double.PositiveInfinity;
        var second = double.PositiveInfinity;
        Site primary = default!;
        _nearby.Clear();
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
                second = nearest;
                nearest = distance;
                primary = site;
            }
            else if (distance < second)
            {
                second = distance;
            }
            if (band > 0 && distance < nearest + band)
                _nearby.Add((site, distance));
        }

        // Most samples have no competing site. They can share both the weights and the theme picker.
        if (second >= nearest + band)
            return primary.Interior ??= MakeRegion(primary, [(primary, 1)]);

        // Blend every close runner-up, including at a junction of three or more regions.
        var parts = new List<(Site Site, double Weight)>(_nearby.Count);
        var total = 0.0;
        foreach (var (site, distance) in _nearby)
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
        return MakeRegion(primary, parts);
    }

    // Region weights belong to the anchor, but the override roll uses the fitted lower-left corner.
    private Region MakeRegion(Site primary, List<(Site Site, double Weight)> parts)
    {
        return new Region(primary.Style, parts, PickTheme);

        int? PickTheme(int x, int y)
        {
            var draw = SpatialRandom(_seed ^ 0x79a585b3, x, y);
            if (draw.Next() * 100 >= _settings.ThemeChance)
                return null;
            var pick = draw.Next();
            foreach (var (site, weight) in parts)
            {
                pick -= weight;
                if (pick < 0)
                    return site.Theme;
            }
            return primary.Theme;
        }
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

    // Each channel has its own smooth field. Its sign determines which half-step applies.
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
            var weight = u[a] * v[b] / 36;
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

    private MarchLocal Sample(double x, double y, bool withJumps = true)
    {
        var region = RegionAt(x, y);
        var mix = _settings.Mix;
        var jumps = withJumps && _settings.JumpSize > 0;
        var span = Math.Max(_settings.PatchSpan, Math.Max(_settings.ContourSpan, _settings.DomainSize));
        var domainX = x / span;
        var domainY = y / span;
        Span<double> signals = stackalloc double[_channels.Length];
        if (jumps && _settings.ContourSpan > 0)
            Contours(domainX, domainY, signals);
        var patch = jumps && _settings.PatchSpan > 0 ? PatchAt(domainX, domainY) : null;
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
            var value = Baseline(region, key, field, noise);
            if (jumps && _settings.ContourSpan > 0 && field.Jumps)
            {
                var half = field.Unit * _settings.JumpSize / 200;
                value = Shift(key, value, signals[n] < 0 ? -half : half);
            }
            else if (jumps && (_settings.DomainSize > 0 && field.Jumps || patch?.Channel == n))
            {
                Area? area = patch;
                if (area == null && DomainAt(channel, domainX, domainY) is { } domain && domain.Contains(domainX, domainY))
                    area = domain;
                if (area != null)
                    value = Shift(key, value, Step(area, key, field, span));
            }
            values[n] = Limit(key, value, field);
        }

        var min = _layout.MinRoom;
        var spacing = _settings.CrossingSpacing;
        var open = 0.0;
        if (mix != null)
        {
            min = (int) values[(int) MarchParameter.MinRoom];
            spacing = (int) values[(int) MarchParameter.CrossingSpacing];
            open = values[(int) MarchParameter.OpenHalls];
            if (open > mix.Threshold / 100.0)
            {
                // Broad adjacent halls are needed for removal to produce a genuinely open area.
                ref var chance = ref values[(int) MarchParameter.HallChance];
                ref var width = ref values[(int) MarchParameter.HallWidth];
                chance += Math.Max(0, 100 - chance) * open;
                width += Math.Max(0, _channels[(int) MarchParameter.HallWidth].Field.Max - width) * open;
            }
        }
        var connection = new MarchConnection(values[(int) MarchParameter.MergeChance],
            values[(int) MarchParameter.LoopChance], values[(int) MarchParameter.WideChance],
            values[(int) MarchParameter.WindowChance], region.Style == MarchStyle.Walled ? 0 : open, spacing);
        return new MarchLocal(region.Style, min, connection, region.PickTheme, values);
    }

    private double Baseline(Region region, MarchParameter key, MarchVariation field, double noise)
    {
        if (key < MarchParameter.Reach)
        {
            var value = noise * field.Unit * _settings.Drift / 100;
            foreach (var (site, weight) in region.Parts)
                value += weight * site.Preset.Values[key];
            // Legacy diffusion saturates before adding jumps. Mixed sites retain overshoot.
            return _settings.Mix == null ? Math.Clamp(value, field.Min, field.Max) : value;
        }

        var mix = _settings.Mix!;
        var strength = mix.GeneralDrift ? _settings.Drift / 100.0 : 0;
        var offset = noise * strength;
        return key switch
        {
            MarchParameter.Reach or MarchParameter.Density => Math.Pow(2, offset),
            MarchParameter.CrossingSpacing => _settings.CrossingSpacing * Math.Pow(2, 2 * offset),
            MarchParameter.MinRoom => _layout.MinRoom + offset * 2,
            MarchParameter.ContinueHall or MarchParameter.BranchHall or MarchParameter.Doors => offset * 2,
            _ => Math.Sign(noise) * Math.Max(0, Math.Abs(noise) - mix.Threshold / 100.0) * strength * 5,
        };
    }

    private static double Shift(MarchParameter key, double value, double step)
    {
        return key is MarchParameter.Reach or MarchParameter.Density or MarchParameter.CrossingSpacing
            ? value * Math.Pow(2, step)
            : value + step;
    }

    private double Limit(MarchParameter key, double value, MarchVariation field)
    {
        if (key == MarchParameter.MinRoom)
            value = Round(Math.Clamp(value, 1, MarchArchitecture.MaxSpan));
        if (key == MarchParameter.CrossingSpacing && value != 0)
            value = Round(Math.Clamp(value, 3, MarchArchitecture.MaxSpan));
        if (key == MarchParameter.OpenHalls)
        {
            // Keep the extremes without removing dividers across an entire district.
            var open = Math.Clamp(value, field.Min, field.Max);
            return open * open * open;
        }
        return _settings.Mix?.Extrapolate == true
            ? value
            : Math.Clamp(value, field.Min, field.Max);
    }

    private abstract record Area(double X, double Y, double Sign)
    {
        public double? Step;
    }

    private double Step(Area area, MarchParameter key, MarchVariation field, int span)
    {
        // Choose the sign once at the center. A drifting baseline must not flip it within the loop.
        if (area.Step is { } cached)
            return cached;
        var step = area.Sign * field.Unit * _settings.JumpSize / 100;
        if (_settings.Mix?.Extrapolate != true)
        {
            var center = Sample(area.X * span, area.Y * span, false)[key];
            var shifted = Shift(key, center, step);
            if (shifted > field.Max || shifted < field.Min)
                step = -step;
        }
        area.Step = step;
        return step;
    }

    private sealed record Patch(double Roll, double X, double Y, double Radius, int Channel, double Sign)
        : Area(X, Y, Sign);

    private Patch? PatchAt(double x, double y)
    {
        if (_settings.JumpChance == 0)
            return null;
        var i = (int) Math.Floor(x);
        var j = (int) Math.Floor(y);
        for (var b = j - 1; b <= j + 1; b++)
        for (var a = i - 1; a <= i + 1; a++)
        {
            var key = new Vector2i(a, b);
            if (!_patches.TryGetValue(key, out var patch))
            {
                var draw = SpatialRandom(_seed ^ 0x26a13d47, a, b);
                _patches[key] = patch = new Patch(draw.Next() * 100, a + draw.Next(), b + draw.Next(),
                    0.23 + draw.Next() * 0.38, (int) (draw.Next() * _channels.Length), draw.Next() < 0.5 ? -1 : 1);
            }
            var dx = patch.X - x;
            var dy = patch.Y - y;
            if (patch.Roll < _settings.JumpChance && dx * dx + dy * dy < patch.Radius * patch.Radius)
                return patch;
        }
        return null;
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
        double Aspect, double Sign, double[] Rim) : Area(X, Y, Sign)
    {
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
