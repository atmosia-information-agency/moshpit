using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.Structures;
using Content.Shared.EntityTable;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.SpaceBlock;

public enum WreckKind : byte
{
    Drydock,
    Clinic,
    Armory,
    Solar,
    Freighter,
    SignalBox,
    Checkpoint,
}

public enum WreckSize : byte { Compact, Large, Flagship }

public readonly record struct WreckGuardSpawn(Vector2i Cell, EntProtoId Mob);

/// <summary>Apply SpaceBlock's salvage rules to a generated hull. Local origin stays fixed for towing.</summary>
public sealed class SpaceBlockWreckPlan
{
    public static readonly Vector2i Center = new(7, 7);
    public readonly List<(Vector2i Cell, ProtoId<ContentTileDefinition> Tile)> Tiles = new();
    public readonly List<(Vector2i Cell, EntProtoId Item, int Count)> Contents = new();
    public readonly Dictionary<Vector2i, EntProtoId[]> Packed = new();
    public readonly Dictionary<Vector2i, EntProtoId> Surface = new();
    public readonly Dictionary<Vector2i, Angle> Rotations = new();
    public readonly WreckGuardSpawn[] Guards;
    public readonly int QuarterTurns;

    public SpaceBlockWreckPlan(StructurePrototype preset, WreckSize size, WreckProfile profile, int seed,
        WreckLoot loot, EntityTableSystem tables, int? starterLootSeed = null)
    {
        var random = new Random(seed);
        QuarterTurns = random.Next(4);
        var caches = size switch { WreckSize.Flagship => 7, WreckSize.Large => 4, _ => 2 };
        // Reserve wall space for bulky caches and a canister. Loose bundles contain
        // up to three items. Leave floor for those, cargo, a bonus, guards and supplies.
        var loose = 3 * caches + profile.Cargo.Length + 1 + profile.GuardCount(size) + 2 * preset.Workshops;
        var hull = StructureGenerator.GenerateHull(preset, random.Next(), profile.Room, profile.Stripe, caches + 1, loose);
        foreach (var (cell, angle) in hull.Rotations)
            Rotations.Add(Center + cell, angle);
        foreach (var (cell, tile) in hull.Tiles)
            Tiles.Add((Center + cell, tile));

        // Keep the scanner target clear even when it falls on a shared wall.
        hull.Fixtures.Remove(Vector2i.Zero);
        random.Shuffle(CollectionsMarshal.AsSpan(hull.Rooms));
        foreach (var room in hull.Rooms)
        {
            room.Cells.Remove(Vector2i.Zero);
            random.Shuffle(CollectionsMarshal.AsSpan(room.Cells));
        }

        // Reserve bulky items before dealing loose cargo. Wall alcoves are safe to obstruct.
        var next = 0;
        List<Vector2i> PickRoom(int count, RoomTheme theme = RoomTheme.General, bool bulky = false,
            EntProtoId? supply = null)
        {
            var prefer = (supply != null || theme != RoomTheme.General) && random.NextDouble() < preset.ThemeBias;
            for (var pass = 0; pass <= (prefer ? 1 : 0); pass++)
            for (var i = 0; i < hull.Rooms.Count; i++)
            {
                var room = hull.Rooms[next++ % hull.Rooms.Count];
                if (prefer && pass == 0 && (supply is { } item
                        ? !StructureGenerator.Fits(preset, room, item)
                        : room.Type.Theme != theme))
                    continue;
                if (room.Cells.Count >= count && (!bulky || room.Cells.Exists(hull.Alcoves.Contains)))
                    return room.Cells;
            }
            throw new InvalidOperationException($"No space for {profile.Name} cargo on {preset.ID} seed {seed}.");
        }

        Vector2i TakeAlcove(RoomTheme theme)
        {
            var room = PickRoom(1, theme, true);
            var index = room.FindIndex(hull.Alcoves.Contains);
            var cell = room[index];
            room.RemoveAt(index);
            hull.Alcoves.Remove(cell);
            hull.Fixtures.Remove(cell);
            return Center + cell;
        }

        var lootSeed = starterLootSeed ?? HashCode.Combine(seed, 1);
        var (bonus, canister) = loot.Roll(profile, lootSeed);
        if (canister is { } gas)
            Contents.Add((TakeAlcove(RoomTheme.Industrial), gas, 1));
        var bundles = WreckLoot.RollExtras(tables, profile, HashCode.Combine(lootSeed, 2), caches).ToArray();
        foreach (var bundle in bundles)
        {
            if (bundle.Count == 1)
                Contents.Add((TakeAlcove(profile.Room.Theme), bundle[0], 1));
        }

        var used = profile.Cargo.Select(c => c.Item).Concat(bundles.SelectMany(bundle => bundle)).ToHashSet();
        if (canister is { } cylinder)
            used.Add(cylinder);
        if (bonus is { } rare)
            used.Add(rare);
        StructureGenerator.Stock(hull, preset, HashCode.Combine(lootSeed, 4), used);
        foreach (var (cell, item) in hull.Surface)
            Surface.Add(Center + cell, item);

        var supplies = loot.RollSupplies(profile, HashCode.Combine(lootSeed, 3), preset.Workshops * 6, used);
        var packed = 0;
        foreach (var (cell, contents) in hull.Packed)
        {
            var room = hull.Rooms.First(r => r.Cells.Contains(cell));
            for (var i = 0; i < 4; i++)
                StructureGenerator.Assign(preset, random, room, supplies, packed + i);
            Packed.Add(Center + cell, [.. contents, .. supplies[packed..(packed + 4)]]);
            packed += 4;
        }

        foreach (var room in hull.Rooms)
            room.Cells.RemoveAll(hull.Fixtures.ContainsKey);

        Vector2i Take(List<Vector2i> room)
        {
            var cell = room[^1];
            room.RemoveAt(room.Count - 1);
            return Center + cell;
        }

        foreach (var bundle in bundles)
        {
            if (bundle.Count <= 1)
                continue;
            var room = PickRoom(bundle.Count, profile.Room.Theme);
            foreach (var item in bundle)
                Contents.Add((Take(room), item, 1));
        }
        foreach (var cargo in profile.Cargo)
            Contents.Add((Take(PickRoom(1, profile.Room.Theme)), cargo.Item, random.Next(cargo.Min, cargo.Max + 1)));
        if (bonus is { } special)
            Contents.Add((Take(PickRoom(1, profile.Room.Theme)), special, 1));

        Guards = new WreckGuardSpawn[profile.GuardCount(size)];
        var sharks = size switch { WreckSize.Flagship => 2, WreckSize.Large => random.Next(2), _ => 0 };
        for (var i = 0; i < Guards.Length; i++)
            Guards[i] = new WreckGuardSpawn(Take(PickRoom(1)), i < sharks ? "MoshpitWreckShark" : "MoshpitWreckGuard");

        for (var i = packed; i < supplies.Length; i++)
            Contents.Add((Take(PickRoom(1, supply: supplies[i])), supplies[i], 1));
        foreach (var (cell, item) in hull.Fixtures)
            Contents.Add((Center + cell, item, 1));
    }
}
