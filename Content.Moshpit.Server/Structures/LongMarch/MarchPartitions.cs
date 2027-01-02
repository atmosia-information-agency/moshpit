using System;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>One set of door and window rules for materialized sections and survey drawings.</summary>
internal sealed class MarchPartitions(int seed, LongMarchPreviewPrototype preset, StructurePrototype layout,
    MarchGrowth growth, Func<Vector2i, int, EntProtoId?> prop)
{
    public bool Solid(Vector2i cell) => Wall(cell) && !Window(cell, out _);

    public MarchMapTile Partition(Vector2i cell, int owner, out bool vertical)
    {
        if (owner == 0)
            return Window(cell, out vertical) ? MarchMapTile.Window : MarchMapTile.Wall;

        vertical = false;
        foreach (var along in Axes)
        {
            if (!Wall(cell - along) || !Wall(cell + along))
                continue;
            var across = new Vector2i(along.Y, along.X);
            var junction = Corridor(cell - across) && Corridor(cell + across);
            var chance = junction ? preset.Doors?.JunctionChance ?? 0 : layout.DoorChance;
            if (chance > 0 && chance < 1)
            {
                var bias = growth.Fields.At(cell).Doors;
                chance += bias * (bias > 0 ? 1 - chance : chance);
            }
            if (preset.Doors == null && layout.InteriorDoor == null || Roll(cell) >= chance ||
                !Clear(cell - across) || !Clear(cell + across))
                continue;
            vertical = along == Vector2i.Up;
            return MarchMapTile.Door;
        }
        return MarchMapTile.Passage;
    }

    public (EntProtoId Entity, bool Open) Door(Vector2i cell, bool vertical)
    {
        if (preset.Doors is not { } doors)
            return (layout.InteriorDoor!.Value, false);

        // Roll separately from placement and before picking a style so changing the pools
        // cannot move openings or change which ones are passable. Prefer a room over a hall.
        var random = new MarchRandom(unchecked(seed ^ cell.X * 73856093 ^ cell.Y * 63826361 ^ 0x4d013a));
        var open = random.Next() < doors.OpenChance;
        var pool = doors.Utility;
        if (random.Next() >= doors.UtilityChance)
        {
            var across = vertical ? Vector2i.Right : Vector2i.Up;
            if (random.Next() < 0.5)
                across = -across;
            var theme = Theme(cell + across) ?? Theme(cell - across);
            if (theme is { } room && doors.Department.TryGetValue(room, out var department))
                pool = department;
        }
        return (pool[(int) (random.Next() * pool.Length)], open);

        RoomTheme? Theme(Vector2i side)
        {
            var owner = growth.Tiles[side]; // Partition checked both approaches.
            return owner > 0 && growth.Piece(owner).Theme is >= 0 and var index ? layout.Rooms[index].Theme : null;
        }
    }

    private bool Window(Vector2i cell, out bool vertical)
    {
        foreach (var along in Axes)
        {
            var position = along.X == 1 ? cell.X : cell.Y;
            var pane = (position % 3 + 3) % 3;
            var first = cell - along * pane;
            var across = new Vector2i(along.Y, along.X);
            if (pane == 2 || !Wall(first - along) || !Wall(first + along * 2) ||
                Roll(first) * 100 >= growth.WindowChance(first, along, across) ||
                !Pane(first, across) || !Pane(first + along, across))
                continue;
            vertical = along == Vector2i.Up;
            return true;
        }
        vertical = false;
        return false;
    }

    private bool Clear(Vector2i cell) => growth.Tiles.TryGetValue(cell, out var id) && id != 0 &&
        (id < 0 || growth.Piece(id).Theme < 0 || prop(cell, id) == null);

    private bool Pane(Vector2i cell, Vector2i across) => Wall(cell) && Clear(cell - across) && Clear(cell + across) &&
        Clear(cell - across * 2) && Clear(cell + across * 2) &&
        (preset.CorridorWindows || !Corridor(cell - across) || !Corridor(cell + across));

    private static readonly Vector2i[] Axes = [Vector2i.Right, Vector2i.Up];

    private bool Wall(Vector2i cell) => growth.Tiles.TryGetValue(cell, out var id) && id == 0;

    private bool Hall(Vector2i cell) => growth.Tiles.TryGetValue(cell, out var id) && id > 0 && growth.Piece(id).Theme < 0;

    private bool Corridor(Vector2i cell)
    {
        if (!growth.Tiles.TryGetValue(cell, out var id))
            return false;
        if (id >= 0)
            return id > 0 && growth.Piece(id).Theme < 0;
        return Hall(cell - Vector2i.Right) && Hall(cell + Vector2i.Right) ||
               Hall(cell - Vector2i.Up) && Hall(cell + Vector2i.Up);
    }

    private double Roll(Vector2i cell) =>
        new MarchRandom(unchecked(seed ^ cell.X * 83492791 ^ cell.Y * 63826361)).Next();
}
