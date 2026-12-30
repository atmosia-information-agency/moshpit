using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Content.Moshpit.Server.Structures;

/// <summary>Decodes a diffused noise field into a spine, branching aisles and banks of rooms.</summary>
internal static class DiffusionLayout
{
    /// <summary>One attempt. Zero is unoccupied, positive IDs are rooms, -1 is hall and -2 is doorway.</summary>
    public static int[,]? Generate(int width, int height, int target, Random random)
    {
        if (width < 13 || height < 13 || target < 1)
            return null;

        var transpose = width < height || width == height && random.Next(2) == 0;
        var w = Math.Max(width, height);
        var h = Math.Min(width, height);
        var field = Diffuse(w, h, random);
        var floor = new int[w, h];
        var bays = new List<Rect>();

        // Keep the center on the spine. Widen toward the stronger ridge only if no bay row is lost.
        var mid = h / 2;
        var top = mid;
        var bottom = mid;
        var above = new Rect(0, mid - 1, w - 1, mid - 1).Mean(field).X;
        var below = new Rect(0, mid + 1, w - 1, mid + 1).Mean(field).X;
        if (above > below && above > .1f && (mid - 3) % 4 != 3)
            top--;
        else if (below > .1f && (h - mid - 4) % 4 != 3)
            bottom++;

        new Rect(2, top, w - 3, bottom).Fill(floor, LayoutCell.Hall);
        Bank(field, floor, bays, top - 2, -1);
        Bank(field, floor, bays, bottom + 2, 1);
        if (!MergeRooms(field, floor, bays, target) || !Connect(floor, target, random))
            return null;

        if (!transpose)
            return floor;

        var result = new int[width, height];
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            result[x, y] = floor[y, x];
        return result;
    }

    // X is circulation, Y is mass, Z/W are the two room signatures. Diffuse all four at once.
    private static Vector4[,] Diffuse(int width, int height, Random random)
    {
        Vector4 Noise()
        {
            // One 31-bit draw gives four disjoint seven-bit samples in [-1, 1].
            var bits = random.Next();
            return new Vector4(bits & 127, (bits >> 8) & 127, (bits >> 16) & 127, bits >> 24) / 63.5f - Vector4.One;
        }

        var field = new Vector4[width, height];
        var next = new Vector4[width, height];
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            field[x, y] = Noise();

        const int passes = 20;
        for (var pass = passes; pass > 0; pass--)
        {
            var heat = (float) pass / passes;
            var sum = Vector4.Zero;
            var squares = Vector4.Zero;
            for (var x = 0; x < width; x++)
            for (var y = 0; y < height; y++)
            {
                var neighbors = field[Math.Max(0, x - 1), y] + field[Math.Min(width - 1, x + 1), y] +
                    field[x, Math.Max(0, y - 1)] + field[x, Math.Min(height - 1, y + 1)];
                var value = .35f * field[x, y] + (.65f / 4) * neighbors;
                if (heat > .5f)
                    value += .22f * heat * heat * Noise();
                next[x, y] = value;
                sum += value;
                squares += value * value;
            }

            // Normalize per channel, then saturate smoothly to stabilize the cooling domains.
            var mean = sum / field.Length;
            var variance = Vector4.Max(squares / field.Length - mean * mean, new Vector4(1e-8f));
            var scale = new Vector4(1.35f - .7f * heat) / Vector4.SquareRoot(variance);
            for (var x = 0; x < width; x++)
            for (var y = 0; y < height; y++)
            {
                var value = (next[x, y] - mean) * scale;
                field[x, y] = value / Vector4.SquareRoot(Vector4.One + value * value);
            }
        }
        return field;
    }

