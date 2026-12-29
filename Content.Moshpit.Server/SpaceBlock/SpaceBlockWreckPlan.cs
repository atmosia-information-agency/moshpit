using System;
using System.Collections.Generic;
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

/// <summary>Apply SpaceBlock's salvage rules to a generated hull. Local origin stays fixed for towing.</summary>
public sealed class SpaceBlockWreckPlan
{
    public static readonly Vector2i Center = new(7, 7);
    public readonly List<(Vector2i Cell, ProtoId<ContentTileDefinition> Tile)> Tiles = new();
    public readonly List<(Vector2i Cell, EntProtoId Item, int Count)> Contents = new();
    public readonly int QuarterTurns;

    public SpaceBlockWreckPlan(StructurePrototype preset, WreckSize size, WreckProfile profile, int seed,
        WreckLoot loot, EntityTableSystem tables, int? starterLootSeed = null)
    {
        var random = new Random(seed);
        QuarterTurns = random.Next(4);
        var hull = StructureGenerator.Generate(preset, random.Next(), profile.Room, profile.Stripe);
        foreach (var (cell, tile) in hull.Tiles)
            Tiles.Add((Center + cell, tile));

        // The guard spawn and scanner target always have a clear landing, including on shared walls.
        for (var i = 0; i < profile.Guards; i++)
        {
            var spawn = Vector2i.Right * i;
            hull.Fixtures.Remove(spawn);
            hull.Fixtures.Remove(spawn + Vector2i.Up);
            hull.Fixtures.Remove(spawn - Vector2i.Up);
        }

        // Deal each bundle into a different bay before reusing one. Single-item caches may
        // contain large machinery, so give those and canisters a safe wall position first.
        random.Shuffle(CollectionsMarshal.AsSpan(hull.Rooms));
        foreach (var room in hull.Rooms)
        {
            room.RemoveAll(cell => Math.Abs(cell.Y) <= 1 && cell.X >= 0 && cell.X < profile.Guards);
            random.Shuffle(CollectionsMarshal.AsSpan(room));
        }
        var next = 0;
        List<Vector2i> PickRoom(int count, bool bulky)
        {
            for (var i = 0; i < hull.Rooms.Count; i++)
            {
                var room = hull.Rooms[next++ % hull.Rooms.Count];
                if (bulky)
                {
                    var index = room.FindIndex(hull.Alcoves.Contains);
                    if (index < 0)
                        continue;
                    (room[0], room[index]) = (room[index], room[0]);
                    hull.Fixtures.Remove(room[0]);
                    return room;
                }
                room.RemoveAll(hull.Fixtures.ContainsKey);
                if (room.Count >= count)
                    return room;
            }
            throw new InvalidOperationException($"No space for {profile.Name} cargo on {preset.ID} seed {seed}.");
        }

        void Stow(List<Vector2i> room, EntProtoId item, int count = 1)
        {
            Contents.Add((Center + room[0], item, count));
            room.RemoveAt(0);
        }

        var lootSeed = starterLootSeed ?? HashCode.Combine(seed, 1);
        var (bonus, canister) = loot.Roll(profile, lootSeed);
        if (canister is { } gas)
            Stow(PickRoom(1, true), gas);
        var caches = size switch { WreckSize.Flagship => 7, WreckSize.Large => 4, _ => 2 };
        foreach (var bundle in WreckLoot.RollExtras(tables, profile, HashCode.Combine(lootSeed, 2), caches))
        {
            var room = PickRoom(bundle.Count, bundle.Count == 1);
            foreach (var item in bundle)
                Stow(room, item);
        }
        foreach (var cargo in profile.Cargo)
            Stow(PickRoom(1, false), cargo.Item, random.Next(cargo.Min, cargo.Max + 1));
        if (bonus is { } special)
            Stow(PickRoom(1, false), special);
        foreach (var (cell, item) in hull.Fixtures)
            Contents.Add((Center + cell, item, 1));
    }
}
