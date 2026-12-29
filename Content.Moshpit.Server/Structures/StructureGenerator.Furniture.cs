using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures;

public static partial class StructureGenerator
{
    // Quarter turns from south. Rotate the footprints and the chairs together.
    private readonly record struct Prop(int X, int Y, EntProtoId Id, int Facing = 0);

    private static readonly Dictionary<RoomArrangement, Prop[]> Arrangements = new()
    {
        // Adapted from the Snowy Labs atlas, see docs/structures.md for source rooms.
        [RoomArrangement.Mess] = [new(0, 0, "Chair", 1), new(1, 0, "Table"), new(2, 0, "Chair", 3), new(1, 1, "Chair")],
        [RoomArrangement.Games] = [new(0, 1, "TableGlass"), new(1, 1, "ChairFolding", 3), new(0, 0, "ChairFolding", 2)],
        [RoomArrangement.Dispatch] = [new(0, 1, "Table"), new(1, 1, "Table"), new(2, 1, "Table"), new(1, 0, "Table"),
            new(0, 0, "ChairOfficeDark", 2), new(2, 0, "ChairOfficeDark", 2)],
        [RoomArrangement.Booth] = [new(0, 0, "ComfyChair", 1), new(1, 0, "TableCarpet"), new(2, 0, "ComfyChair", 3)],
        [RoomArrangement.Console] = [new(0, 0, "Table"), new(1, 0, "Table"), new(2, 0, "Table"),
            new(0, 1, "Table"), new(1, 1, "ChairOfficeLight"), new(2, 1, "Table")],
        [RoomArrangement.Waiting] = [new(0, 0, "Chair"), new(1, 0, "PottedPlant19"), new(2, 0, "Chair")],
        [RoomArrangement.Parts] = [new(0, 0, "Table"), new(0, 1, "Rack"), new(0, 3, "TableReinforced"), new(0, 4, "Rack"),
            new(2, 0, "Rack"), new(2, 1, "TableReinforced"), new(2, 3, "Rack"), new(2, 4, "Table")],
        [RoomArrangement.Sorting] = [new(0, 0, "TableWood"), new(1, 0, "TableWood"), new(0, 2, "Rack"), new(1, 2, "Rack")],
        [RoomArrangement.Ward] = [new(0, 0, "Bed"), new(2, 0, "Bed"), new(1, 1, "TableGlass"), new(1, 2, "Stool")],
        [RoomArrangement.Triage] = [new(0, 0, "Bed"), new(0, 1, "Table"), new(1, 1, "ChairOfficeLight", 3)],
        [RoomArrangement.Armory] = [new(0, 0, "Rack"), new(1, 0, "TableReinforced"), new(2, 0, "TableReinforced"), new(0, 1, "Rack")],
        [RoomArrangement.Workshop] = [new(0, 0, "Rack"), new(1, 0, "Table"), new(2, 0, "Table"), new(2, 1, "Stool")],
        [RoomArrangement.Office] = [new(0, 0, "ChairOfficeDark", 2), new(0, 1, "TableWood"), new(1, 1, "TableWood"), new(1, 2, "PottedPlant19")],
        [RoomArrangement.Solar] = [new(0, 0, "SolarPanel"), new(1, 0, "SolarPanel"), new(3, 0, "SolarPanel"), new(4, 0, "SolarPanel")],
        [RoomArrangement.Gallery] = [new(0, 0, "TableReinforced"), new(1, 0, "TableReinforced"), new(0, 3, "TargetHuman")],
        [RoomArrangement.Dining] = [new(0, 0, "ChairWood", 1), new(1, 0, "TableWood"), new(2, 0, "ChairWood", 3),
            new(0, 1, "ChairWood", 1), new(1, 1, "TableWood"), new(2, 1, "ChairWood", 3)],
    };

    // Short workstations for cabins too narrow for their room's full arrangement.
    private static readonly Prop[][] Nooks =
    [
        [new(0, 0, "Table"), new(1, 0, "Rack")],
        [new(0, 0, "ChairOfficeLight", 1), new(1, 0, "TableWood")],
        [new(0, 0, "TableGlass"), new(1, 0, "Stool")],
    ];