    // Inclusive bounds for both bays and the one-tile seams between them.
    private readonly record struct Rect(int Left, int Top, int Right, int Bottom)
    {
        public Vector4 Mean(Vector4[,] field)
        {
            var sum = Vector4.Zero;
            for (var x = Left; x <= Right; x++)
            for (var y = Top; y <= Bottom; y++)
                sum += field[x, y];
            return sum / ((Right - Left + 1) * (Bottom - Top + 1));
        }

        public void Fill(int[,] floor, int id)
        {
            for (var x = Left; x <= Right; x++)
            for (var y = Top; y <= Bottom; y++)
                floor[x, y] = id;
        }

        public Rect? Seam(Rect other)
        {
            var left = Math.Max(Left, other.Left);
            var right = Math.Min(Right, other.Right);
            var top = Math.Max(Top, other.Top);
            var bottom = Math.Min(Bottom, other.Bottom);
            if (left == right + 2 && bottom - top >= 2)
                return new Rect(left - 1, top, left - 1, bottom);
            if (top == bottom + 2 && right - left >= 2)
                return new Rect(left, top - 1, right, top - 1);
            return null;
        }
    }

    // Reserve a shared wall per seam, then give spare tiles to peaks in the mass profile.
    private static int[] Sizes(int length, int count, Vector4[] profile, int samples)
    {
        var sizes = new int[count];
        var weights = new float[count];
        for (var i = 0; i < count; i++)
        {
            sizes[i] = 3;
            var start = i * profile.Length / count;
            var end = (i + 1) * profile.Length / count;
            for (var j = start; j < end; j++)
                weights[i] += profile[j].Y;
            weights[i] /= (end - start) * samples;
        }
        for (var spare = length - 4 * count + 1; spare > 0; spare--)
        {
            var best = 0;
            for (var i = 1; i < count; i++)
                if (weights[i] > weights[best])
                    best = i;
            sizes[best]++;
            weights[best] -= .65f;
        }
        return sizes;
    }

    private static void Bank(Vector4[,] field, int[,] floor, List<Rect> bays, int y, int step)
    {
        var width = field.GetLength(0) - 4;
        var depth = step < 0 ? y - 1 : field.GetLength(1) - 2 - y;
        var across = new Vector4[width];
        var outward = new Vector4[depth];
        for (var i = 0; i < width; i++)
        for (var j = 0; j < depth; j++)
        {
            var value = field[i + 2, y + j * step];
            across[i] += value;
            outward[j] += value;
        }

        var rows = (depth + 1) / 4;
        var cols = (width + 2) / 5;
        var branches = Math.Min(rows - 1, cols / 3);
        while (4 * cols - 1 + 2 * branches > width)
        {
            cols--;
            branches = Math.Min(branches, cols / 3);
        }
        var widths = Sizes(width - 2 * branches, cols, across, depth);
        var heights = Sizes(depth, rows, outward, width);

        var aisles = Aisles(widths, branches, across, depth);

        var x = 2;
        var previous = 0;
        for (var col = 0; col < cols; col++)
        {
            if (aisles[col])
                x += 2;
            var used = 0;
            for (var row = 0; row < rows; row++)
            {
                var start = row == 0 ? 0 : used + 1;
                var length = heights[row];
                var first = y + start * step;
                Rect Bay(int size)
                {
                    var last = first + (size - 1) * step;
                    return new Rect(x, Math.Min(first, last), x + widths[col] - 1, Math.Max(first, last));
                }

                // Peel light outer bays or grow into the spare border, never below 3x3.
                if (row == rows - 1)
                {
                    var mass = Bay(length).Mean(field).Y;
                    var corner = col == 0 || col == cols - 1;
                    if (rows > 1 && mass < (corner ? -.45f : -.85f))
                        break;
                    if (length > 3 && mass < -.15f)
                        length--;
                    else if (mass > .38f)
                        length++;
                }
                bays.Add(Bay(length));
                used = start + length;
            }

            // Start at the spine wall and stop at the farther of the two flanking stacks.
            if (aisles[col])
            {
                for (var i = -1; i < Math.Max(previous, used); i++)
                    floor[x - 2, y + i * step] = LayoutCell.Hall;
            }
            previous = used;
            x += widths[col] + 1;
        }
    }

