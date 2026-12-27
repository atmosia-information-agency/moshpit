using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Content.Shared.Maps;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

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

[DataDefinition]
public sealed partial class WreckProfile
{
    [DataField(required: true)] public string Name = string.Empty;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Deck;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Stripe;
    [DataField(required: true)] public EntProtoId[] Fixtures = [];
    [DataField(required: true)] public WreckCargo[] Cargo = [];
    [DataField(required: true)] public EntProtoId[] Extras = [];
    [DataField(required: true)] public EntProtoId[] Rare = [];
    [DataField] public int Guards = 1;
}

[DataDefinition]
public sealed partial class WreckCargo
{
    [DataField(required: true)] public EntProtoId Item;
    [DataField] public int Min = 1;
    [DataField] public int Max = 1;
}

[DataDefinition]
public sealed partial class WreckLoot
{
    [DataField(required: true)] public EntProtoId[] Jackpots = [];
    [DataField(required: true)] public EntProtoId[] Canisters = [];

    public (EntProtoId? Bonus, EntProtoId? Canister) Roll(WreckProfile profile, int seed)
    {
        var random = new Random(seed);
        var tier = random.Next(100);
        EntProtoId? canister = random.Next(2) == 0 ? Canisters[random.Next(Canisters.Length)] : (EntProtoId?) null;
        EntProtoId? bonus = tier switch
        {
            < 3 => Jackpots[random.Next(Jackpots.Length)],
            < 28 => profile.Rare[random.Next(profile.Rare.Length)],
            _ => (EntProtoId?) null,
        };
        return (bonus, canister);
    }
}

/// <summary>One grid chunk per wreck. All random choices use the site's own seed.</summary>
public sealed class SpaceBlockWreckPlan
{
    public static readonly Vector2i Center = new(7, 7);
    public readonly List<(Vector2i Cell, ProtoId<ContentTileDefinition> Tile)> Tiles = new();
    public readonly List<(Vector2i Cell, EntProtoId Item, int Count)> Contents = new();
    public readonly int QuarterTurns;

    public SpaceBlockWreckPlan(WreckKind kind, WreckProfile profile, int seed,
        (EntProtoId? Bonus, EntProtoId? Canister) loot)
    {
        var random = new Random(seed);
        QuarterTurns = random.Next(4);
        var length = random.Next(kind == WreckKind.Drydock ? 5 : 4, 7);
        var beam = random.Next(4, 7);
        var breach = random.Next(-length + 1, length);
        var tornSide = random.Next(2) == 0 ? 1 : -1;
        var slots = new List<Vector2i>();
        var fittings = new List<Vector2i>();

        // Each section overlaps the next along the spine (or the two continuous dock rails).
        // Cut damage from the outside so a missing tile cannot split off an orphan grid.
        for (var y = -length; y <= length; y++)
        {
            var row = Math.Abs(y);
            var width = kind switch
            {
                WreckKind.Drydock => y > 0 ? beam : Math.Min(beam, 2 + length - row),
                WreckKind.Clinic => row <= 1 ? beam : row == length ? 1 : 2,
                WreckKind.Armory => Math.Min(beam, length - row + 2),
                WreckKind.Solar => row is 2 or 3 ? beam : 2,
                WreckKind.Freighter => y == length ? 1 : row % 3 == 2 ? 2 : beam,
                WreckKind.SignalBox => row >= 2 ? beam : 2,
                WreckKind.Checkpoint => row >= length - 2 ? beam : 1,
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
            var rails = kind == WreckKind.Drydock && y > 0;
            var minimum = rails ? beam - 1 : 1;
            int Edge(int side) => Math.Max(minimum, width - (side == tornSide && Math.Abs(y - breach) <= 1
                ? random.Next(1, 3) : random.Next(5) == 0 ? 1 : 0));
            // The signal box has offset wings on opposite sides of its central passage.
            var left = kind == WreckKind.SignalBox && y >= 2 ? -1 : -Edge(-1);
            var right = kind == WreckKind.SignalBox && y <= -2 ? 1 : Edge(1);
            for (var x = left; x <= right; x++)
            {
                if (rails && Math.Abs(x) < beam - 2)
                    continue;
                var cell = Center + new Vector2i(x, y);
                var edge = x == left || x == right;
                var aisle = Math.Abs(x) == 1 && !rails;
                var torn = edge && !aisle && Math.Sign(x) == tornSide && Math.Abs(y - breach) <= 1;
                var stripe = x == 0 || y == 0 || rails && Math.Abs(x) == beam - 2;
                ProtoId<ContentTileDefinition> tile = stripe ? profile.Stripe : profile.Deck;
                if (torn)
                    tile = random.Next(2) == 0 ? "Lattice" : "PlatingDamaged";
                else if (!stripe && random.Next(7) == 0)
                    tile = "FloorSteelDamaged";
                Tiles.Add((cell, tile));

                // Keep both axes and the inner edge of each dock rail clear for boarding.
                if (stripe || torn)
                    continue;
                if (aisle)
                    slots.Add(cell);
                else if (kind == WreckKind.Solar && row is 2 or 3 && Math.Abs(x) > 2)
                    Contents.Add((cell, "SolarPanel", 1));
                else if (edge && random.Next(4) != 0)
                {
                    var wall = random.Next(6) switch { 0 => "GrilleBroken", 1 => "Window", _ => "WallSolidRust" };
                    Contents.Add((cell, wall, 1));
                }
                else
                    fittings.Add(cell);
            }
        }

        // Aisles border the clear spine, so even the narrowest drydock has ten reachable
        // cargo positions. Keep bulky machines and broken furniture in the outer bays.
        random.Shuffle(CollectionsMarshal.AsSpan(fittings));
        var fixtureCount = Math.Min(fittings.Count, random.Next(4, 8));
        for (var i = 0; i < fixtureCount; i++)
            Contents.Add((fittings[i], profile.Fixtures[i % profile.Fixtures.Length], 1));

        random.Shuffle(CollectionsMarshal.AsSpan(slots));
        var index = 0;
        foreach (var cargo in profile.Cargo)
            Contents.Add((slots[index++], cargo.Item, random.Next(cargo.Min, cargo.Max + 1)));
        if (loot.Bonus is { } bonus)
            Contents.Add((slots[index++], bonus, 1));
        if (loot.Canister is { } canister)
            Contents.Add((slots[index++], canister, 1));
        var extras = (EntProtoId[]) profile.Extras.Clone();
        random.Shuffle(extras);
        var extra = Math.Min(random.Next(2, 5), extras.Length);
        for (var i = 0; i < extra && index < slots.Count; i++)
            Contents.Add((slots[index++], extras[i], 1));
    }
}