    private sealed partial class Builder
    {
        private static readonly RoomArrangement[] AllLayouts = Enum.GetValues<RoomArrangement>();
        private readonly Dictionary<RoomArrangement, int> _uses = new();
        private readonly HashSet<Vector2i> _footprint = new();
        private readonly HashSet<Vector2i> _approaches = new();
        private readonly HashSet<Vector2i> _seen = new();
        private readonly Stack<Vector2i> _pending = new();

        private bool Edge(Vector2i cell) => !_footprint.Contains(cell + Vector2i.Up) ||
            !_footprint.Contains(cell - Vector2i.Up) || !_footprint.Contains(cell + Vector2i.Right) ||
            !_footprint.Contains(cell - Vector2i.Right);

        private void Furnish(StructureRoom room)
        {
            var type = room.Type;
            var min = room.Min;
            var max = room.Max;
            _footprint.Clear();
            _footprint.UnionWith(room.Cells);
            _approaches.Clear();
            var slots = new List<Vector2i>();
            var trim = random.Next(3) != 0;
            foreach (var cell in room.Cells)
            {
                var dx = Math.Min(cell.X - min.X, max.X - cell.X);
                var dy = Math.Min(cell.Y - min.Y, max.Y - cell.Y);
                if (!Edge(cell))
                    continue;
                if (trim && type.Trim is { } edge)
                    _plan.Tiles[cell] = edge;
                if (_doors.Contains(cell + Vector2i.Up) || _doors.Contains(cell - Vector2i.Up) ||
                    _doors.Contains(cell + Vector2i.Right) || _doors.Contains(cell - Vector2i.Right))
                    _approaches.Add(cell);
                else if (dx + dy != 1 && cell != Vector2i.Zero)
                    slots.Add(cell);
            }

            // Reserve a share of the wall for salvage. Blocking every possible position
            // would leave almost no room for a desk in the smaller compartments.
            random.Shuffle(CollectionsMarshal.AsSpan(slots));
            var share = (requiredSlots + _plan.Rooms.Count - 1) / _plan.Rooms.Count;
            var reserved = Math.Min(slots.Count, Math.Max(2 + room.Cells.Count / 16, share));
            for (var i = 0; i < reserved; i++)
                _plan.Alcoves.Add(slots[i]);

            // The tips of an L can be narrower than the bounding rectangle suggests.
            if (room.Cells.Count != (max.X - min.X + 1) * (max.Y - min.Y + 1))
            {
                while (reserved > 0 && !Accessible(room))
                    _plan.Alcoves.Remove(slots[--reserved]);
            }

            var layouts = (RoomArrangement[]) type.Layouts.Clone();
            random.Shuffle(layouts);
            // Occasionally borrow an out-of-place group from a different department.
            if (layouts.Length > 0 && random.NextDouble() < (1 - preset.ThemeBias) * 0.5)
                layouts[0] = AllLayouts[random.Next(AllLayouts.Length)];
            var budget = 1 + room.Cells.Count / 34;
            IEnumerable<RoomArrangement> candidates = layouts.OrderBy(l => _uses.GetValueOrDefault(l));
            // A hall can outgrow its department's catalogue. Give other departments a bay
            // each before repeating a group or leaving the rest of the hall empty.
            if (room.Cells.Count > preset.MaxRoom * preset.MaxRoom && layouts.Length > 0 && budget > layouts.Length)
            {
                var extra = preset.Rooms.SelectMany(r => r.Layouts).Except(layouts).ToArray();
                random.Shuffle(extra);
                candidates = candidates.Concat(extra);
            }
            var placed = 0;
            foreach (var layout in candidates.Distinct())
            {
                if (!TryArrange(room, Arrangements[layout]))
                    continue;
                _uses[layout] = _uses.GetValueOrDefault(layout) + 1;
                if (++placed >= budget)
                    break;
            }
            if (placed == 0 && layouts.Length > 0)
                TryArrange(room, Nooks[random.Next(Nooks.Length)]);

            // These are expendable fittings, never loose loot or empty storage.
            var fixtures = (EntProtoId[]) type.Fixtures.Clone();
            random.Shuffle(fixtures);
            var count = Math.Min(fixtures.Length, Math.Min(reserved, 1 + room.Cells.Count / 16));
            for (var i = 0; i < count; i++)
                _plan.Fixtures.Add(slots[i], fixtures[i]);
        }

