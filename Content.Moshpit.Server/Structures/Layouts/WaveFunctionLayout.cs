using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

internal static class WaveFunctionLayout
{
    private const int Attempts = 128;
    private static readonly Vector2i[] Steps = [Vector2i.Down, Vector2i.Right, Vector2i.Up, Vector2i.Left];

    // A tile encodes four passage sockets and a hall flag. A domain has one bit per possible tile.
    private const int HallFlag = 16;
    private const uint Vacant = 1u;
    private static readonly uint Rooms;
    private static readonly uint Halls;
    private static readonly uint[] Open = new uint[4];

    static WaveFunctionLayout()
    {
        for (var tile = 1; tile < 32; tile++)
        {
            var bit = 1u << tile;
            if (tile < HallFlag)
                Rooms |= bit;
            else if (BitOperations.PopCount((uint) (tile & 15)) >= 2)
                Halls |= bit;
            else
                continue;

            for (var d = 0; d < 4; d++)
            {
                if ((tile & (1 << d)) != 0)
                    Open[d] |= bit;
            }
        }
    }

    /// <summary>Returns [x, y] room IDs, with 0 for space, -1 for halls and -2 for doorways.</summary>
    public static int[,]? Generate(int width, int height, int target, Random random)
    {
        if (width < 13 || height < 13 || target < 1)
            return null;

        // Aim for six tiles per bay, with at least three bays along either axis.
        var cols = Math.Max(3, (width + 2) / 6);
        var rows = Math.Max(3, (height + 2) / 6);
        var xs = new int[cols + 1];
        var ys = new int[rows + 1];
        if (!Bands(width, xs, random, out var cx) || !Bands(height, ys, random, out var cy))
            return null;

        var hallWeight = cols switch { 3 => 0.05, 4 => 0.21, _ => 0.32 };
        Span<double> weights = stackalloc double[32];
        for (var tile = 1; tile < weights.Length; tile++)
        {
            var degree = BitOperations.PopCount((uint) (tile & 15));
            weights[tile] = Math.Pow(0.66, degree);
            if (tile >= HallFlag)
                weights[tile] *= hallWeight * (degree >= 3 ? 2 : 0.55);
        }

        var domains = new uint[cols, rows];
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (!Collapse(domains, new Vector2i(cx, cy), weights, random))
                continue;

            var rooms = 0;
            foreach (var domain in domains)
            {
                if ((domain & Rooms) != 0)
                    rooms++;
            }
            if (Math.Abs(rooms - target) <= target / 4 && HallsConnect(domains))
                return Draw(domains, xs, ys, random);
        }
        return null;
    }

    // Adjacent bays share a wall. Leave at least three floor tiles between walls and keep the center clear.
    private static bool Bands(int length, int[] edges, Random random, out int core)
    {
        Span<int> available = stackalloc int[edges.Length - 1];
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var count = available.Length;
            for (var i = 0; i < count; i++)
            {
                edges[i + 1] = 4;
                available[i] = i + 1;
            }
            for (var extra = length - 1 - 4 * count; extra > 0; extra--)
            {
                var index = random.Next(count);
                if (++edges[available[index]] == 9)
                    available[index] = available[--count];
            }
            for (var i = 1; i < edges.Length; i++)
                edges[i] += edges[i - 1];

            for (core = 0; core < edges.Length - 1; core++)
            {
                if (edges[core] < length / 2 && length / 2 < edges[core + 1])
                    return true;
            }
        }
        core = -1;
        return false;
    }

    private static bool Inside(uint[,] domains, Vector2i bay) =>
        bay.X >= 0 && bay.Y >= 0 && bay.X < domains.GetLength(0) && bay.Y < domains.GetLength(1);

    private static bool Collapse(uint[,] domains, Vector2i core, ReadOnlySpan<double> weights, Random random)
    {
        var cols = domains.GetLength(0);
        var rows = domains.GetLength(1);
        var queue = new Queue<Vector2i>(domains.Length);
        for (var y = 0; y < rows; y++)
        for (var x = 0; x < cols; x++)
        {
            var bay = new Vector2i(x, y);
            var allowed = Rooms | Halls;
            uint inward = 0;
            for (var d = 0; d < 4; d++)
            {
                var step = Steps[d];
                if (!Inside(domains, bay + step))
                    allowed &= ~Open[d];
                if (step.X * (core.X - x) + step.Y * (core.Y - y) > 0)
                    inward |= Open[d];
            }
            // Every occupied non-core bay must open one step closer to the core in Manhattan distance.
            domains[x, y] = bay == core ? allowed & Rooms : Vacant | (allowed & inward);
            queue.Enqueue(bay);
        }

        Span<Vector2i> ties = stackalloc Vector2i[domains.Length];
        while (Propagate(domains, queue))
        {
            var smallest = int.MaxValue;
            var count = 0;
            for (var y = 0; y < rows; y++)
            for (var x = 0; x < cols; x++)
            {
                var size = BitOperations.PopCount(domains[x, y]);
                if (size <= 1 || size > smallest)
                    continue;
                if (size < smallest)
                {
                    smallest = size;
                    count = 0;
                }
                ties[count++] = new Vector2i(x, y);
            }
            if (count == 0)
                return true;

            var pick = ties[random.Next(count)];
            var border = (pick.X == 0 || pick.X == cols - 1 ? 1 : 0) +
                         (pick.Y == 0 || pick.Y == rows - 1 ? 1 : 0);
            var vacancy = border switch { 0 => 0.25, 1 => 0.53, _ => 0.78 };
            vacancy += cols switch { 3 => 0.06, 4 => -0.11, _ => 0 };
            domains[pick.X, pick.Y] = Choose(domains[pick.X, pick.Y], vacancy, weights, random);
            queue.Enqueue(pick);
        }
        return false;
    }

    private static bool Propagate(uint[,] domains, Queue<Vector2i> queue)
    {
        while (queue.TryDequeue(out var bay))
        {
            var options = domains[bay.X, bay.Y];
            for (var d = 0; d < 4; d++)
            {
                // A forced socket (open or closed) constrains the facing socket across the shared wall.
                var open = options & Open[d];
                if (open != 0 && open != options)
                    continue;
                var other = bay + Steps[d];
                if (!Inside(domains, other))
                    continue;

                ref var neighbor = ref domains[other.X, other.Y];
                var before = neighbor;
                neighbor &= open == 0 ? ~Open[d ^ 2] : Open[d ^ 2];
                if (neighbor == 0)
                    return false;
                if (neighbor != before)
                    queue.Enqueue(other);
            }
        }
        return true;
    }

    private static uint Choose(uint domain, double vacancy, ReadOnlySpan<double> weights, Random random)
    {
        if ((domain & Vacant) != 0 && random.NextDouble() < vacancy)
            return Vacant;

        domain &= ~Vacant;
        var total = 0.0;
        for (var bits = domain; bits != 0; bits &= bits - 1)
            total += weights[BitOperations.TrailingZeroCount(bits)];

        var roll = random.NextDouble() * total;
        while (!BitOperations.IsPow2(domain))
        {
            var tile = BitOperations.TrailingZeroCount(domain);
            roll -= weights[tile];
            if (roll < 0)
                return 1u << tile;
            domain &= domain - 1;
        }
        return domain;
    }

    // A hall can have two sockets per bay but still form a loop with only one door to a room.
    private static bool HallsConnect(uint[,] domains)
    {
        var seen = new bool[domains.GetLength(0), domains.GetLength(1)];
        for (var x = 0; x < domains.GetLength(0); x++)
        for (var y = 0; y < domains.GetLength(1); y++)
        {
            if ((domains[x, y] & Halls) != 0 && !seen[x, y] && CountDoors(x, y) < 2)
                return false;
        }
        return true;

        int CountDoors(int x, int y)
        {
            if ((domains[x, y] & Rooms) != 0)
                return 1;
            if (seen[x, y])
                return 0;
            seen[x, y] = true;
            var doors = 0;
            for (var d = 0; d < 4; d++)
            {
                if ((domains[x, y] & Open[d]) != 0)
                    doors += CountDoors(x + Steps[d].X, y + Steps[d].Y);
            }
            return doors;
        }
    }

    private readonly record struct RoomSide(Vector2i Start, Vector2i Step, int Length, int Room);

    private static int[,] Draw(uint[,] domains, int[] xs, int[] ys, Random random)
    {
        var floor = new int[xs[^1] + 1, ys[^1] + 1];
        var room = 0;
        Span<RoomSide> sides = stackalloc RoomSide[4 * domains.Length];
        var count = 0;
        for (var y = 0; y < ys.Length - 1; y++)
        for (var x = 0; x < xs.Length - 1; x++)
        {
            var tile = domains[x, y];
            if (tile == Vacant)
                continue;
            var hall = (tile & Halls) != 0;
            var min = new Vector2i(xs[x] + 1, ys[y] + 1);
            var max = new Vector2i(xs[x + 1] - 1, ys[y + 1] - 1);
            var center = (min + max) / 2;
            if (!hall)
            {
                room++;
                for (var i = min.X; i <= max.X; i++)
                for (var j = min.Y; j <= max.Y; j++)
                    floor[i, j] = room;
            }

            for (var d = 0; d < 4; d++)
            {
                var step = Steps[d];
                var other = new Vector2i(x, y) + step;
                if (!Inside(domains, other))
                    continue;
                var neighbor = domains[other.X, other.Y];
                if (!hall && neighbor == Vacant)
                {
                    var start = new Vector2i(step.X > 0 ? max.X : min.X, step.Y > 0 ? max.Y : min.Y);
                    var length = step.X != 0 ? max.Y - min.Y + 1 : max.X - min.X + 1;
                    sides[count++] = new RoomSide(start, step, length, room);
                }
                if ((tile & Open[d]) == 0)
                    continue;

                var pos = center;
                while (pos.X >= min.X && pos.X <= max.X && pos.Y >= min.Y && pos.Y <= max.Y)
                {
                    if (hall)
                        floor[pos.X, pos.Y] = LayoutCell.Hall;
                    pos += step;
                }
                // Write each shared wall once. Only room-to-room doors can move off the hall axis.
                if (step.X < 0 || step.Y < 0)
                    continue;
                if (!hall && (neighbor & Rooms) != 0)
                {
                    if (step.X != 0)
                        pos.Y = random.Next(min.Y, max.Y + 1);
                    else
                        pos.X = random.Next(min.X, max.X + 1);
                }
                floor[pos.X, pos.Y] = hall && (neighbor & Halls) != 0 ? LayoutCell.Hall : LayoutCell.Door;
            }
        }

        GrowRooms(floor, sides[..count], random);
        return floor;
    }

    // Grow irregular room corners into vacant bays without creating new passages.
    private static void GrowRooms(int[,] floor, Span<RoomSide> sides, Random random)
    {
        random.Shuffle(sides);
        foreach (var (start, step, length, id) in sides)
        {
            var across = step.X == 0 ? Vector2i.Right : Vector2i.Up;
            var span = random.Next(3, length + 1);
            var first = start + across * random.Next(length - span + 1);
            for (var depth = random.Next(5); depth > 0; depth--)
            {
                first += step;
                if (!ClearStrip(floor, first, step, across, span))
                    break;
                for (var i = 0; i < span; i++)
                {
                    var cell = first + across * i;
                    floor[cell.X, cell.Y] = id;
                }
            }
        }
    }

    private static bool ClearStrip(int[,] floor, Vector2i first, Vector2i step, Vector2i across, int span)
    {
        for (var i = 0; i < span; i++)
        {
            var cell = first + across * i;
            if (cell.X <= 0 || cell.Y <= 0 || cell.X >= floor.GetLength(0) - 1 || cell.Y >= floor.GetLength(1) - 1)
                return false;
            foreach (var dir in Steps)
            {
                if (dir != -step && floor[cell.X + dir.X, cell.Y + dir.Y] != 0)
                    return false;
            }
        }
        return true;
    }
}
