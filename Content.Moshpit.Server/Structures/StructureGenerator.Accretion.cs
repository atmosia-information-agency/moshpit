using System;
using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

public static partial class StructureGenerator
{
    private sealed partial class Builder
    {
        private static readonly Vector2i[] Directions = [Vector2i.Up, Vector2i.Right, -Vector2i.Up, -Vector2i.Right];

        private readonly record struct Face(Vector2i Cell, Vector2i Out)
        {
            public Vector2i Door => Cell + Out;
            public Vector2i Across => new(-Out.Y, Out.X);
            public Vector2i At(int depth, int offset = 0) => Cell + Out * (depth + 2) + Across * offset;
        }

        private readonly record struct Extension(Face Face, int Left, int Right, int Depth)
        {
            public Box2i Bounds => Box2i.FromTwoPoints(Face.At(0, Left), Face.At(Depth - 1, Right));
        }

        private bool ClearJambs(Face face)
        {
            var a = face.Door + face.Across;
            var b = face.Door - face.Across;
            return !_inside.Contains(a) && !_inside.Contains(b) && !_doors.Contains(a) && !_doors.Contains(b);
        }

        // Grow from a cabin containing the scanner target. Every new piece attaches to
        // an existing floor through a single shared wall. Never backfill the outline.
        private bool Accrete()
        {
            var target = preset.AccretionRooms;
            var min = preset.MinRoom;
            var max = preset.MaxRoom;
            var blocked = new bool[preset.Size.X, preset.Size.Y];
            var cabins = new List<Face>();
            var halls = new List<Face>();

            bool Free(Vector2i p) => Math.Abs(p.X) < _x && Math.Abs(p.Y) < _y && !blocked[p.X + _x, p.Y + _y];

            void Reserve(Vector2i p)
            {
                // Leave a tile for the hull, including its diagonal corners.
                for (var x = -1; x <= 1; x++)
                for (var y = -1; y <= 1; y++)
                    blocked[p.X + _x + x, p.Y + _y + y] = true;
            }

            void Expose(List<Vector2i> cells, List<Face> faces)
            {
                foreach (var cell in cells)
                    Reserve(cell);
                foreach (var cell in cells)
                foreach (var dir in Directions)
                {
                    var face = new Face(cell, dir);
                    if (Free(face.At(0)))
                        faces.Add(face);
                }
            }

            // Slide a strip of floor sideways along the new doorway. Every column
            // must fit at least the minimum depth. Extend into the available space.
            Extension? Fit(Face face, int width, int depth, int minWidth, int minDepth)
            {
                int Clear(int x)
                {
                    var y = 0;
                    while (y < depth && Free(face.At(y, x)))
                        y++;
                    return y;
                }

                if (Clear(0) < minDepth)
                    return null;
                var lo = 0;
                var hi = 0;
                while (lo > 1 - width && Clear(lo - 1) >= minDepth)
                    lo--;
                while (hi < width - 1 && Clear(hi + 1) >= minDepth)
                    hi++;
                width = Math.Min(width, hi - lo + 1);
                if (width < minWidth)
                    return null;
                lo = random.Next(lo, hi - width + 2);
                hi = lo + width - 1;
                for (var x = lo; x <= hi; x++)
                    depth = Math.Min(depth, Clear(x));

                return new Extension(face, lo, hi, depth);
            }

            void Connect(Face face)
            {
                _doors.Add(face.Door);
                Reserve(face.Door);
            }

            void Cabin(Extension room)
            {
                var (face, lo, hi, depth) = room;
                var width = hi - lo + 1;
                Box2i? cutout = null;
                if (width >= min + 2 && depth >= min + 2 && random.NextDouble() < preset.AnnexChance)
                {
                    // Cut a far corner away, keeping both arms and the attachment intact.
                    var keep = random.Next(min, width);
                    var shorten = random.Next(min, depth);
                    if (random.Next(2) == 0)
                        hi -= keep;
                    else
                        lo += keep;
                    cutout = Box2i.FromTwoPoints(face.At(shorten, lo), face.At(depth - 1, hi));
                }
                var bounds = room.Bounds;
                Expose(FillRoom(bounds.BottomLeft, bounds.TopRight, cutout).Cells, cabins);
                Connect(face);
            }

            bool TryHall(Face face)
            {
                var width = random.Next(8) switch { 0 => 3, 1 or 2 or 3 => 2, _ => 1 };
                if (Fit(face, width, random.Next(5, 13), width, 4) is not { } hall)
                    return false;

                // Reserve a cabin on one flank before committing any passage tiles.
                // Its floor starts two tiles beyond the edge, so neither part overlaps.
                var side = random.Next(2) == 0 ? 1 : -1;
                if ((Branch(side) ?? Branch(-side)) is not { } branch)
                    return false;

                var stripe = width == 2 ? random.Next(hall.Left, hall.Right + 1) : hall.Left + width / 2;
                var cells = new List<Vector2i>(width * hall.Depth);
                _plan.Hallways.Add((hall.Bounds.BottomLeft, hall.Bounds.TopRight));
                for (var y = 0; y < hall.Depth; y++)
                for (var x = hall.Left; x <= hall.Right; x++)
                {
                    var cell = face.At(y, x);
                    cells.Add(cell);
                    _inside.Add(cell);
                    _plan.HallwayTiles.Add(cell);
                    _plan.Tiles.Add(cell, x == stripe ? passage : preset.HallwayTrim ?? preset.Passage);
                }
                Expose(cells, halls);
                Connect(face);
                Cabin(branch);
                return true;

                Extension? Branch(int step)
                {
                    var edge = step < 0 ? hall.Left : hall.Right;
                    for (var y = hall.Depth - 2; y > 0; y--)
                    {
                        var wall = new Face(face.At(y, edge), face.Across * step);
                        if (ClearJambs(wall) && Fit(wall, Size(), Size(), min, min) is { } child)
                            return child;
                    }
                    return null;
                }
            }

            int Size() => random.Next(Math.Min(max, Math.Max(4, min)), max + 1);
            int SeedStart(int extent, int length) =>
                random.Next(Math.Max(1 - extent, 1 - length), Math.Min(0, extent - length) + 1);

            var w = Math.Min(Size(), 2 * _x - 1);
            var h = Math.Min(Size(), 2 * _y - 1);
            var origin = new Vector2i(SeedStart(_x, w), SeedStart(_y, h));
            Expose(FillRoom(origin, origin + new Vector2i(w - 1, h - 1)).Cells, cabins);

            while (_plan.Rooms.Count < target && halls.Count + cabins.Count > 0)
            {
                // Give an existing passage first pick of nearby floor on most steps.
                var faces = cabins.Count == 0 || halls.Count > 0 && random.Next(6) != 0 ? halls : cabins;
                var index = random.Next(faces.Count);
                var face = faces[index];
                faces[index] = faces[^1];
                faces.RemoveAt(faces.Count - 1);
                if (!Free(face.At(0)) || !ClearJambs(face))
                    continue;

                // Only spend floor on a hall while there are several rooms left to serve.
                var remaining = target - _plan.Rooms.Count;
                if (remaining >= 3 && _plan.HallwayTiles.Count < target * 4 && random.Next(5) == 0 && TryHall(face))
                    continue;
                if (Fit(face, Size(), Size(), min, min) is { } room)
                    Cabin(room);
            }

            // Accept unfinished branches when the hull has enough usable cabin space.
            if (_plan.Rooms.Count * 3 < target * 2 || _inside.Count - _plan.HallwayTiles.Count < target * 12)
                return false;
            AddShortcuts();
            return AddBoardingRoutes(blocked);
        }

