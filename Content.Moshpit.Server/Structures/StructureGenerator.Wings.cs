using System;
using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

public static partial class StructureGenerator
{
    private sealed partial class Builder
    {
        private (Vector2i Min, Vector2i Max)? _hallBounds;

        // Split each side into independent suites. Only the rooms within one suite share
        // direct passages. Its single front door connects it to the common corridor.
        private bool TryHallway()
        {
            if (preset.Entrances < 2 || Math.Min(_x, _y) < preset.MinRoom + 3 ||
                random.NextDouble() >= preset.HallwayChance)
                return false;

            var horizontal = random.Next(2) == 0;
            var length = (horizontal ? _x : _y) - 1;
            var depth = (horizontal ? _y : _x) - 1;
            var along = horizontal ? Vector2i.Right : Vector2i.Up;
            var across = horizontal ? Vector2i.Up : Vector2i.Right;
            // Vary the two wings' depths without putting a bulkhead over the scanner target.
            var offset = depth - preset.MinRoom - 2;
            var center = random.Next(-offset, offset + 1);
            if (Math.Abs(center) == 2)
                center = 0;

            _hallBounds = (along * -length + across * (center - 1), along * length + across * (center + 1));
            for (var i = -length; i <= length; i++)
            for (var lane = -1; lane <= 1; lane++)
            {
                var cell = along * i + across * (center + lane);
                _plan.Hallway.Add(cell);
                _inside.Add(cell);
                _plan.Tiles.Add(cell, lane == 0 ? passage : preset.HallwayTrim ?? preset.Passage);
            }

            for (var sign = -1; sign <= 1; sign += 2)
            {
                var end = along * (sign * (length + 1)) + across * center;
                _doors.Add(end);
                _plan.Entrances.Add(end);
                var wall = center + sign * 2;
                var start = -length;
                while (start <= length)
                {
                    var last = length;
                    if (length - start >= 2 * preset.MinRoom)
                    {
                        var largest = Math.Min(preset.MaxRoom + 2, length - start - preset.MinRoom);
                        last = start + random.Next(preset.MinRoom, largest + 1) - 1;
                    }
                    var min = along * start + across * (sign < 0 ? -depth : wall + 1);
                    var max = along * last + across * (sign < 0 ? wall - 1 : depth);
                    Split(min.X, min.Y, max.X, max.Y);
                    var openings = new List<Vector2i>();
                    for (var i = start; i <= last; i++)
                    {
                        var cell = along * i + across * wall;
                        if (_inside.Contains(cell + across * sign))
                            openings.Add(cell);
                    }
                    _doors.Add(openings[random.Next(openings.Count)]);
                    start = last + 2;
                }
            }
            return true;
        }

        // Partition a corner into a small side room. The original L-shaped room must
        // retain two usable arms, and the new walls must miss every existing approach.
        private void AddAnnexes()
        {
            for (var i = _plan.Rooms.Count - 1; i >= 0; i--)
            {
                var room = _plan.Rooms[i];
                var span = room.Max - room.Min;
                if (span.X < 6 || span.Y < 6 || random.NextDouble() >= preset.AnnexChance)
                    continue;

                var width = random.Next(3, Math.Min(6, span.X - 3) + 1);
                var height = random.Next(3, Math.Min(6, span.Y - 3) + 1);
                var first = random.Next(4);
                for (var n = 0; n < 4; n++)
                {
                    var corner = (first + n) % 4;
                    var dx = (corner & 1) == 0 ? 1 : -1;
                    var dy = (corner & 2) == 0 ? 1 : -1;
                    var origin = new Vector2i(dx > 0 ? room.Min.X : room.Max.X, dy > 0 ? room.Min.Y : room.Max.Y);
                    Vector2i At(int x, int y) => origin + new Vector2i(dx * x, dy * y);
                    if (_doors.Contains(At(width, -1)) || _doors.Contains(At(-1, height)))
                        continue;

                    var opposite = At(width - 1, height - 1);
                    var annex = new StructureRoom(Vector2i.ComponentMin(origin, opposite),
                        Vector2i.ComponentMax(origin, opposite), preset.Rooms[random.Next(preset.Rooms.Length)]);
                    _plan.Rooms.Add(annex);
                    room.Cells.RemoveAll(cell => (cell.X - origin.X) * dx <= width && (cell.Y - origin.Y) * dy <= height);
                    for (var y = 0; y <= height; y++)
                    for (var x = 0; x <= width; x++)
                    {
                        var cell = At(x, y);
                        if (x == width || y == height)
                        {
                            _inside.Remove(cell);
                            _plan.Tiles.Remove(cell);
                            continue;
                        }
                        annex.Cells.Add(cell);
                        _plan.Tiles[cell] = annex.Type.Floor;
                    }
                    _doors.Add(random.Next(2) == 0
                        ? At(width, random.Next(1, height - 1))
                        : At(random.Next(1, width - 1), height));
                    break;
                }
            }
        }
    }
}