        private bool TryArrange(StructureRoom room, Prop[] group)
        {
            var min = room.Min;
            var max = room.Max;
            var width = 1;
            var height = 1;
            foreach (var prop in group)
            {
                width = Math.Max(width, prop.X + 1);
                height = Math.Max(height, prop.Y + 1);
            }

            var start = random.Next(4);
            Span<Vector2i> cells = stackalloc Vector2i[group.Length];
            for (var trial = 0; trial < 16; trial++)
            {
                var rotation = (start + trial) % 4;
                var w = rotation % 2 == 0 ? width : height;
                var h = rotation % 2 == 0 ? height : width;
                var margin = trial < 4 ? 1 : 0;
                if (max.X - min.X + 1 < w + margin * 2 || max.Y - min.Y + 1 < h + margin * 2)
                    continue;
                var origin = new Vector2i(random.Next(min.X + margin, max.X - w + 2 - margin),
                    random.Next(min.Y + margin, max.Y - h + 2 - margin));
                var free = true;
                for (var i = 0; i < group.Length; i++)
                {
                    var (x, y, _, _) = group[i];
                    var offset = rotation switch
                    {
                        0 => new Vector2i(x, y),
                        1 => new Vector2i(height - 1 - y, x),
                        2 => new Vector2i(width - 1 - x, height - 1 - y),
                        _ => new Vector2i(y, width - 1 - x),
                    };
                    cells[i] = origin + offset;
                    if (!_footprint.Contains(cells[i]) || cells[i] == Vector2i.Zero || _approaches.Contains(cells[i]) ||
                        _plan.Alcoves.Contains(cells[i]) || _plan.Fixtures.ContainsKey(cells[i]))
                    {
                        free = false;
                        break;
                    }
                }
                if (!free)
                    continue;

                for (var i = 0; i < group.Length; i++)
                    _plan.Fixtures.Add(cells[i], group[i].Id);
                if (!Accessible(room))
                {
                    foreach (var cell in cells)
                        _plan.Fixtures.Remove(cell);
                    continue;
                }
                for (var i = 0; i < group.Length; i++)
                    _plan.Rotations.Add(cells[i], Angle.FromDegrees(90 * ((rotation + group[i].Facing) % 4)));

                if (room.Type.Accent is { } accent)
                {
                    // A work mat, including its aisle, ties separate machines and chairs together.
                    var border = random.Next(2);
                    for (var y = Math.Max(min.Y + 1, origin.Y - border); y <= Math.Min(max.Y - 1, origin.Y + h - 1 + border); y++)
                    for (var x = Math.Max(min.X + 1, origin.X - border); x <= Math.Min(max.X - 1, origin.X + w - 1 + border); x++)
                    {
                        var cell = new Vector2i(x, y);
                        if (_footprint.Contains(cell) && !Edge(cell))
                            _plan.Tiles[cell] = accent;
                    }
                }
                return true;
            }
            return false;
        }

        // Treat every future cargo slot as occupied. All remaining floor must connect and each
        // fitting needs a reachable face even when every available alcove gets a bulky machine.
        private bool Accessible(StructureRoom room)
        {
            _seen.Clear();
            _pending.Push(room.Cells.Find(_approaches.Contains));
            while (_pending.TryPop(out var cell))
            {
                if (!_footprint.Contains(cell) ||
                    _plan.Alcoves.Contains(cell) || _plan.Fixtures.ContainsKey(cell) || !_seen.Add(cell))
                    continue;
                _pending.Push(cell + Vector2i.Up);
                _pending.Push(cell - Vector2i.Up);
                _pending.Push(cell + Vector2i.Right);
                _pending.Push(cell - Vector2i.Right);
            }
            foreach (var cell in room.Cells)
            {
                if (_seen.Contains(cell))
                    continue;
                if (!_plan.Alcoves.Contains(cell) && !_plan.Fixtures.ContainsKey(cell))
                    return false;
                if (!_seen.Contains(cell + Vector2i.Up) && !_seen.Contains(cell - Vector2i.Up) &&
                    !_seen.Contains(cell + Vector2i.Right) && !_seen.Contains(cell - Vector2i.Right))
                    return false;
            }
            return true;
        }
    }
}
