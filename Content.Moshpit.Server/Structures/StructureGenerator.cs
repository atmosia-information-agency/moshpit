using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Maps;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures;

public sealed class StructureRoom(Vector2i min, Vector2i max, Compartment type)
{
    public readonly Vector2i Min = min;
    public readonly Vector2i Max = max;
    public readonly Compartment Type = type;
    public readonly List<Vector2i> Cells = new();
}

/// <summary>Disposable blueprint. No entity lookups, map changes or global randomness during planning.</summary>
public sealed class StructurePlan
{
    public StructureMethod Method { get; internal init; }
    public double? HallwayWeight { get; internal init; }
    public readonly Dictionary<Vector2i, ProtoId<ContentTileDefinition>> Tiles = new();
    public readonly Dictionary<Vector2i, EntProtoId> Fixtures = new();
    public readonly Dictionary<Vector2i, Angle> Rotations = new();
    public readonly Dictionary<Vector2i, EntProtoId[]> Packed = new();
    public readonly Dictionary<Vector2i, EntProtoId> Surface = new();
    public readonly List<Vector2i> Entrances = new();
    public readonly List<StructureRoom> Rooms = new();
    // Kept separate so neither furniture, guards nor cargo can be dealt into a hallway.
    public readonly HashSet<Vector2i> HallwayTiles = new();
    // Disjoint straight runs. Several runs can form a single turning or branching passage.
    public readonly List<(Vector2i Min, Vector2i Max)> Hallways = new();
    // Free or replaceable furnishing positions that won't obstruct paths between entrances.
    public readonly HashSet<Vector2i> Alcoves = new();
}

public static partial class StructureGenerator
{
    /// <summary>Optionally alternate a primary compartment with the preset's supporting rooms.</summary>
    public static StructurePlan Generate(StructurePrototype preset, int seed, Compartment? primary = null,
        ProtoId<ContentTileDefinition>? passage = null)
    {
        var plan = GenerateHull(preset, seed, primary, passage);
        Stock(plan, preset, seed, new HashSet<EntProtoId>());
        return plan;
    }

