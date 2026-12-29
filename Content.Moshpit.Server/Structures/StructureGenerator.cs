using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures;

/// <summary>Disposable blueprint. No entity lookups, map changes or global randomness during planning.</summary>
public sealed class StructurePlan
{
    public readonly Dictionary<Vector2i, ProtoId<ContentTileDefinition>> Tiles = new();
    public readonly Dictionary<Vector2i, EntProtoId> Fixtures = new();
    public readonly List<Vector2i> Entrances = new();
    public readonly List<List<Vector2i>> Rooms = new();
    // Free or replaceable furnishing positions that won't obstruct paths between entrances.
    public readonly HashSet<Vector2i> Alcoves = new();
}

public static class StructureGenerator
{
    /// <summary>Optionally alternate a primary compartment with the preset's supporting rooms.</summary>
    public static StructurePlan Generate(StructurePrototype preset, int seed, Compartment? primary = null,
        ProtoId<ContentTileDefinition>? passage = null)
    {
        return new Builder(preset, new Random(seed), primary, passage ?? preset.Passage).Build();
    }

    private sealed class Builder(StructurePrototype preset, Random random, Compartment? primary,
        ProtoId<ContentTileDefinition> passage)
    {
        private readonly StructurePlan _plan = new();
        private readonly HashSet<Vector2i> _inside = new();
        private readonly HashSet<Vector2i> _doors = new();
        private readonly List<Vector2i> _walls = new();
        private readonly List<(Vector2i Cell, Compartment Type, bool Corner)> _fittings = new();
        private readonly int _x = preset.Size.X / 2;
        private readonly int _y = preset.Size.Y / 2;

        public StructurePlan Build()
        {
            if (preset.MinRoom < 3 || preset.MaxRoom < preset.MinRoom || preset.Rooms.Length == 0 ||
                preset.Size.X % 2 != 1 || preset.Size.Y % 2 != 1 || preset.Entrances < 1 ||
                preset.Size.X < preset.MinRoom + 2 || preset.Size.Y < preset.MinRoom + 2 ||
                preset.Recess < 0 || preset.Impacts < 0)
                throw new ArgumentException($"Invalid structure dimensions or room settings for {preset.ID}.");

            Split(-_x + 1, -_y + 1, _x - 1, _y - 1);
            AddEntrances();
            // Construct a single shared wall wherever room interiors meet. Exterior setbacks leave
            // spaces between wings. Building from the room edges avoids filling those spaces.
            foreach (var room in _plan.Rooms)
            foreach (var cell in room)
            {
                Wall(cell + Vector2i.Up);
                Wall(cell - Vector2i.Up);
                Wall(cell + Vector2i.Right);
                Wall(cell - Vector2i.Right);
            }

            foreach (var (cell, type, corner) in _fittings)
            {
                if (_doors.Contains(cell) ||
                    _doors.Contains(cell + Vector2i.Up) || _doors.Contains(cell - Vector2i.Up) ||
                    _doors.Contains(cell + Vector2i.Right) || _doors.Contains(cell - Vector2i.Right))
                    continue;
                _plan.Alcoves.Add(cell);
                if (type.Fixtures.Length != 0 && random.Next(corner ? 2 : 4) == 0)
                    _plan.Fixtures.Add(cell, type.Fixtures[random.Next(type.Fixtures.Length)]);
            }

            // Some vessels took a raking hit. Other impacts are independent blast sites.
            var rake = preset.Impacts >= 3 && random.Next(3) == 0;
            var run = rake ? Math.Min(5, preset.Impacts) : 0;
            var across = random.Next(2) == 0;
            var offset = random.Next(-3, 4);
            for (var i = 0; i < run; i++)
            {
                var distance = (across ? _x : _y) - 4 * i;
                Impact(across ? new(distance, offset + i) : new(offset + i, distance), 3);
            }
            for (var i = run; i < preset.Impacts; i++)
            {
                var room = _plan.Rooms[random.Next(_plan.Rooms.Count)];
                Impact(random.Next(2) == 0 ? room[0] : room[^1], random.Next(2, 5));
            }
            // Close the diagonal corners only after damage. A surviving cap must still have
            // both adjacent wall segments or it would split off as a separate grid.
            foreach (var room in _plan.Rooms)
            {
                var min = room[0];
                var max = room[^1];
                Corner(min.X - 1, min.Y - 1, 1, 1);
                Corner(min.X - 1, max.Y + 1, 1, -1);
                Corner(max.X + 1, min.Y - 1, -1, 1);
                Corner(max.X + 1, max.Y + 1, -1, -1);
            }

            // Leave exterior approaches open. Fit doors only where both jambs survived the blast.
            if (preset.InteriorDoor is { } door)
            {
                foreach (var cell in _doors)
                {
                    if (_plan.Entrances.Contains(cell) || random.Next(5) >= 2)
                        continue;
                    var along = _inside.Contains(cell + Vector2i.Up) && _inside.Contains(cell - Vector2i.Up)
                        ? Vector2i.Right : Vector2i.Up;
                    if (_plan.Fixtures.ContainsKey(cell - along) && _plan.Fixtures.ContainsKey(cell + along))
                        _plan.Fixtures.Add(cell, door);
                }
            }
            foreach (var wall in _walls)
            {
                if (_plan.Fixtures.ContainsKey(wall))
                    FinishWall(wall);
            }
            return _plan;
        }

        private void Wall(Vector2i edge)
        {
            if (_plan.Tiles.TryAdd(edge, passage) && !_doors.Contains(edge))
            {
                _plan.Fixtures.Add(edge, preset.Wall);
                _walls.Add(edge);
            }
        }

        private void FinishWall(Vector2i cell)
        {
            var up = cell + Vector2i.Up;
            var down = cell - Vector2i.Up;
            var right = cell + Vector2i.Right;
            var left = cell - Vector2i.Right;
            bool Outside(Vector2i pos) => !_plan.Tiles.ContainsKey(pos);
            var exterior = Outside(up) || Outside(down) || Outside(left) || Outside(right);
            if (exterior && preset.ExteriorWall is { } armor)
                _plan.Fixtures[cell] = armor;

            // A window needs a clear room on one side and another room or open space opposite.
            // Check after furnishing and damage, then keep later bulky cargo out of the sightline.
            if (random.Next(5) != 0)
                return;

            bool Clear(Vector2i pos) => _inside.Contains(pos) && !_plan.Fixtures.ContainsKey(pos);
            bool View(Vector2i a, Vector2i b) => exterior
                ? Clear(a) && Outside(b) || Clear(b) && Outside(a)
                : Clear(a) && Clear(b);

            if (View(up, down))
            {
                _plan.Alcoves.Remove(up);
                _plan.Alcoves.Remove(down);
            }
            else if (View(left, right))
            {
                _plan.Alcoves.Remove(left);
                _plan.Alcoves.Remove(right);
            }
            else
                return;

            _plan.Fixtures[cell] = preset.ReinforcedWindow is { } reinforced && (exterior || random.Next(2) == 0)
                ? reinforced : preset.Window;
        }

        private void Corner(int x, int y, int dx, int dy)
        {
            if (_plan.Tiles.ContainsKey(new(x + dx, y)) && _plan.Tiles.ContainsKey(new(x, y + dy)))
                Wall(new(x, y));
        }

        // Inclusive interior bounds. Split off a one-tile bulkhead, then cut a doorway where the
        // rooms actually overlap. Joining after both children are built avoids blind T junctions.
        private void Split(int left, int bottom, int right, int top)
        {
            var width = right - left + 1;
            var height = top - bottom + 1;
            var vertical = width > height || width == height && random.Next(2) == 0;
            var length = Math.Max(width, height);
            if (length < 2 * preset.MinRoom + 1 || length <= preset.MaxRoom && random.Next(3) != 0)
            {
                Room(left, bottom, right, top);
                return;
            }

            var start = vertical ? left : bottom;
            var cut = start + random.Next(preset.MinRoom, length - preset.MinRoom);
            var openings = new List<Vector2i>();
            if (vertical)
            {
                Split(left, bottom, cut - 1, top);
                Split(cut + 1, bottom, right, top);
                for (var y = bottom; y <= top; y++)
                    if (_inside.Contains(new(cut - 1, y)) && _inside.Contains(new(cut + 1, y)))
                        openings.Add(new(cut, y));
            }
            else
            {
                Split(left, bottom, right, cut - 1);
                Split(left, cut + 1, right, top);
                for (var x = left; x <= right; x++)
                    if (_inside.Contains(new(x, cut - 1)) && _inside.Contains(new(x, cut + 1)))
                        openings.Add(new(x, cut));
            }
            if (openings.Count >= 7)
            {
                // Long walls get two separate routes, one near each end.
                var third = openings.Count / 3;
                _doors.Add(openings[random.Next(third)]);
                _doors.Add(openings[^(random.Next(third) + 1)]);
            }
            else
                _doors.Add(openings[random.Next(openings.Count)]);
        }

        private void Room(int left, int bottom, int right, int top)
        {
            // Limit recesses to less than half the minimum span, so neighbouring compartments
            // always retain overlapping walls even on opposite sides of a divider.
            int Inset(int span) => random.Next(Math.Min(Math.Min(preset.Recess, (preset.MinRoom - 1) / 2),
                span - preset.MinRoom) + 1);
            if (left == 1 - _x) left += Inset(right - left + 1);
            if (bottom == 1 - _y) bottom += Inset(top - bottom + 1);
            if (right == _x - 1) right -= Inset(right - left + 1);
            if (top == _y - 1) top -= Inset(top - bottom + 1);

            var type = primary != null && _plan.Rooms.Count % 2 == 0
                ? primary : preset.Rooms[random.Next(preset.Rooms.Length)];
            var room = new List<Vector2i>();
            _plan.Rooms.Add(room);
            for (var y = bottom; y <= top; y++)
            for (var x = left; x <= right; x++)
            {
                var cell = new Vector2i(x, y);
                room.Add(cell);
                _inside.Add(cell);
                _plan.Tiles.Add(cell, type.Floor);
                // Furniture hugs walls. Keep the inner rectangle and door approaches traversable.
                var edgeX = Math.Min(x - left, right - x);
                var edgeY = Math.Min(y - bottom, top - y);
                // Leave both neighbours of each corner open for corner entrances.
                if (Math.Min(edgeX, edgeY) == 0 && edgeX + edgeY != 1)
                    _fittings.Add((cell, type, edgeX + edgeY == 0));
            }

            // Work benches, storage rows and defensive cover. Leave a continuous clear ring
            // between the island and wall-mounted furniture, including in the narrow direction.
            if (right - left >= 5 && top - bottom >= 5 && type.Islands.Length > 0)
            {
                var horizontal = right - left >= top - bottom;
                var length = (horizontal ? right - left : top - bottom) - 3;
                var item = type.Islands[random.Next(type.Islands.Length)];
                var center = new Vector2i((left + right) / 2, (bottom + top) / 2);
                for (var i = 0; i < length; i++)
                {
                    var cell = horizontal ? new Vector2i(left + 2 + i, center.Y) : new Vector2i(center.X, bottom + 2 + i);
                    _plan.Fixtures.Add(cell, item);
                }
            }
        }

        private void AddEntrances()
        {
            var side = random.Next(4);
            for (var i = 0; i < preset.Entrances; i++)
            {
                var dir = (side + i % 2 * 2 + i / 2) % 4;
                var step = dir switch { 0 => Vector2i.Up, 1 => Vector2i.Right, 2 => -Vector2i.Up, _ => -Vector2i.Right };
                var normal = new Vector2i(step.Y, -step.X);
                var half = step.X == 0 ? _x : _y;
                var depth = step.X == 0 ? _y : _x;
                var offset = random.Next(-half + 1, half);
                for (var j = 0; j < half * 2 - 1; j++)
                {
                    var cell = normal * offset + step * depth;
                    for (var k = 0; k <= preset.Recess; k++, cell -= step)
                    {
                        if (!_inside.Contains(cell - step))
                            continue;
                        if (_doors.Add(cell))
                            _plan.Entrances.Add(cell);
                        break;
                    }
                    if (_plan.Entrances.Count > i)
                        break;
                    if (++offset >= half) offset = 1 - half;
                }
            }
        }

        private bool TouchesInterior(Vector2i cell)
        {
            bool Free(Vector2i pos) => _inside.Contains(pos) && !_plan.Fixtures.ContainsKey(pos);
            return Free(cell + Vector2i.Right) || Free(cell - Vector2i.Right) ||
                   Free(cell + Vector2i.Up) || Free(cell - Vector2i.Up);
        }

        private void Impact(Vector2i origin, int radius)
        {
            for (var x = -radius; x <= radius; x++)
            for (var y = -radius; y <= radius; y++)
            {
                var cell = origin + new Vector2i(x, y);
                if (!_plan.Tiles.ContainsKey(cell) || x * x + y * y > radius * radius + random.Next(-2, 3))
                    continue;
                if (!_inside.Contains(cell) && !_doors.Contains(cell) && !TouchesInterior(cell))
                    continue;
                _plan.Fixtures.Remove(cell);
                // Tear away exposed hull. Keep interior decking and doorways, so damage can't
                // detach a room or cut the one route to a cache.
                if (!_inside.Contains(cell) && !_doors.Contains(cell) &&
                    (Math.Abs(cell.X) == _x || Math.Abs(cell.Y) == _y))
                    _plan.Tiles.Remove(cell);
                else if (random.Next(6) == 0)
                {
                    _plan.Tiles[cell] = random.Next(4) switch
                    {
                        0 => "Lattice",
                        1 => "FloorSteelDamaged",
                        _ => "PlatingDamaged",
                    };
                }
            }
        }
    }
}