    // Snap the strongest circulation ridge in each sector to a seam, penalizing adjacent aisles.
    private static bool[] Aisles(int[] widths, int branches, Vector4[] across, int depth)
    {
        var aisles = new bool[widths.Length];
        var seam = 1;
        var offset = widths[0] + 1;
        for (var sector = 1; sector <= branches; sector++)
        {
            var best = seam;
            var peak = float.NegativeInfinity;
            for (; seam <= sector * (widths.Length - 1) / branches; seam++)
            {
                var strength = across[offset].X / depth - (aisles[seam - 1] ? .5f : 0);
                if (strength > peak)
                {
                    peak = strength;
                    best = seam;
                }
                offset += widths[seam] + 1;
            }
            aisles[best] = true;
            offset += 2;
        }
        return aisles;
    }

    private static bool MergeRooms(Vector4[,] field, int[,] floor, List<Rect> bays, int target)
    {
        if (bays.Count < target)
            return false;

        var signatures = new Vector2[bays.Count];
        var edges = new List<(int A, int B, Rect Seam, float Distance)>();
        for (var i = 0; i < bays.Count; i++)
        {
            var mean = bays[i].Mean(field);
            signatures[i] = new Vector2(mean.Z, mean.W);
            for (var j = 0; j < i; j++)
                if (bays[i].Seam(bays[j]) is { } seam)
                    edges.Add((i, j, seam, Vector2.Distance(signatures[i], signatures[j])));
        }

        // Prefer similar signatures but penalize making a single oversized room.
        var labels = Enumerable.Range(0, bays.Count).ToArray();
        var sizes = Enumerable.Repeat(1, bays.Count).ToArray();
        for (var count = bays.Count; count > target; count--)
        {
            var best = float.PositiveInfinity;
            var keep = -1;
            var drop = -1;
            foreach (var edge in edges)
            {
                var a = labels[edge.A];
                var b = labels[edge.B];
                var cost = edge.Distance + .45f * (sizes[a] + sizes[b]);
                if (a == b || cost >= best)
                    continue;
                best = cost;
                keep = a;
                drop = b;
            }
            if (keep < 0)
                return false;
            labels.AsSpan().Replace(drop, keep);
            sizes[keep] += sizes[drop];
        }

        var ids = new int[bays.Count];
        var next = 0;
        for (var i = 0; i < bays.Count; i++)
        {
            var label = labels[i];
            if (ids[label] == 0)
                ids[label] = ++next;
            bays[i].Fill(floor, ids[label]);
        }
        foreach (var edge in edges)
            if (labels[edge.A] == labels[edge.B])
                edge.Seam.Fill(floor, ids[labels[edge.A]]);
        return true;
    }

    private static bool Connect(int[,] floor, int target, Random random)
    {
        var doors = new List<(bool BetweenRooms, int Order, int X, int Y, int A, int B)>();
        for (var x = 1; x < floor.GetLength(0) - 1; x++)
        for (var y = 1; y < floor.GetLength(1) - 1; y++)
        {
            if (floor[x, y] != 0)
                continue;
            var a = floor[x - 1, y];
            var b = floor[x + 1, y];
            var up = floor[x, y - 1];
            var down = floor[x, y + 1];
            if (a > 0 && a == b && a == up && a == down)
            {
                // Clear the last post where four merged bays meet.
                floor[x, y] = a;
                continue;
            }
            if (a == 0 && b == 0)
                (a, b) = (up, down);
            else if (up != 0 || down != 0)
                continue;
            if (a != 0 && b != 0 && a != b)
                doors.Add((a > 0 && b > 0, random.Next(), x, y, Math.Max(0, a), Math.Max(0, b)));
        }

        // Hall is component zero. Join it to all front rooms first, then connect rear suites.
        doors.Sort();
        var groups = Enumerable.Range(0, target + 1).ToArray();
        var remaining = target;
        foreach (var door in doors)
        {
            var a = groups[door.A];
            var b = groups[door.B];
            if (a == b)
                continue;
            floor[door.X, door.Y] = LayoutCell.Door;
            groups.AsSpan().Replace(b, a);
            if (--remaining == 0)
                return true;
        }
        return false;
    }
}
