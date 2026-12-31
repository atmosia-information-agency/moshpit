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
    private sealed partial class Builder
    {
        private readonly Dictionary<ProtoId<RoomArrangementPrototype>, int> _uses = new();
        private readonly HashSet<Vector2i> _footprint = new();
        private readonly HashSet<Vector2i> _approaches = new();
        private readonly HashSet<Vector2i> _seen = new();
        private readonly Stack<Vector2i> _pending = new();

        private bool Edge(Vector2i cell) => !_footprint.Contains(cell + Vector2i.Up) ||
            !_footprint.Contains(cell - Vector2i.Up) || !_footprint.Contains(cell + Vector2i.Right) ||
            !_footprint.Contains(cell - Vector2i.Right);

        private void Furnish(StructureRoom room, IPrototypeManager prototypes)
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

            var layouts = type.Layouts.ToArray();
            random.Shuffle(layouts);
            // Occasionally borrow an out-of-place group from a different department.
            if (layouts.Length > 0 && preset.BorrowLayouts.Length > 0 &&
                random.NextDouble() < (1 - preset.ThemeBias) * 0.5)
                layouts[0] = preset.BorrowLayouts[random.Next(preset.BorrowLayouts.Length)];
            var budget = 1 + room.Cells.Count / 34;
            IEnumerable<ProtoId<RoomArrangementPrototype>> candidates = layouts.OrderBy(l => _uses.GetValueOrDefault(l));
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
                if (!TryArrange(room, prototypes.Index(layout)))
                    continue;
                _uses[layout] = _uses.GetValueOrDefault(layout) + 1;
                if (++placed >= budget)
                    break;
            }
            if (placed == 0 && layouts.Length > 0 && preset.Nooks.Length > 0)
                TryArrange(room, prototypes.Index(preset.Nooks[random.Next(preset.Nooks.Length)]));

            // These are expendable fittings, never loose loot or empty storage.
            var fixtures = (EntProtoId[]) type.Fixtures.Clone();
            random.Shuffle(fixtures);
            var count = Math.Min(fixtures.Length, Math.Min(reserved, 1 + room.Cells.Count / 16));
            for (var i = 0; i < count; i++)
                _plan.Fixtures.Add(slots[i], fixtures[i]);
        }

        private bool TryArrange(StructureRoom room, RoomArrangementPrototype arrangement)
        {
            var min = room.Min;
            var max = room.Max;
            var group = arrangement.Props;
            var (width, height) = arrangement.Size;
            var start = random.Next(4);
            Span<Vector2i> cells = group.Length <= 64 ? stackalloc Vector2i[group.Length] : new Vector2i[group.Length];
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
                    var (x, y) = group[i].Offset;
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
                    _plan.Fixtures.Add(cells[i], group[i].Entity);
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
