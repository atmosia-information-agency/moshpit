using System;
using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

public static partial class StructureGenerator
{
    private sealed partial class Builder
    {
        private readonly HashSet<Vector2i> _hallEnds = new();

        // The hall replaces a divider in this part of the floor plan. Suites along
        // the same wall have separate front doors and no shared internal passages.
        private void Hallway(bool vertical, int laneStart, int lanes, int left, int bottom, int right, int top)
        {
            var first = vertical ? bottom : left;
            var last = vertical ? top : right;
            Vector2i At(int along, int across) => vertical ? new(across, along) : new(along, across);
            var laneEnd = laneStart + lanes - 1;
            // Align both end openings with the stripe. Either lane can carry it in a double-width hall.
            var stripe = laneStart + (lanes == 2 ? random.Next(2) : lanes / 2);
            _plan.Hallways.Add((At(first, laneStart), At(last, laneEnd)));
            _hallEnds.Add(At(first - 1, stripe));
            _hallEnds.Add(At(last + 1, stripe));
            for (var i = first; i <= last; i++)
            for (var lane = laneStart; lane <= laneEnd; lane++)
            {
                var cell = At(i, lane);
                _plan.HallwayTiles.Add(cell);
                _inside.Add(cell);
                _plan.Tiles.Add(cell, lane == stripe ? passage : preset.HallwayTrim ?? preset.Passage);
            }

            for (var sign = -1; sign <= 1; sign += 2)
            {
                var wall = sign < 0 ? laneStart - 1 : laneEnd + 1;
                var low = sign < 0 ? (vertical ? left : bottom) : wall + 1;
                var high = sign < 0 ? wall - 1 : (vertical ? right : top);
                var start = first;
                while (start <= last)
                {
                    var end = last;
                    if (last - start >= 2 * preset.MinRoom)
                    {
                        var largest = Math.Min(preset.MaxRoom + 2, last - start - preset.MinRoom);
                        end = start + random.Next(preset.MinRoom, largest + 1) - 1;
                    }
                    var min = At(start, low);
                    var max = At(end, high);
                    Split(min.X, min.Y, max.X, max.Y);
                    var openings = new List<Vector2i>();
                    for (var i = start; i <= end; i++)
                    {
                        if (_inside.Contains(At(i, wall + sign)))
                            openings.Add(At(i, wall));
                    }
                    _doors.Add(openings[random.Next(openings.Count)]);
                    start = end + 2;
                }
            }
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
