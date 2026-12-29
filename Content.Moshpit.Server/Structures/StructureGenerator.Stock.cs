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
    // Stock only after damage and mandatory bulky cargo. Keep equipment rolls independent of
    // geometry so paired starter sites get the same equipment in different compartments.
    internal static void Stock(StructurePlan plan, StructurePrototype preset, int seed, HashSet<EntProtoId> used)
    {
        if (preset.Stock is not { } pool || preset.Workshops == 0)
            return;

        var random = new Random(seed);
        EntProtoId[] Deal(EntProtoId[] source, int count)
        {
            var deck = (EntProtoId[]) source.Clone();
            random.Shuffle(deck);
            var result = deck.Where(used.Add).Take(count).ToArray();
            if (result.Length < count)
                throw new InvalidOperationException($"Insufficient distinct workshop supplies for {preset.ID}.");
            return result;
        }

        var count = preset.Workshops;
        var machines = Deal(pool.Machines, count);
        var boards = Deal(pool.Boards, count);
        var tools = Deal(pool.Tools, count);
        var materials = Deal(pool.Materials, count);
        var details = Deal(pool.Details, count);
        var rooms = plan.Rooms.ToArray();
        random.Shuffle(rooms);
        var next = 0;
        for (var i = 0; i < count; i++)
        {
            // Keep each machine and its stock together and visit every room before reusing one.
            var room = rooms[next++ % rooms.Length];
            for (var j = 1; j < rooms.Length && room.Count(plan.Alcoves.Contains) < 2; j++)
                room = rooms[next++ % rooms.Length];

            Vector2i Slot(Vector2i? near = null)
            {
                var candidates = room.Where(plan.Alcoves.Contains).ToArray();
                if (candidates.Length == 0)
                    candidates = plan.Alcoves.ToArray();
                if (candidates.Length == 0)
                    throw new InvalidOperationException($"No safe equipment slot in {preset.ID}, seed {seed}.");
                random.Shuffle(candidates);
                var cell = candidates.MinBy(c => (plan.Fixtures.ContainsKey(c),
                    near is { } pos ? Math.Abs(pos.X - c.X) + Math.Abs(pos.Y - c.Y) : 0));
                plan.Alcoves.Remove(cell);
                return cell;
            }

            var machine = Slot();
            plan.Fixtures[machine] = machines[i];
            var storage = Slot(machine);
            plan.Fixtures[storage] = i % 2 == 0 ? "LockerSteel" : pool.Crates[random.Next(pool.Crates.Length)];
            plan.Packed.Add(storage, [materials[i], boards[i]]);
        }

        // Only use worktops that survived both the impacts and cargo placement.
        var tops = plan.Fixtures.Where(pair => pair.Value.Id.StartsWith("Table", StringComparison.Ordinal) ||
            pair.Value.Id == "Rack").Select(pair => pair.Key).ToList();
        random.Shuffle(CollectionsMarshal.AsSpan(tops));
        var stores = plan.Packed.Keys.ToArray();
        for (var i = 0; i < count * 2; i++)
        {
            var storage = stores[i % count];
            var item = i < count ? tools[i] : details[i - count];
            if (tops.Count == 0)
            {
                plan.Packed[storage] = [.. plan.Packed[storage], item];
                continue;
            }
            var cell = tops.MinBy(c => Math.Abs(storage.X - c.X) + Math.Abs(storage.Y - c.Y));
            plan.Surface.Add(cell, item);
            tops.Remove(cell);
        }
    }
}