        // A tree of compartments gives every dead end a single choke point. Where
        // two branches meet, favor another door into a hall over room-to-room traffic.
        private void AddShortcuts()
        {
            var options = new List<Vector2i>();
            foreach (var room in _plan.Rooms)
            {
                options.Clear();
                var hall = false;
                foreach (var cell in room.Cells)
                foreach (var dir in Directions)
                {
                    var door = cell + dir;
                    var other = door + dir;
                    if (_inside.Contains(door) || !_inside.Contains(other) || _doors.Contains(door))
                        continue;
                    var face = new Face(cell, dir);
                    if (!ClearJambs(face) || _doors.Contains(door + face.Across * 2) ||
                        _doors.Contains(door - face.Across * 2))
                        continue;
                    if (_plan.HallwayTiles.Contains(other))
                    {
                        if (!hall)
                            options.Clear();
                        hall = true;
                    }
                    else if (hall)
                        continue;
                    options.Add(door);
                }
                if (options.Count > 0 && random.NextDouble() < (hall ? 0.7 : 0.2))
                    _doors.Add(options[random.Next(options.Count)]);
            }
        }

        private bool AddBoardingRoutes(bool[,] blocked)
        {
            // Look out from the actual perimeter. A courtyard is not a boarding route.
            var options = new List<Vector2i>();
            foreach (var cell in _inside)
            foreach (var dir in Directions)
            {
                var door = cell + dir;
                if (_inside.Contains(door) || _doors.Contains(door) || !ClearJambs(new Face(cell, dir)))
                    continue;
                var outside = door + dir;
                while (Math.Abs(outside.X) <= _x && Math.Abs(outside.Y) <= _y && !blocked[outside.X + _x, outside.Y + _y])
                    outside += dir;
                if (Math.Abs(outside.X) > _x || Math.Abs(outside.Y) > _y)
                    options.Add(door);
            }
            for (var i = 0; i < preset.Entrances; i++)
            {
                var best = 0.0;
                var chosen = Vector2i.Zero;
                foreach (var cell in options)
                {
                    var distance = preset.Size.X + preset.Size.Y;
                    foreach (var other in _plan.Entrances)
                        distance = Math.Min(distance, Math.Abs(cell.X - other.X) + Math.Abs(cell.Y - other.Y));
                    if (distance <= 1)
                        continue;
                    var score = distance * (0.8 + random.NextDouble() * 0.4);
                    if (score > best)
                    {
                        best = score;
                        chosen = cell;
                    }
                }
                if (best == 0)
                    return false;
                _doors.Add(chosen);
                _plan.Entrances.Add(chosen);
            }
            return true;
        }
    }
}
