using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

public static partial class StructureGenerator
{
    internal readonly record struct BuildingSection(int Seed, Vector2i Index, bool WallsOnly);

    /// <summary>Plan one section without loading any neighbors. The walls-only pass needs no game services.</summary>
    public static StructurePlan GenerateSection(StructurePrototype layout, int seed, Vector2i section, bool wallsOnly = false)
    {
        return GenerateHull(layout, SectionSeed(seed, section), null, null,
            section: new BuildingSection(seed, section, wallsOnly));
    }

    // Fixed integer mixing, independent of process-specific hash salts and exploration order.
    private static int SectionSeed(int seed, Vector2i key)
    {
        unchecked
        {
            var value = (uint) seed + (uint) key.X * 0x9E3779B9u + (uint) key.Y * 0x85EBCA6Bu;
            value = (value ^ (value >> 16)) * 0x7FEB352Du;
            value = (value ^ (value >> 15)) * 0x846CA68Bu;
            return (int) (value ^ (value >> 16));
        }
    }

    private sealed partial class Builder
    {
        // Finish the architecture before placing furniture, windows or cargo. At this point the
        // only fixtures are walls. Each side gives up a complementary strip of its hull at the join.
        private void JoinSection(BuildingSection section)
        {
            var half = preset.Size / 2;
            var walls = _plan.Fixtures;
            foreach (var step in Directions)
            {
                var along = step.X == 0 ? Vector2i.Right : Vector2i.Up;
                var span = step.X == 0 ? half.X : half.Y;
                var edge = new Random(SectionSeed(section.Seed, section.Index * 2 + step));
                var gap = edge.Next(1 - span, span - 1);
                var first = (step.X + step.Y > 0) == (edge.Next(2) == 0);
                for (var i = -span; i <= span; i++)
                {
                    if (first ? i <= gap + 1 : i >= gap)
                        walls.Remove(step * half + along * i);
                }
            }
            walls.Remove(Vector2i.Zero);
            ThinWalls();

            for (var y = -_y; y <= _y; y++)
            for (var x = -_x; x <= _x; x++)
            {
                var cell = new Vector2i(x, y);
                if (_plan.Tiles.ContainsKey(cell))
                    continue;
                var edge = walls.ContainsKey(cell + Vector2i.Up) || walls.ContainsKey(cell + Vector2i.Down) ||
                           walls.ContainsKey(cell + Vector2i.Left) || walls.ContainsKey(cell + Vector2i.Right);
                _plan.Tiles.Add(cell, edge ? preset.HallwayTrim ?? passage : passage);
            }
            ConnectFloor();
            // Every newly opened approach must stay clear during furnishing, just like a doorway.
            foreach (var wall in _walls)
            {
                if (walls.ContainsKey(wall) && (walls.ContainsKey(wall + Vector2i.Up) || walls.ContainsKey(wall - Vector2i.Up) ||
                    walls.ContainsKey(wall + Vector2i.Right) || walls.ContainsKey(wall - Vector2i.Right)))
                    continue;
                walls.Remove(wall);
                _doors.Add(wall);
            }
            _walls.RemoveAll(cell => !walls.ContainsKey(cell));
        }

        private void ThinWalls()
        {
            // Collapse the whole parallel run in one pass. Removing a single corner of
            // each 2x2 independently leaves alternating teeth down the length of the wall.
            var walls = _plan.Fixtures;
            for (var y = -_y; y < _y; y++)
            for (var x = -_x; x < _x; x++)
            {
                var start = new Vector2i(x, y);
                if (!walls.ContainsKey(start) || !walls.ContainsKey(start + Vector2i.Right) ||
                    !walls.ContainsKey(start + Vector2i.Up) || !walls.ContainsKey(start + Vector2i.One))
                    continue;

                int Run(Vector2i dir, Vector2i side)
                {
                    var n = 2;
                    while (walls.ContainsKey(start + dir * n) && walls.ContainsKey(start + dir * n + side))
                        n++;
                    return n;
                }

                var width = Run(Vector2i.Right, Vector2i.Up);
                var height = Run(Vector2i.Up, Vector2i.Right);
                var along = width >= height ? Vector2i.Right : Vector2i.Up;
                var across = width >= height ? Vector2i.Up : Vector2i.Right;
                var length = Math.Max(width, height);
                // Prefer to keep the side with more connections to the rest of the building.
                int Links(Vector2i first, Vector2i outward)
                {
                    var count = walls.ContainsKey(first - along) ? 1 : 0;
                    if (walls.ContainsKey(first + along * length))
                        count++;
                    for (var i = 0; i < length; i++)
                    {
                        if (walls.ContainsKey(first + outward + along * i))
                            count++;
                    }
                    return count;
                }

                var strip = Links(start, -across) > Links(start + across, across) ? start + across : start;
                for (var i = 0; i < length; i++)
                    walls.Remove(strip + along * i);
            }
        }

        private void FitSectionDoors()
        {
            if (preset.InteriorDoor is not { } door)
                return;

            bool Post(Vector2i at) => _plan.Fixtures.TryGetValue(at, out var item) && item == preset.Wall;
            bool Clear(Vector2i at) => _plan.Tiles.ContainsKey(at) && !_plan.Fixtures.ContainsKey(at);
            foreach (var opening in _doors)
            {
                if (opening == Vector2i.Zero || !Clear(opening) || random.NextDouble() >= preset.DoorChance)
                    continue;
                var along = Post(opening + Vector2i.Up) ? Vector2i.Up : Vector2i.Right;
                var across = new Vector2i(along.Y, along.X);
                if (!Post(opening - along) || !Post(opening + along) ||
                    !Clear(opening - across) || !Clear(opening + across))
                    continue;
                _plan.Fixtures.Add(opening, door);
                if (along == Vector2i.Up)
                    _plan.Rotations.Add(opening, Angle.FromDegrees(90));
            }
        }

        private void SupplyRooms()
        {
            if (preset.Supplies is not { } supplies)
                return;
            var tops = new List<Vector2i>();
            foreach (var room in _plan.Rooms)
            {
                if (!supplies.Items.TryGetValue(room.Type.Theme, out var items) || items.Length == 0)
                    continue;
                tops.Clear();
                foreach (var cell in room.Cells)
                {
                    if (_plan.Fixtures.TryGetValue(cell, out var item) && supplies.Worktops.Contains(item))
                        tops.Add(cell);
                }
                if (tops.Count != 0)
                    _plan.Surface.Add(tops[random.Next(tops.Count)], items[random.Next(items.Length)]);
            }
        }

        private void ConnectFloor()
        {
            // Flood each open area before crossing a barrier. Queue successive layers of walls
            // breadth-first, cutting only the chain that actually leads to a new area.
            var floor = new Stack<Vector2i>();
            var barriers = new Queue<Vector2i>();
            var parent = new Dictionary<Vector2i, Vector2i> { [Vector2i.Zero] = Vector2i.Zero };
            floor.Push(Vector2i.Zero);
            while (floor.TryPop(out var cell) || barriers.TryDequeue(out cell))
            {
                foreach (var step in Directions)
                {
                    var next = cell + step;
                    if (!_plan.Tiles.ContainsKey(next) || !parent.TryAdd(next, cell))
                        continue;
                    if (_plan.Fixtures.ContainsKey(next))
                    {
                        barriers.Enqueue(next);
                        continue;
                    }
                    var cut = cell;
                    while (_plan.Fixtures.Remove(cut))
                        cut = parent[cut];
                    floor.Push(next);
                }
            }
        }
    }
}
