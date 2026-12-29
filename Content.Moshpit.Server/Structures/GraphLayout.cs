using System;
using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

/// <summary>Fold a room graph onto a lattice, then fit bulkheads to its ports.</summary>
internal static class GraphLayout
{
    private static readonly Vector2i[] Directions = [Vector2i.Right, Vector2i.Up, Vector2i.Left, Vector2i.Down];

    private enum Rule { Arm, Fork, Ear }

    /// <summary>Positive room IDs, -1 passages, -2 internal doors and 0 elsewhere. Null if no layout fit.</summary>
    public static int[,]? Generate(int width, int height, int target, Random random, double hallwayWeight)
    {
        if (!double.IsFinite(hallwayWeight) || hallwayWeight < 0)
            throw new ArgumentOutOfRangeException(nameof(hallwayWeight));

        // Allow a 3x3 lattice even on the smallest hull. Each slot needs three floor tiles and a wall.
        static int Slots(int size) => Math.Min((size - 1) / 4, Math.Max(3, (size + 6) / 7));
        var columns = Slots(width);
        var rows = Slots(height);
        if (width < 5 || height < 5 || target < 1 || target > columns * rows)
            return null;

        return new Builder(width, height, target, random, hallwayWeight, columns, rows).Build();
    }

    private sealed class Builder(int width, int height, int target, Random random, double hallwayWeight,
        int columns, int rows)
    {
        private readonly List<(Rule Kind, int A, int B)> _rules = new(target);
        private readonly List<(int A, int B)> _edges = new(2 * target);
        private readonly int[] _degree = new int[target];
        private readonly Vector2i[] _points = new Vector2i[target];
        private readonly bool[,] _used = new bool[2 * columns + 1, 2 * rows + 1];
        private readonly Box2i[] _rooms = new Box2i[target];
        private readonly (int Room, Vector2i Normal)[] _faces = new (int, Vector2i)[4 * target];
        private readonly int[,] _cells = new int[width, height];

        public int[,]? Build()
        {
            for (var i = 0; i < _faces.Length; i++)
                _faces[i] = (i / 4, Directions[i % 4]);

            // Start away from the bounds so the graph can grow in any direction before normalization.
            var root = new Vector2i(columns, rows);
            for (var attempt = 0; attempt < 512; attempt++)
            {
                PlanGraph();
                Array.Clear(_used);
                _points[0] = root;
                _used[root.X, root.Y] = true;
                var budget = 120;
                if (!Fold(0, 1, new Box2i(root, root), ref budget))
                    continue;

                // Recut the same graph if the center falls on a wall or a route is obstructed.
                for (var cut = 0; cut < 3; cut++)
                {
                    if (!FitRooms() || !Carve())
                        continue;

                    AddBays();
                    return _cells;
                }
            }

            return null;
        }

        // An arm adds a leaf, a fork adds two, and an ear adds a second path around an existing edge.
        private void PlanGraph()
        {
            _rules.Clear();
            _edges.Clear();
            Array.Clear(_degree);
            Span<int> sockets = stackalloc int[target];
            Span<(int A, int B)> bases = stackalloc (int, int)[2 * target];
            var next = 1;
            while (next < target)
            {
                var pairs = 0;
                if (next + 1 < target)
                {
                    foreach (var edge in _edges)
                    {
                        if (_degree[edge.A] < 4 && _degree[edge.B] < 4)
                            bases[pairs++] = edge;
                    }
                }

                if (pairs > 0 && random.NextDouble() < 0.62)
                {
                    var (a, b) = bases[random.Next(pairs)];
                    _rules.Add((Rule.Ear, a, b));
                    Link(a, next);
                    Link(next, next + 1);
                    Link(b, next + 1);
                    next += 2;
                    continue;
                }

                var count = 0;
                for (var i = 0; i < next; i++)
                {
                    if (_degree[i] < 4)
                        sockets[count++] = i;
                }

                var source = sockets[random.Next(count)];
                var fork = next + 1 < target && _degree[source] <= 2 && random.NextDouble() < 0.27;
                _rules.Add((fork ? Rule.Fork : Rule.Arm, source, source));
                Link(source, next++);
                if (fork)
                    Link(source, next++);
            }
        }

        private void Link(int a, int b)
        {
            _edges.Add((a, b));
            _degree[a]++;
            _degree[b]++;
        }

        // A fork can have twelve ordered pairs of directions. An ear must fold perpendicular to its base.
        private int DirectionsFor(Rule kind, Vector2i a, Vector2i b, Span<(Vector2i, Vector2i)> choices)
        {
            var count = 0;
            foreach (var d in Directions)
            {
                var p = a + d;
                if (_used[p.X, p.Y])
                    continue;

                if (kind == Rule.Fork)
                {
                    foreach (var e in Directions)
                    {
                        var q = a + e;
                        if (d != e && !_used[q.X, q.Y])
                            choices[count++] = (d, e);
                    }
                }
                else if (kind == Rule.Arm || (b.X - a.X) * d.X + (b.Y - a.Y) * d.Y == 0)
                    choices[count++] = (d, d);
            }
            return count;
        }

        private bool Fold(int index, int next, Box2i bounds, ref int budget)
        {
            if (index == _rules.Count)
            {
                for (var i = 0; i < target; i++)
                    _points[i] -= bounds.BottomLeft;
                return true;
            }

            if (budget-- <= 0)
                return false;

            var (kind, first, second) = _rules[index];
            var a = _points[first];
            var b = _points[second];
            Span<(Vector2i, Vector2i)> choices = stackalloc (Vector2i, Vector2i)[24];
            var count = DirectionsFor(kind, a, b, choices);
            random.Shuffle(choices[..count]);

            var chance = Math.Clamp(0.4 * (columns - 3), 0, 0.7) + 0.25 * index / _rules.Count;
            chance = chance * hallwayWeight / (1 - chance + chance * hallwayWeight);
            var rooms = kind == Rule.Arm ? 1 : 2;
            Span<Vector2i> added = stackalloc Vector2i[5];
            var total = count;
            for (var i = 0; i < total; i++)
            {
                // Retry a failed long link as a short one after the original candidates.
                var (d, e) = choices[i];
                var span = 1;
                if (i < count && random.NextDouble() < chance)
                {
                    span = 2;
                    choices[total++] = (d, e);
                }

                added[0] = a + d * span;
                var extent = bounds.ExtendToContain(added[0]);
                if (rooms == 2)
                {
                    added[1] = kind == Rule.Fork ? b + e : b + e * span;
                    extent = extent.ExtendToContain(added[1]);
                }
                if (extent.Width >= columns || extent.Height >= rows)
                    continue;

                var length = rooms;
                if (span == 2)
                {
                    added[length++] = a + d;
                    if (kind == Rule.Ear)
                        added[length++] = b + e;
                }
                // An ear spanning a long base must also reserve a bridge opposite that base.
                if (kind == Rule.Ear && (b - a).LengthSquared == 4)
                    added[length++] = (added[0] + added[1]) / 2;

                var free = true;
                foreach (var p in added[..length])
                    free &= !_used[p.X, p.Y];
                if (!free)
                    continue;

                added[..rooms].CopyTo(_points.AsSpan(next));
                foreach (var p in added[..length])
                    _used[p.X, p.Y] = true;
                if (Fold(index + 1, next + rooms, extent, ref budget))
                    return true;
                foreach (var p in added[..length])
                    _used[p.X, p.Y] = false;
                if (budget <= 0)
                    break;
            }

            return false;
        }

        private void Cut(Span<int> walls, int size)
        {
            var slots = walls.Length - 1;
            walls[0] = 0;
            walls[1..].Fill(4);
            for (var i = slots * 4; i < size - 1; i++)
                walls[random.Next(slots) + 1]++;
            for (var i = 1; i <= slots; i++)
                walls[i] += walls[i - 1];
        }

        // Retain a common port line in each lane while staggering individual seams.
        private bool FitRooms()
        {
            var max = Vector2i.Zero;
            foreach (var point in _points)
                max = Vector2i.ComponentMax(max, point);
            Span<int> xs = stackalloc int[max.X + 2];
            Span<int> ys = stackalloc int[max.Y + 2];
            Cut(xs, width);
            Cut(ys, height);

            var center = new Vector2i(width / 2, height / 2);
            var hub = -1;
            Span<Vector2i> ports = stackalloc Vector2i[target];
            for (var i = 0; i < target; i++)
            {
                var (x, y) = _points[i];
                var room = new Box2i(xs[x] + 1, ys[y] + 1, xs[x + 1] - 1, ys[y + 1] - 1);
                _rooms[i] = room;
                ports[i] = (room.BottomLeft + room.TopRight) / 2;
                if (room.Contains(center))
                    hub = i;
            }

            if (hub < 0)
                return false;

            random.Shuffle(_faces);
            foreach (var (i, normal) in _faces)
            {
                var j = Array.IndexOf(_points, _points[i] + normal);
                // Push into a neighbor or inset an exposed face. Neither can lose its port or 3x3 core.
                var donor = j < 0 ? i : j;
                var face = j < 0 ? normal : -normal;
                var room = _rooms[donor];
                var limit = Math.Min(3, (face.X == 0 ? room.Height : room.Width) - 2);
                while (limit > 0)
                {
                    var inset = MoveFace(room, face, -limit);
                    if (inset.Contains(ports[donor]) && (donor != hub || inset.Contains(center)))
                        break;
                    limit--;
                }

                var shift = limit == 0 ? 0 : random.Next(limit + 1);
                if (shift == 0)
                    continue;
                if (j >= 0)
                {
                    var expanded = MoveFace(_rooms[i], normal, shift);
                    if (!Fits(expanded.Enlarged(1), i, j))
                        continue;
                    _rooms[i] = expanded;
                }
                _rooms[donor] = MoveFace(room, face, -shift);
            }

            return true;
        }

        private static Box2i MoveFace(Box2i room, Vector2i normal, int distance) =>
            new(room.BottomLeft + Vector2i.ComponentMin(normal, Vector2i.Zero) * distance,
                room.TopRight + Vector2i.ComponentMax(normal, Vector2i.Zero) * distance);

        private bool Fits(Box2i padded, int first, int second)
        {
            for (var i = 0; i < target; i++)
            {
                if (i != first && i != second && padded.Intersects(_rooms[i]))
                    return false;
            }
            return true;
        }

        private bool Carve()
        {
            Array.Clear(_cells);
            for (var i = 0; i < target; i++)
            {
                var room = _rooms[i];
                for (var x = room.Left; x <= room.Right; x++)
                for (var y = room.Bottom; y <= room.Top; y++)
                    _cells[x, y] = i + 1;
            }

            foreach (var (a, b) in _edges)
            {
                if (!Connect(_rooms[a], _rooms[b], _points[a].X == _points[b].X))
                    return false;
            }
            return true;
        }

        private bool Connect(Box2i a, Box2i b, bool vertical)
        {
            if (vertical ? a.Bottom > b.Bottom : a.Left > b.Left)
                (a, b) = (b, a);
            var start = (vertical ? a.Top : a.Right) + 1;
            var end = (vertical ? b.Bottom : b.Left) - 1;
            var low = vertical ? Math.Max(a.Left, b.Left) : Math.Max(a.Bottom, b.Bottom);
            var high = vertical ? Math.Min(a.Right, b.Right) : Math.Min(a.Top, b.Top);
            var wide = end - start >= 3 && low < high && random.NextDouble() < 0.48;
            Span<int> lanes = stackalloc int[high - low + (wide ? 0 : 1)];
            for (var i = 0; i < lanes.Length; i++)
                lanes[i] = low + i;
            random.Shuffle(lanes);

            var step = vertical ? Vector2i.Up : Vector2i.Right;
            var across = vertical ? Vector2i.Right : Vector2i.Up;
            foreach (var lane in lanes)
            {
                var from = step * start + across * lane;
                var to = step * end + across * lane;
                if (_cells[from.X, from.Y] != 0 || _cells[to.X, to.Y] != 0)
                    continue;

                // Adjacent rooms share one door. Longer routes need a door at either end.
                if (start == end)
                {
                    _cells[from.X, from.Y] = LayoutCell.Door;
                    return true;
                }

                var length = end - start - 1;
                // Offset the far door of some narrow bridges to break the sightline.
                // Both doors stay on the original rooms, preserving the graph edge.
                if (!wide && length >= 4 && low < high && random.NextDouble() < 0.5)
                {
                    var offset = lane - low > high - lane ? -across : across;
                    var shift = random.Next(1, Math.Min(3, Math.Max(lane - low, high - lane)) + 1);
                    var bend = random.Next(2, length);
                    var corner = from + step * bend;
                    if (ClearStrip(from + step, step, bend) && ClearStrip(corner, offset, shift + 1) &&
                        ClearStrip(corner + offset * shift, step, length - bend + 1))
                    {
                        to += offset * shift;
                        _cells[from.X, from.Y] = _cells[to.X, to.Y] = LayoutCell.Door;
                        FillStrip(from + step, step, bend, LayoutCell.Hall);
                        FillStrip(corner, offset, shift + 1, LayoutCell.Hall);
                        FillStrip(corner + offset * shift, step, length - bend + 1, LayoutCell.Hall);
                        return true;
                    }
                }
                if (!ClearStrip(from + step, step, length) ||
                    wide && !ClearStrip(from + step + across, step, length))
                    continue;

                _cells[from.X, from.Y] = _cells[to.X, to.Y] = LayoutCell.Door;
                FillStrip(from + step, step, length, LayoutCell.Hall);
                if (wide)
                    FillStrip(from + step + across, step, length, LayoutCell.Hall);
                return true;
            }
            return false;
        }

        private bool ClearStrip(Vector2i point, Vector2i step, int length, Vector2i except = default)
        {
            for (var k = 0; k < length; k++, point += step)
            {
                if (_cells[point.X, point.Y] != 0)
                    return false;
                foreach (var d in Directions)
                {
                    var p = point + d;
                    if (d != except && _cells[p.X, p.Y] != 0)
                        return false;
                }
            }
            return true;
        }

        private void FillStrip(Vector2i point, Vector2i step, int length, int value)
        {
            for (var k = 0; k < length; k++, point += step)
                _cells[point.X, point.Y] = value;
        }

        // Project short bays into unused hull space without opening walls onto other routes.
        private void AddBays()
        {
            random.Shuffle(_faces);
            foreach (var (i, normal) in _faces)
            {
                if (random.NextDouble() < 0.45)
                    continue;
                var room = _rooms[i];
                var along = normal.X == 0 ? Vector2i.Right : Vector2i.Up;
                var side = (normal.X == 0 ? room.Width : room.Height) + 1;
                var length = random.Next(3, side + 1);
                var start = new Vector2i(normal.X > 0 ? room.Right : room.Left, normal.Y > 0 ? room.Top : room.Bottom);
                start += along * random.Next(side - length + 1);
                var depth = random.Next(1, 4);
                for (var n = 0; n < depth; n++)
                {
                    start += normal;
                    if (start.X <= 0 || start.Y <= 0 || start.X >= width - 1 || start.Y >= height - 1)
                        break;
                    // Also keep the two leading corners clear of other room IDs.
                    var before = start + normal - along;
                    var after = start + normal + along * length;
                    if (_cells[before.X, before.Y] > 0 || _cells[after.X, after.Y] > 0 ||
                        !ClearStrip(start, along, length, -normal))
                        break;
                    FillStrip(start, along, length, i + 1);
                }
            }
        }
    }
}
