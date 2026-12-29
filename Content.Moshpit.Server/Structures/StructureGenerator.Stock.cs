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
    internal static bool Fits(StructurePrototype preset, StructureRoom room, EntProtoId item) =>
        preset.Stock != null && preset.Stock.Preferences.TryGetValue(room.Type.Theme, out var ids) && ids.Contains(item);

    // Reorder only cards that have already been drawn. Never drop an off-theme item.
    internal static EntProtoId Assign(StructurePrototype preset, Random random, StructureRoom room, EntProtoId[] deck, int index)
    {
        if (random.NextDouble() < preset.ThemeBias)
        {
            var match = Array.FindIndex(deck, index, item => Fits(preset, room, item));
            if (match > index)
                (deck[index], deck[match]) = (deck[match], deck[index]);
        }
        return deck[index];
    }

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
        var slots = rooms.ToDictionary(room => room, room => room.Cells.Where(plan.Alcoves.Contains).ToList());
        var occupied = new HashSet<StructureRoom>();
        var stores = new (Vector2i Cell, StructureRoom Room)[count];
        for (var i = 0; i < count; i++)
        {
            // Prefer a free pair of slots, then spread workshops between compartments.
            // Lacking a matching room must never cost a ship one of its machines.
            var themed = random.NextDouble() < preset.ThemeBias;
            var room = rooms.MaxBy(r => (Math.Min(2, slots[r].Count),
                !occupied.Contains(r), themed && Fits(preset, r, machines[i])))!;
            occupied.Add(room);

            Vector2i Slot(StructureRoom target, Vector2i? near = null)
            {
                var candidates = slots[target];
                random.Shuffle(CollectionsMarshal.AsSpan(candidates));
                var cell = candidates.MinBy(c => (plan.Fixtures.ContainsKey(c),
                    near is { } pos ? Math.Abs(pos.X - c.X) + Math.Abs(pos.Y - c.Y) : 0));
                candidates.Remove(cell);
                plan.Alcoves.Remove(cell);
                return cell;
            }

            var machine = Slot(room);
            plan.Fixtures[machine] = machines[i];
            var storeRoom = slots[room].Count > 0 ? room : rooms.First(r => slots[r].Count > 0);
            var storage = Slot(storeRoom, machine);
            plan.Fixtures[storage] = i % 2 == 0 ? "LockerSteel" : pool.Crates[random.Next(pool.Crates.Length)];
            stores[i] = (storage, storeRoom);
            plan.Packed.Add(storage, [Assign(preset, random, storeRoom, materials, i),
                Assign(preset, random, storeRoom, boards, i)]);
        }

        // Only use worktops that survived both the impacts and cargo placement.
        var tops = new List<(Vector2i Cell, StructureRoom Room)>();
        foreach (var room in rooms)
        foreach (var cell in room.Cells)
        {
            if (plan.Fixtures.TryGetValue(cell, out var id) &&
                (id.Id.StartsWith("Table", StringComparison.Ordinal) || id.Id == "Rack"))
                tops.Add((cell, room));
        }
        random.Shuffle(CollectionsMarshal.AsSpan(tops));
        for (var i = 0; i < count * 2; i++)
        {
            var (storage, room) = stores[i % count];
            var item = i < count ? tools[i] : details[i - count];
            if (tops.Count == 0)
            {
                plan.Packed[storage] = [.. plan.Packed[storage], item];
                continue;
            }
            var themed = random.NextDouble() < preset.ThemeBias;
            var top = tops.MinBy(t => (themed && !Fits(preset, t.Room, item), t.Room != room,
                Math.Abs(storage.X - t.Cell.X) + Math.Abs(storage.Y - t.Cell.Y)));
            plan.Surface.Add(top.Cell, item);
            tops.Remove(top);
        }
    }
}
