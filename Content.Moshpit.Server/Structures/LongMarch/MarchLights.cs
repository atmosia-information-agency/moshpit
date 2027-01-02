using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal static class MarchLights
{
    // Rotating the sprite from south turns its mounting edge from north towards west.
    private static readonly Vector2i[] Backs = [Vector2i.Up, Vector2i.Left, Vector2i.Down, Vector2i.Right];
    private readonly record struct Fitting(Vector2i At, int Back, int Score, int Owner, int Area);

    internal sealed record SpawnMap(Vector2i At, int Back, HashSet<Vector2i> Approach);

    // Walk the furnished starting room, so a nearby wall behind a door or desk doesn't win.
    // Stay inside the first section, the only one guaranteed to exist when players join.
    public static SpawnMap FindSpawnMap(MarchMaps maps, Vector2i half, MarchGrowth growth,
        Func<Vector2i, bool> solid, Func<Vector2i, int, EntProtoId?> prop)
    {
        var bounds = new Box2i(-half, half);
        var queue = new Queue<(Vector2i At, int Steps)>();
        var previous = new Dictionary<Vector2i, Vector2i> { [Vector2i.Zero] = Vector2i.Zero };
        queue.Enqueue((Vector2i.Zero, 0));
        Vector2i? fallback = null;
        while (queue.TryDequeue(out var current))
        {
            for (var i = 0; i < Backs.Length; i++)
            {
                var next = current.At + Backs[i];
                if (!bounds.Contains(next) || !previous.TryAdd(next, current.At))
                    continue;
                if (solid(next))
                {
                    var approach = new HashSet<Vector2i>();
                    for (var at = current.At; at != Vector2i.Zero; at = previous[at])
                        approach.Add(at);
                    return new SpawnMap(next, i, approach);
                }
                if (!growth.Tiles.TryGetValue(next, out var owner) || owner != 1 || prop(next, owner) != null)
                    continue;
                fallback ??= next;
                if (current.Steps + 1 < maps.SpawnRange)
                    queue.Enqueue((next, current.Steps + 1));
            }
        }
        return new SpawnMap(fallback ?? Vector2i.Zero, -1, []);
    }

    public static void Place(int seed, LongMarchPreviewPrototype preset, StructurePrototype layout, MarchGrowth growth,
        Vector2i center, MarchSection section, Func<Vector2i, bool> solid, Func<Vector2i, int, EntProtoId?> prop,
        SpawnMap? spawn)
    {
        var settings = preset.Lighting;
        var hallways = preset.HallwayClosets is { Chance: > 0 } closets ? new MarchHallways(seed, closets, growth) : null;
        var half = layout.Size / 2;
        var bounds = new Box2i(center - half, center + half);
        var neighbors = bounds.Enlarged(settings.Separation);
        var scan = neighbors.Enlarged(settings.Spacing);
        var candidates = new Dictionary<(int, Vector2i), Fitting>();
        // Divide each original rectangle evenly, including negative coordinates. Visit only
        // the nearby part, even for an exceptionally long half-Cauchy corridor.
        for (var y = scan.Bottom; y <= scan.Top; y++)
        for (var x = scan.Left; x <= scan.Right; x++)
        {
            var at = new Vector2i(x, y);
            if (at == spawn?.At || !growth.Tiles.TryGetValue(at, out var owner) || owner <= 0 || growth.IsSeam(at))
                continue;
            var piece = growth.Piece(owner);
            var (left, width) = Span(x - piece.X, piece.Width, settings.Spacing);
            var (bottom, height) = Span(y - piece.Y, piece.Height, settings.Spacing);
            var key = (owner, new Vector2i(left, bottom));
            var dx = 2 * (x - piece.X - left) - width + 1;
            var dy = 2 * (y - piece.Y - bottom) - height + 1;
            var score = dx * dx + dy * dy;
            var back = -1;
            for (var i = 0; i < Backs.Length; i++)
            {
                if (at + Backs[i] == spawn?.At || !solid(at + Backs[i]))
                    continue;
                back = i;
                break;
            }
            if (back == -1)
            {
                // Keep posts inside their lighting area, away from thresholds and the spawn tile.
                if (at == Vector2i.Zero || spawn?.Approach.Contains(at) == true ||
                    Math.Abs(dx) == width - 1 || Math.Abs(dy) == height - 1)
                    continue;
                score += 2 * settings.Spacing * settings.Spacing;
            }
            else if (hallways != null && piece.Theme < 0 && !growth.IsDistrict(owner) &&
                     (preset.Maps == null || Rank(at + Backs[back]) >= preset.Maps.Chance))
            {
                // Reserve potential display faces even when the wall belongs to the next section.
                hallways.Consider(at, Backs[back], piece);
            }
            // The tube sprite sits on the wall, but the fixture occupies the tile in front.
            // It can share that tile with a worktop, never a partition or tall furniture.
            if (piece.Theme >= 0 && prop(at, owner) is { } entity)
            {
                if (back == -1 || layout.Supplies?.Worktops.Contains(entity) != true)
                    continue;
                score -= settings.Spacing * settings.Spacing / 4;
            }
            if (candidates.TryGetValue(key, out var best) && score >= best.Score)
                continue;
            if (back == -1 && !CanWalkAroundPost(at, owner))
                continue;
            candidates[key] = new Fitting(at, back, score, owner, width * height);
        }

        // Thin whole lighting areas, not individual mounting sites. An absent fitting must
        // neither reserve a surface nor crowd out a light across the section boundary.
        var installed = new List<(Fitting Light, bool Burned)>(candidates.Count);
        foreach (var light in candidates.Values)
        {
            if (light.Owner == 1)
            {
                installed.Add((light, false));
                continue;
            }

            var at = light.At;
            var outageChance = settings.OutageChance;
            var burnedChance = settings.BurnedChance;
            if (settings.Blackouts is { } blackouts)
            {
                var strength = BlackoutStrength(seed, at, blackouts);
                var density = double.Lerp(1, blackouts.FixtureChance, strength);
                if (new MarchRandom(unchecked(seed ^ at.X * 956741 ^ at.Y * 4936939 ^ 0x4eed57)).Next() >= density)
                    continue;
                outageChance = double.Lerp(outageChance, blackouts.OutageChance, strength);
                burnedChance = double.Lerp(burnedChance, blackouts.BurnedChance, strength);
            }

            // Share the circuit roll across the piece, but compare it to local conditions so
            // a very long hall can enter and leave a blackout. Individual failures stay local.
            var piece = growth.Piece(light.Owner);
            var outage = new MarchRandom(unchecked(seed ^ piece.X * 4936939 ^
                piece.Y * 122949829 ^ 0x7d9103)).Next() < outageChance;
            var burned = outage || new MarchRandom(unchecked(seed ^ at.X * 83492791 ^
                at.Y * 19349663 ^ 0x73945)).Next() < burnedChance;
            installed.Add((light, burned));
        }

        // Reserve mounting surfaces from both sides of a streaming boundary before placing maps.
        var occupied = new HashSet<Vector2i>();
        foreach (var (light, burned) in installed)
        {
            var at = light.At;
            if (hallways != null)
                occupied.Add(at);
            if (light.Back >= 0)
                occupied.Add(at + Backs[light.Back]);
            if (!bounds.Contains(at))
                continue;
            var piece = growth.Piece(light.Owner);
            if (piece.Theme < 0 && Crowded(light))
                continue;

            if (light.Back < 0)
            {
                if (!burned)
                    section.Lights.Add(at - center, (settings.Post, Angle.Zero));
                continue;
            }
            var tube = piece.Theme < 0 ? settings.Tube :
                settings.Department.GetValueOrDefault(layout.Rooms[piece.Theme].Theme, settings.Tube);
            section.Lights.Add(at - center, (burned ? settings.Burned : tube, Angle.FromDegrees(90 * light.Back)));
        }

        if (preset.Maps is { } maps && spawn != null)
        {
            if (center == Vector2i.Zero)
            {
                section.Displays.Add(spawn.At, spawn.Back < 0
                    ? (maps.Handheld, Angle.Zero)
                    : (maps.Wall, Angle.FromDegrees(90 * spawn.Back)));
            }
            foreach (var (offset, entity) in section.Plan.Fixtures)
            {
                var wall = center + offset;
                if (entity != layout.Wall || occupied.Contains(wall) || !solid(wall) || !MapSite(wall, maps))
                    continue;
                for (var i = 0; i < Backs.Length; i++)
                {
                    var face = wall - Backs[i];
                    if (!growth.Tiles.TryGetValue(face, out var owner) || owner <= 0 ||
                        growth.Piece(owner).Theme >= 0 && prop(face, owner) != null)
                        continue;
                    section.Displays.Add(offset, (maps.Wall, Angle.FromDegrees(90 * i)));
                    break;
                }
            }
        }

        hallways?.Place(center, bounds, section.Plan, occupied);

        // A solid post must not cut the last path through a furnished bay. The eight
        // surrounding tiles are inside this lighting area, so no other post can occupy them.
        bool CanWalkAroundPost(Vector2i at, int owner)
        {
            // An imported building can cut across any part of the street rectangle.
            // Never use a threshold, wall or another room as the bypass around a post.
            var furnished = growth.Piece(owner).Theme >= 0;
            if (!furnished && !growth.IsDistrict(owner))
                return true;
            // Leave all adjacent interaction tiles clear, including the space to pull out
            // a drawer. At most one blocked corner keeps all four approaches connected.
            var blocked = 0;
            for (var i = 0; i < Backs.Length; i++)
            {
                var side = at + Backs[i];
                var corner = side + Backs[(i + 1) % Backs.Length];
                if (growth.Tiles[side] != owner || growth.Tiles[corner] != owner || furnished && prop(side, owner) != null)
                    return false;
                if (furnished && prop(corner, owner) != null && ++blocked > 1)
                    return false;
            }
            return true;
        }

        // A promising wall competes with nearby walls on either side of the section edge.
        // Rank bare walls first, before lights or a blocked approach can veto a winner.
        bool MapSite(Vector2i at, MarchMaps displays)
        {
            var roll = Rank(at);
            var gap = displays.Separation;
            if (roll >= displays.Chance || spawn != null && (at == spawn.At || (at - spawn.At).LengthSquared < gap * gap))
                return false;
            for (var y = -gap + 1; y < gap; y++)
            for (var x = -gap + 1; x < gap; x++)
            {
                var other = at + new Vector2i(x, y);
                if (x * x + y * y >= gap * gap || !growth.Tiles.TryGetValue(other, out var owner) || owner != 0)
                    continue;
                var rank = Rank(other);
                if (rank < roll || rank == roll && (y < 0 || y == 0 && x < 0))
                    return false;
            }
            return true;
        }

        double Rank(Vector2i at) =>
            new MarchRandom(unchecked(seed ^ at.X * 956741 ^ at.Y * 73856093 ^ 0x126ed)).Next();

        // Short corridor fragments meet at junctions. Compare with all candidates, including
        // the next section, so the winner never depends on which direction a viewer travels.
        bool Crowded(Fitting light)
        {
            foreach (var (other, _) in installed)
            {
                if (other.Owner == light.Owner || growth.Piece(other.Owner).Theme >= 0 ||
                    other.Area < light.Area || other.Area == light.Area && other.Owner > light.Owner)
                    continue;
                var delta = other.At - light.At;
                if (delta.X * delta.X + delta.Y * delta.Y >= settings.Separation * settings.Separation)
                    continue;
                var length = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
                var visible = true;
                for (var i = 1; i < length; i++)
                {
                    var step = new Vector2i((int) Math.Round((double) delta.X * i / length),
                        (int) Math.Round((double) delta.Y * i / length));
                    if (growth.Tiles.TryGetValue(light.At + step, out var id) && id != 0)
                        continue;
                    visible = false;
                    break;
                }
                if (visible)
                    return true;
            }
            return false;
        }
    }

    // Blend four seeded world-space samples. Floor rather than truncate west and south of zero.
    private static double BlackoutStrength(int seed, Vector2i at, MarchBlackouts settings)
    {
        var x = (double) at.X / settings.Span;
        var y = (double) at.Y / settings.Span;
        var left = (int) Math.Floor(x);
        var bottom = (int) Math.Floor(y);
        var u = Smooth(x - left);
        var v = Smooth(y - bottom);
        return double.Lerp(double.Lerp(Sample(left, bottom), Sample(left + 1, bottom), u),
            double.Lerp(Sample(left, bottom + 1), Sample(left + 1, bottom + 1), u), v);

        double Sample(int i, int j) =>
            new MarchRandom(unchecked((seed ^ 0x1f731d) + i * 73856093 + j * 19349663)).Next() < settings.Chance ? 1 : 0;

        static double Smooth(double t) => t * t * (3 - 2 * t);
    }

    private static (int Start, int Length) Span(int offset, int length, int spacing)
    {
        var count = (length + spacing - 1) / spacing;
        var index = (long) offset * count / length;
        var start = (int) ((index * length + count - 1) / count);
        var end = (int) (((index + 1) * length + count - 1) / count);
        return (start, end - start);
    }
}
