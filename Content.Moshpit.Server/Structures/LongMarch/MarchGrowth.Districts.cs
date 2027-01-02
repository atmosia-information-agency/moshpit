using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal sealed partial class MarchGrowth
{
    // Only keep the raster while part of the footprint is beyond the drawn front.
    private readonly Dictionary<int, int[]> _interiors = new();

    public bool IsDistrict(int id) => _rooms[id].District;

    // Give bridge ends and regularly spaced branches first claim to the nearby floor.
    private static bool PreferredFace(MarchPiece piece, Vector2i at, int dir)
    {
        var length = dir % 2 == 0 ? piece.Height : piece.Width;
        var index = dir % 2 == 0 ? at.Y - piece.Y : at.X - piece.X;
        if (piece.Role == MarchRole.Bridge)
            return length <= 2 && index == 0;
        if (piece.Role == MarchRole.Spine && length < 10)
            return index == length / 2;
        if (piece.Pitch == 0)
            return false;
        var count = Math.Max(1, (int) Math.Floor((double) length / piece.Pitch + 0.5));
        var slot = (long) index * count / length;
        return index == (2 * slot + 1) * length / (2 * count);
    }

    private bool TryDistrict(Vector2i at, Vector2i forward, Vector2i side, int parent, MarchLocal local,
        MarchDistricts settings)
    {
        // A 13-tile minimum section leaves room for the largest local room minimum,
        // perimeter walls and a separate one-tile street around the entire building.
        const int minimum = 15;
        for (var i = 1; i < minimum; i++)
        {
            if (_tiles.ContainsKey(at + forward * i))
                return false;
        }

        var draw = new MarchRandom(unchecked((_seed ^ 0x1644cc27) + at.X * 73856093 + at.Y * 19349663));
        int Size() => Math.Clamp((int) Math.Floor(settings.Size * local.Reach * (0.8 + draw.Next() * 0.4) + 0.5) | 1,
            minimum, settings.MaxSize);
        var across = Size();
        var proposal = new MarchProposal(false, across, Size(), -(int) (draw.Next() * across), local.Connection, null);
        var fit = Fit(at, forward, side, proposal);
        // Shrink even dimensions toward the entrance to keep the center on an integer tile.
        var span = (fit.Span - 1) | 1;
        var length = (fit.Length - 1) | 1;
        if (Math.Min(span, length) < minimum)
            return false;
        var a = at + side * Math.Max(1 - span, fit.Start);
        var b = a + forward * (length - 1) + side * (span - 1);
        var origin = Vector2i.ComponentMin(a, b);
        var size = Vector2i.ComponentMax(a, b) - origin + Vector2i.One;
        var inner = size - Vector2i.One * 2;
        var method = PickMethod(settings, draw);
        var density = Math.Clamp(local.Density, 0.5, 1.15);
        if (method is StructureMethod.Graph or StructureMethod.Diffusion)
            density *= 2.0 / 3; // Leave room for graph bridges or a diffusion spine.
        var target = density * _layout.TargetRooms * inner.X * inner.Y / (_layout.Size.X * _layout.Size.Y);
        var minRoom = Math.Clamp(local.MinRoom, 3, 10);
        // GenerateSection takes a prototype. As in Room Lab, supply a transient walls-only
        // layout for this fitted footprint. It has no registered ID or independent content.
#pragma warning disable RA0039
        var layout = new StructurePrototype
        {
            Size = inner,
            TargetRooms = Math.Max(1, (int) Math.Floor(target + 0.5)),
            Entrances = _layout.Entrances,
            MinRoom = minRoom,
            MaxRoom = Math.Max(minRoom, _layout.MaxRoom),
            AnnexChance = _layout.AnnexChance,
            Recess = _layout.Recess,
            LayoutWeights = new() { [method] = 1 },
            Rooms = _layout.Rooms,
            Wall = _layout.Wall,
            Passage = _layout.Passage,
        };
#pragma warning restore RA0039
        var plan = StructureGenerator.GenerateSection(layout, _seed, origin, wallsOnly: true);
        // A cramped section can silently fall back to Partition. Give the ordinary
        // growth proposal its turn without consuming any growth or deck draws.
        if (plan.Method != method)
            return false;
        Build(origin.X, origin.Y, size.X, size.Y, proposal with { Hall = true, Style = local.Style },
            at - forward, parent, plan);
        return true;
    }

    private static StructureMethod PickMethod(MarchDistricts settings, MarchRandom random)
    {
        var total = 0;
        foreach (var weight in settings.Weights.Values)
            total += weight;
        var roll = random.Next() * total;
        foreach (var (method, weight) in settings.Weights)
        {
            roll -= weight;
            if (roll < 0)
                return method;
        }
        throw new InvalidOperationException("Empty district layout pool.");
    }

    // The host reserves the only rectangle in the obstacle index. Its inner rooms
    // own their actual floor tiles, even for irregular hulls and recessed corners.
    private void ImportDistrict(int host, MarchPiece piece, StructurePlan plan)
    {
        var width = piece.Width;
        var height = piece.Height;
        var cells = new int[width * height];
        Array.Fill(cells, host);
        _interiors.Add(host, cells);
        var center = new Vector2i(piece.X + width / 2, piece.Y + height / 2);
        int Index(Vector2i offset) => cells.Length / 2 + offset.Y * width + offset.X;
        foreach (var room in plan.Rooms)
        {
            var id = _rooms.Count;
            var min = room.Cells[0];
            var max = min;
            foreach (var cell in room.Cells)
            {
                min = Vector2i.ComponentMin(min, cell);
                max = Vector2i.ComponentMax(max, cell);
                cells[Index(cell)] = id;
            }
            var origin = center + min;
            var local = Fields.At(origin);
            var card = DealTheme();
            var theme = local.PickTheme(origin.X, origin.Y) ?? card;
            var roomPiece = new MarchPiece(origin.X, origin.Y, max.X - min.X + 1, max.Y - min.Y + 1, theme, piece.Style);
            _rooms.Add(new Room(roomPiece, local.Connection, _rooms[host].Entrance, host));
        }
        foreach (var wall in plan.Fixtures.Keys)
            cells[Index(wall)] = Wall;
        var sw = width + 1;
        var ne = cells.Length - 1 - sw;
        RestoreFrontage(sw, 1, width, width - 2);
        RestoreFrontage(sw, width, 1, height - 2);
        RestoreFrontage(ne, -1, -width, width - 2);
        RestoreFrontage(ne, -width, -1, height - 2);
        for (var y = 1; y < height - 1; y++)
        for (var x = 1; x < width - 1; x++)
        {
            var i = y * width + x;
            if (cells[i] == host && (cells[i - 1] > host || cells[i + 1] > host ||
                cells[i - width] > host || cells[i + width] > host) &&
                !plan.HallwayTiles.Contains(new Vector2i(x - width / 2, y - height / 2)))
                cells[i] = Opening;
        }

        // JoinSection removes strips meant to meet another hull. Rebuild each
        // exposed room face and retain one of its original approaches.
        void RestoreFrontage(int start, int along, int inward, int length)
        {
            Span<int> approaches = stackalloc int[length];
            for (var i = 1; i < length - 1;)
            {
                var id = cells[start + i * along + inward];
                if (id <= host)
                {
                    i++;
                    continue;
                }
                var count = 0;
                while (i < length - 1 && cells[start + i * along + inward] == id)
                {
                    var k = start + i++ * along;
                    if (cells[k] != Wall)
                        approaches[count++] = k;
                    cells[k] = Wall;
                }
                if (count > 0)
                    cells[approaches[count / 2]] = host;
            }
        }
    }
}