    internal static StructurePlan GenerateHull(StructurePrototype preset, int seed, Compartment? primary,
        ProtoId<ContentTileDefinition>? passage, int cargoSlots = 0, int looseSlots = 0,
        BuildingSection? section = null)
    {
        foreach (var tile in preset.DamagedTiles)
        {
            if (IoCManager.Resolve<IPrototypeManager>().Index(tile).TileId == Tile.Empty.TypeId)
                throw new ArgumentException($"Damaged tile {tile} on {preset.ID} must preserve decking.");
        }
        var random = new Random(seed);
        var required = checked(2 * preset.Workshops + cargoSlots);
        var method = PickMethod(preset, random);
        // Sample once per graph, including retries. A capped Pareto tail gives half the
        // graphs at most 2x odds of a long link and one in 64 the full 64x weight.
        var weight = method == StructureMethod.Graph ? Math.Min(64, 1 / (1 - random.NextDouble())) : 1;
        // Redraw cramped layouts before dealing any cargo. Keep partitioning in reserve.
        const int attempts = 8;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var selected = attempt < attempts - 1 ? method : StructureMethod.Partition;
            var plan = new Builder(preset, random, primary, passage ?? preset.Passage,
                required, selected, weight).Build(section);
            if (plan == null || plan.Alcoves.Count < required)
                continue;
            // Count the worst case: each occupied alcove could cost a clear tile, but
            // spare empty alcoves are still usable floor, even on a tiny hull.
            if (looseSlots > 0)
            {
                var free = 0;
                var emptyAlcoves = 0;
                foreach (var room in plan.Rooms)
                foreach (var cell in room.Cells)
                {
                    if (cell == Vector2i.Zero || plan.Fixtures.ContainsKey(cell))
                        continue;
                    free++;
                    if (plan.Alcoves.Contains(cell))
                        emptyAlcoves++;
                }
                if (free - Math.Min(required, emptyAlcoves) < looseSlots)
                    continue;
            }
            return plan;
        }
        throw new InvalidOperationException($"No room for {required} alcoves and {looseSlots} loose positions in {preset.ID}, seed {seed}.");
    }

    private static StructureMethod PickMethod(StructurePrototype preset, Random random)
    {
        if (preset.LayoutWeights is not { } weights)
            return StructureMethod.Partition;

        var total = 0;
        foreach (var (method, weight) in weights)
        {
            if (weight < 0 || method != StructureMethod.Partition && preset.TargetRooms < 1)
                throw new ArgumentException($"Invalid layout weight or room target for {preset.ID}.");
            total = checked(total + weight);
        }
        var roll = random.Next(total);
        foreach (var (method, weight) in weights)
        {
            roll -= weight;
            if (roll < 0)
                return method;
        }
        throw new ArgumentException($"No positive layout weight for {preset.ID}.");
    }

    private sealed partial class Builder(StructurePrototype preset, Random random,
        Compartment? primary, ProtoId<ContentTileDefinition> passage, int requiredSlots, StructureMethod method,
        double hallwayWeight)
    {
        private readonly StructurePlan _plan = new()
        {
            Method = method,
            HallwayWeight = method == StructureMethod.Graph ? hallwayWeight : null,
        };
        private readonly HashSet<Vector2i> _inside = new();
        private readonly HashSet<Vector2i> _doors = new();
        private readonly List<Vector2i> _walls = new();
        private readonly List<Compartment> _deck = new();
        private readonly int _x = preset.Size.X / 2;
        private readonly int _y = preset.Size.Y / 2;

        public StructurePlan? Build(BuildingSection? section)
        {
            if (preset.MinRoom < 3 || preset.MaxRoom < preset.MinRoom || preset.Rooms.Length == 0 ||
                preset.Size.X % 2 != 1 || preset.Size.Y % 2 != 1 || preset.Entrances < 1 ||
                preset.Size.X < preset.MinRoom + 2 || preset.Size.Y < preset.MinRoom + 2 ||
                preset.TargetRooms < 0 || preset.Recess < 0 || preset.Impacts < 0 || preset.Workshops < 0 ||
                preset.DamageTileChance is not (>= 0 and <= 1) ||
                preset.DamageTileChance > 0 && preset.DamagedTiles.Length == 0 ||
                preset.AnnexChance is < 0 or > 1 ||
                preset.DoorChance is < 0 or > 1 || preset.ThemeBias is < 0 or > 1 ||
                preset.Workshops > 0 && preset.Stock == null)
                throw new ArgumentException($"Invalid structure dimensions or room settings for {preset.ID}.");

            if (_plan.Method == StructureMethod.Partition)
            {
                Split(-_x + 1, -_y + 1, _x - 1, _y - 1);
                AddEntrances();
                AddAnnexes();
            }
            else if (!BuildHull())
                return null;

            // Construct a single shared wall wherever room interiors meet. Exterior setbacks leave
            // spaces between wings. Building from the room edges avoids filling those spaces.
            foreach (var cell in _inside)
            {
                Wall(cell + Vector2i.Up);
                Wall(cell - Vector2i.Up);
                Wall(cell + Vector2i.Right);
                Wall(cell - Vector2i.Right);
            }

            if (section is { } building)
            {
                CapCorners();
                JoinSection(building);
                if (building.WallsOnly)
                    return _plan;
            }

            var prototypes = IoCManager.Resolve<IPrototypeManager>();
            foreach (var room in _plan.Rooms)
                Furnish(room, prototypes);

            if (section != null)
            {
                FitSectionDoors();
                Windows(indoor: true);
                SupplyRooms();
                return _plan;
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
                var room = _plan.Rooms[random.Next(_plan.Rooms.Count)].Cells;
                Impact(random.Next(2) == 0 ? room[0] : room[^1], random.Next(2, 5));
            }
            CapCorners();

            // Leave exterior approaches open. Fit doors only where both jambs survived the blast.
            if (preset.InteriorDoor is { } door)
            {
                foreach (var cell in _doors)
                {
                    if (_plan.Entrances.Contains(cell) || random.NextDouble() >= preset.DoorChance)
                        continue;
                    var along = _inside.Contains(cell + Vector2i.Up) && _inside.Contains(cell - Vector2i.Up)
                        ? Vector2i.Right : Vector2i.Up;
                    if (!_plan.Fixtures.ContainsKey(cell - along) || !_plan.Fixtures.ContainsKey(cell + along))
                        continue;
                    _plan.Fixtures.Add(cell, door);
                    if (along == Vector2i.Up)
                        _plan.Rotations.Add(cell, Angle.FromDegrees(90));
                }
            }
            foreach (var wall in _walls)
            {
                if (preset.ExteriorWall is { } armor && _plan.Fixtures.ContainsKey(wall) && Exterior(wall))
                    _plan.Fixtures[wall] = armor;
            }
            Windows();
            return _plan;
        }

        private void CapCorners()
        {
            // Close the diagonal corners only after damage. A surviving cap must still have
            // both adjacent wall segments or it would split off as a separate grid.
            // Work from the floor outline so L-shaped rooms get caps on both arms.
            foreach (var cell in _inside)
            {
                if (!_inside.Contains(cell - Vector2i.Right))
                    Cap(cell, -1);
                if (!_inside.Contains(cell + Vector2i.Right))
                    Cap(cell, 1);
            }

            void Cap(Vector2i cell, int dx)
            {
                if (!_inside.Contains(cell - Vector2i.Up))
                    Corner(cell.X + dx, cell.Y - 1, -dx, 1);
                if (!_inside.Contains(cell + Vector2i.Up))
                    Corner(cell.X + dx, cell.Y + 1, -dx, -1);
            }
        }

        private void Wall(Vector2i edge)
        {
            if (_plan.Tiles.TryAdd(edge, passage) && !_doors.Contains(edge))
            {
                _plan.Fixtures.Add(edge, preset.Wall);
                _walls.Add(edge);
            }
        }

        private bool Exterior(Vector2i cell) =>
            !_plan.Tiles.ContainsKey(cell + Vector2i.Up) || !_plan.Tiles.ContainsKey(cell - Vector2i.Up) ||
            !_plan.Tiles.ContainsKey(cell + Vector2i.Right) || !_plan.Tiles.ContainsKey(cell - Vector2i.Right);

        private void Windows(bool indoor = false)
        {
            // Cut one centred bank per straight, unobstructed wall span. The two end posts
            // must survive, and later cargo may not occupy either face of any pane.
            foreach (var cell in _walls)
            {
                var outside = !indoor && Exterior(cell);
                var across = indoor
                    ? (Post(cell - Vector2i.Right) && Post(cell + Vector2i.Right) ? Vector2i.Up : Vector2i.Right)
                    : (_inside.Contains(cell + Vector2i.Up) || _inside.Contains(cell - Vector2i.Up) ? Vector2i.Up : Vector2i.Right);
                var along = new Vector2i(across.Y, across.X);
                bool Post(Vector2i pos) => _plan.Fixtures.TryGetValue(pos, out var item) &&
                    (item == preset.Wall || item == preset.ExteriorWall);
                bool Clear(Vector2i pos) => (indoor ? _plan.Tiles.ContainsKey(pos) : _inside.Contains(pos)) &&
                    !_plan.Fixtures.ContainsKey(pos);
                bool View(Vector2i pos)
                {
                    var a = pos + across;
                    var b = pos - across;
                    if (indoor)
                        return Post(pos) && Clear(a) && Clear(b) && Clear(a + across) && Clear(b - across);
                    return Post(pos) && (outside
                        ? Clear(a) && !_plan.Tiles.ContainsKey(b) || Clear(b) && !_plan.Tiles.ContainsKey(a)
                        : !Exterior(pos) && Clear(a) && Clear(b));
                }

                if (!View(cell) || !Post(cell - along) || View(cell - along))
                    continue;
                var length = 1;
                while (View(cell + along * length))
                    length++;
                if (length < 2 || !Post(cell + along * length) || random.Next(100) >= (outside ? 80 : 45))
                    continue;
                var panes = Math.Min(length, 2 + length % 2);
                var first = cell + along * ((length - panes) / 2);
                var remaining = _plan.Alcoves.Count;
                for (var i = 0; i < panes; i++)
                {
                    var pane = first + along * i;
                    if (_plan.Alcoves.Contains(pane + across)) remaining--;
                    if (_plan.Alcoves.Contains(pane - across)) remaining--;
                }
                if (remaining < requiredSlots)
                    continue;
                var glass = preset.ReinforcedWindow is { } reinforced && (outside || random.Next(2) == 0)
                    ? reinforced : preset.Window;
                for (var i = 0; i < panes; i++)
                {
                    var pane = first + along * i;
                    _plan.Fixtures[pane] = glass;
                    _plan.Alcoves.Remove(pane + across);
                    _plan.Alcoves.Remove(pane - across);
                }
            }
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
            // A truncated Pareto tail occasionally keeps a long hall or oversized workshop intact.
            // Never waive the first split, minimum overlap, or clearance checks.
            var limit = preset.MaxRoom;
            if (length > limit && length < Math.Max(_x, _y) * 2 - 1 && random.Next(4) == 0)
                limit = (int) Math.Min(limit * 2.5, limit / Math.Sqrt(random.NextDouble()));
            if (length < 2 * preset.MinRoom + 1 || length <= limit && random.Next(3) != 0)
            {
                Room(left, bottom, right, top);
                return;
            }

            // Sample wall and hall positions together. A hall needs a wall on each
            // side, two suites along its length and enough depth for workshop stock.
            var start = vertical ? left : bottom;
            var span = Math.Min(width, height);
            var wallPositions = length - 2 * preset.MinRoom;
            var depth = Math.Max(4, preset.MinRoom);
            var available = span >= 2 * preset.MinRoom + 1 ? length - 2 * depth - 2 : 0;
            int Positions(int lanes) => Math.Max(0, available - lanes + 1);
            const int wallWeight = 3;
            var partition = random.Next(wallWeight * wallPositions + Positions(1) + Positions(2) + Positions(3));
            for (var lanes = 1; lanes <= 3; lanes++)
            {
                var positions = Positions(lanes);
                if (partition < positions)
                {
                    Hallway(vertical, start + depth + 1 + partition, lanes, left, bottom, right, top);
                    return;
                }
                partition -= positions;
            }

            var cut = start + preset.MinRoom + partition / wallWeight;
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
            // Join local halls through the divider only where both sides have floor.
            // Long walls get two separate routes, one near each end.
            if (openings.Count >= 7)
            {
                var third = openings.Count / 3;
                Open(0, third);
                Open(openings.Count - third, third);
            }
            else
                Open(0, openings.Count);

            void Open(int index, int count)
            {
                var end = openings.FindIndex(index, count, _hallEnds.Contains);
                _doors.Add(openings[end >= 0 ? end : index + random.Next(count)]);
            }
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

            FillRoom(new(left, bottom), new(right, top));
        }

        private StructureRoom NewRoom(Vector2i min, Vector2i max)
        {
            if (_deck.Count == 0)
            {
                _deck.AddRange(preset.Rooms);
                random.Shuffle(CollectionsMarshal.AsSpan(_deck));
            }
            var type = _deck[^1];
            if (primary != null && _plan.Rooms.Count % 2 == 0)
                type = primary;
            else
                _deck.RemoveAt(_deck.Count - 1);
            var room = new StructureRoom(min, max, type);
            _plan.Rooms.Add(room);
            return room;
        }

        private StructureRoom FillRoom(Vector2i min, Vector2i max, Box2i? cutout = null)
        {
            var room = NewRoom(min, max);
            for (var y = min.Y; y <= max.Y; y++)
            for (var x = min.X; x <= max.X; x++)
            {
                var cell = new Vector2i(x, y);
                if (cutout?.Contains(cell) == true)
                    continue;
                room.Cells.Add(cell);
                _inside.Add(cell);
                _plan.Tiles.Add(cell, room.Type.Floor);
            }
            return room;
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
                // Prefer an exposed end of a hall on this side. Other ends can stop
                // at an internal partition or at a different side of the hull.
                foreach (var end in _hallEnds)
                {
                    if (end.X * step.X + end.Y * step.Y == depth && _doors.Add(end))
                    {
                        _plan.Entrances.Add(end);
                        break;
                    }
                }
                for (var j = 0; _plan.Entrances.Count == i && j < half * 2 - 1; j++)
                {
                    var cell = normal * offset + step * depth;
                    for (var k = 0; k <= preset.Recess; k++, cell -= step)
                    {
                        if (_plan.HallwayTiles.Contains(cell - step))
                            break;
                        if (!_inside.Contains(cell - step))
                            continue;
                        if (_doors.Add(cell))
                            _plan.Entrances.Add(cell);
                        break;
                    }
                    if (++offset >= half) offset = 1 - half;
                }
            }
        }

        private bool TouchesInterior(Vector2i cell)
        {
            bool Free(Vector2i pos) => _inside.Contains(pos) && !_plan.Alcoves.Contains(pos) && !_plan.Fixtures.ContainsKey(pos);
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
                _plan.Rotations.Remove(cell);
                // Tear away exposed hull. Keep interior decking and doorways, so damage can't
                // detach a room or cut the one route to a cache.
                if (!_inside.Contains(cell) && !_doors.Contains(cell) &&
                    (Math.Abs(cell.X) == _x || Math.Abs(cell.Y) == _y))
                    _plan.Tiles.Remove(cell);
                else if (random.NextDouble() < preset.DamageTileChance)
                    _plan.Tiles[cell] = preset.DamagedTiles[random.Next(preset.DamagedTiles.Length)];
            }
        }
    }
}
