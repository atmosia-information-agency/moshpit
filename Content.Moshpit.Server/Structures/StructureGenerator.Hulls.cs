using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

// Shared interior grid format. Positive values are room IDs. Zero leaves space for hull or vacuum.
internal static class LayoutCell
{
    public const int Hall = -1;
    public const int Door = -2;
}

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

        private bool ClearJambs(Face face)
        {
            var a = face.Door + face.Across;
            var b = face.Door - face.Across;
            return !_inside.Contains(a) && !_inside.Contains(b) && !_doors.Contains(a) && !_doors.Contains(b);
        }

        private bool BuildHull()
        {
            var width = preset.Size.X;
            var height = preset.Size.Y;
            var target = preset.TargetRooms;
            var built = _plan.Method switch
            {
                StructureMethod.Accretion => Accrete(),
                StructureMethod.Graph => Import(GraphLayout.Generate(width, height, target, random, _plan.HallwayWeight!.Value)),
                StructureMethod.Wfc => Import(WaveFunctionLayout.Generate(width, height, target, random)),
                StructureMethod.Diffusion => Import(DiffusionLayout.Generate(width, height, target, random)),
                _ => throw new ArgumentOutOfRangeException(nameof(_plan.Method)),
            };
            if (!built || !_inside.Contains(Vector2i.Zero))
                return false;

            AddHallBranches();
            var blocked = new bool[width, height];
            foreach (var cell in _inside)
                Reserve(blocked, cell);
            foreach (var door in _doors)
                Reserve(blocked, door);
            return AddBoardingRoutes(blocked);
        }

        private bool Import(int[,]? layout)
        {
            if (layout == null)
                return false;
            var cabins = new Dictionary<int, List<Vector2i>>();
            for (var y = 1; y < preset.Size.Y - 1; y++)
            for (var x = 1; x < preset.Size.X - 1; x++)
            {
                var id = layout[x, y];
                var cell = new Vector2i(x - _x, y - _y);
                switch (id)
                {
                    case 0:
                        break;
                    case LayoutCell.Door:
                        _doors.Add(cell);
                        break;
                    case LayoutCell.Hall:
                        ImportRun(layout, x, y);
                        break;
                    default:
                        if (!cabins.TryGetValue(id, out var cells))
                            cabins[id] = cells = new();
                        cells.Add(cell);
                        break;
                }
            }
            foreach (var cells in cabins.Values)
            {
                var min = cells[0];
                var max = min;
                foreach (var cell in cells)
                {
                    min = Vector2i.ComponentMin(min, cell);
                    max = Vector2i.ComponentMax(max, cell);
                }
                var room = NewRoom(min, max);
                room.Cells.AddRange(cells);
                foreach (var cell in cells)
                {
                    _inside.Add(cell);
                    _plan.Tiles.Add(cell, room.Type.Floor);
                }
            }
            return true;
        }

        // Consume a straight run, including any full parallel lanes. Leave the other
        // arms of an elbow or junction in the grid for their own stripes and bounds.
        private void ImportRun(int[,] layout, int x, int y)
        {
            var across = 1;
            var up = 1;
            while (layout[x + across, y] == LayoutCell.Hall)
                across++;
            while (layout[x, y + up] == LayoutCell.Hall)
                up++;
            var along = across >= up ? Vector2i.Right : Vector2i.Up;
            var side = new Vector2i(along.Y, along.X);
            var length = Math.Max(across, up);
            var start = new Vector2i(x, y);
            var width = 0;
            while (width < Math.Min(across, up))
            {
                var first = start + side * width;
                var count = 0;
                while (count < length && layout[first.X + along.X * count, first.Y + along.Y * count] == LayoutCell.Hall)
                    count++;
                if (count < length)
                    break;
                for (var i = 0; i < length; i++)
                    layout[first.X + along.X * i, first.Y + along.Y * i] = 0;
                width++;
            }
            AddRun(start - new Vector2i(_x, _y), along, length, width);
        }

        private void AddRun(Vector2i start, Vector2i along, int length, int width = 1)
        {
            var side = new Vector2i(along.Y, along.X);
            var end = start + along * (length - 1) + side * (width - 1);
            _plan.Hallways.Add((Vector2i.ComponentMin(start, end), Vector2i.ComponentMax(start, end)));
            var stripe = width == 2 ? random.Next(2) : width / 2;
            for (var i = 0; i < length; i++)
            for (var lane = 0; lane < width; lane++)
            {
                var cell = start + along * i + side * lane;
                _inside.Add(cell);
                _plan.HallwayTiles.Add(cell);
                _plan.Tiles.Add(cell, lane == stripe ? passage : preset.HallwayTrim ?? preset.Passage);
            }
        }

        // Turn off an existing passage only when the new arm can join another
        // passage or open into a cabin. Keep one wall tile on both sides of the run.
        private void AddHallBranches()
        {
            var halls = _plan.HallwayTiles;
            if (halls.Count == 0)
                return;
            var origins = new List<Vector2i>(halls);
            random.Shuffle(CollectionsMarshal.AsSpan(origins));
            // A few cross-links leave room for parallel bridges to stay distinct.
            var budget = 1 + random.Next(1 + preset.TargetRooms / 8);
            foreach (var origin in origins)
            foreach (var dir in Directions)
            {
                var side = new Vector2i(dir.Y, -dir.X);
                if (!halls.Contains(origin + side) && !halls.Contains(origin - side))
                    continue;
                for (var i = 1; i <= 7; i++)
                {
                    var cell = origin + dir * i;
                    if (Math.Abs(cell.X) >= _x || Math.Abs(cell.Y) >= _y || _inside.Contains(cell) ||
                        _doors.Contains(cell) || !ClearJambs(new Face(cell - dir, dir)))
                        break;
                    var next = cell + dir;
                    if (_doors.Contains(next))
                        break;
                    if (!_inside.Contains(next))
                        continue;
                    if (i < 3 || random.Next(3) == 0)
                        break;
                    var joinsHall = halls.Contains(next);
                    if (!joinsHall)
                        _doors.Add(cell);
                    AddRun(origin + dir, dir, joinsHall ? i : i - 1);
                    if (--budget == 0)
                        return;
                    break;
                }
            }
        }

        private void Reserve(bool[,] blocked, Vector2i cell)
        {
            // Include the diagonal hull caps when checking room and entrance clearance.
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                blocked[cell.X + _x + x, cell.Y + _y + y] = true;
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
