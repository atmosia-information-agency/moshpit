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
    public readonly WreckGuardSpawn[] Guards;
    public readonly int QuarterTurns;

    public SpaceBlockWreckPlan(StructurePrototype preset, WreckSize size, WreckProfile profile, int seed,
        WreckLoot loot, EntityTableSystem tables, int? starterLootSeed = null)
    {
        var random = new Random(seed);
        QuarterTurns = random.Next(4);
        var hull = StructureGenerator.Generate(preset, random.Next(), profile.Room, profile.Stripe);
        foreach (var (cell, tile) in hull.Tiles)
            Tiles.Add((Center + cell, tile));

        // Keep the scanner target clear even when it falls on a shared wall.
        hull.Fixtures.Remove(Vector2i.Zero);
        random.Shuffle(CollectionsMarshal.AsSpan(hull.Rooms));
        foreach (var room in hull.Rooms)
        {
            room.Remove(Vector2i.Zero);
            random.Shuffle(CollectionsMarshal.AsSpan(room));
        }

        // Reserve bulky items before dealing loose cargo. Wall alcoves are safe to obstruct.
        var next = 0;
        Vector2i? TakeAlcove()
        {
            for (var i = 0; i < hull.Rooms.Count; i++)
            {
                var room = hull.Rooms[next++ % hull.Rooms.Count];
                var index = room.FindIndex(hull.Alcoves.Contains);
                if (index < 0)
                    continue;
                var cell = room[index];
                room.RemoveAt(index);
                hull.Fixtures.Remove(cell);
                return Center + cell;
            }
            return null;
        }

        InvalidOperationException Full() => new($"No space for {profile.Name} cargo on {preset.ID} seed {seed}.");
        var lootSeed = starterLootSeed ?? HashCode.Combine(seed, 1);
        var (bonus, canister) = loot.Roll(profile, lootSeed);
        if (canister is { } gas)
            Contents.Add((TakeAlcove() ?? throw Full(), gas, 1));
        var caches = size switch { WreckSize.Flagship => 7, WreckSize.Large => 4, _ => 2 };
        var bundles = WreckLoot.RollExtras(tables, profile, HashCode.Combine(lootSeed, 2), caches).ToArray();
        foreach (var bundle in bundles)
        {
            if (bundle.Count == 1)
                Contents.Add((TakeAlcove() ?? throw Full(), bundle[0], 1));
        }

        // Reuse the room's existing crates. Add lockers and extra crates only where there is space.
        var stores = size switch { WreckSize.Flagship => 10, WreckSize.Large => 5, _ => 2 };
        var containers = new List<Vector2i>();
        for (var i = 0; i < stores / 2 && TakeAlcove() is { } locker; i++)
        {
            Contents.Add((locker, "LockerSteel", 1));
            containers.Add(locker);
        }
        var crates = hull.Fixtures.Where(pair => pair.Value.Id is "CrateGenericSteel" or "CratePlastic" or
            "CrateEngineering" or "CrateMedical").Select(pair => Center + pair.Key).ToArray();
        random.Shuffle(crates);
        foreach (var existing in crates.Take(stores - containers.Count))
        {
            hull.Alcoves.Remove(existing - Center);
            containers.Add(existing);
        }
        while (containers.Count < stores && TakeAlcove() is { } crate)
        {
            Contents.Add((crate, "CrateGenericSteel", 1));
            containers.Add(crate);
        }

        // Clear out fixtures once, then deal bundles and guard posts around successive rooms.
        foreach (var room in hull.Rooms)
            room.RemoveAll(hull.Fixtures.ContainsKey);
        List<Vector2i> PickRoom(int count)
        {
            for (var i = 0; i < hull.Rooms.Count; i++)
            {
                var room = hull.Rooms[next++ % hull.Rooms.Count];
                if (room.Count >= count)
                    return room;
            }
            throw Full();
        }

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
            var room = PickRoom(bundle.Count);
            foreach (var item in bundle)
                Contents.Add((Take(room), item, 1));
        }
        foreach (var cargo in profile.Cargo)
            Contents.Add((Take(PickRoom(1)), cargo.Item, random.Next(cargo.Min, cargo.Max + 1)));
        if (bonus is { } special)
            Contents.Add((Take(PickRoom(1)), special, 1));

        Guards = new WreckGuardSpawn[profile.GuardCount(size)];
        var sharks = size switch { WreckSize.Flagship => 2, WreckSize.Large => random.Next(2), _ => 0 };
        for (var i = 0; i < Guards.Length; i++)
            Guards[i] = new WreckGuardSpawn(Take(PickRoom(1)), i < sharks ? "MoshpitWreckShark" : "MoshpitWreckGuard");

        var supplies = loot.RollSupplies(profile, HashCode.Combine(lootSeed, 3), stores * 6,
            Contents.Select(o => o.Item).ToHashSet());
        var packed = 0;
        foreach (var cell in containers)
        {
            Packed.Add(cell, supplies[packed..(packed + 4)]);
            packed += 4;
        }
        for (var i = packed; i < supplies.Length; i++)
            Contents.Add((Take(PickRoom(1)), supplies[i], 1));
        foreach (var (cell, item) in hull.Fixtures)
            Contents.Add((Center + cell, item, 1));
    }
}
