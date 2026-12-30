using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Content.Moshpit.Server.NPC;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.Structures;
using Content.Shared.EntityTable;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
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

public enum WreckSize : byte { Compact, Large, Flagship }

[DataDefinition]
public sealed partial class WreckHull
{
    [DataField(required: true)] public ProtoId<StructurePrototype> Layout;
    [DataField(required: true)] public int Caches;
    [DataField(required: true)] public float GuardChance;
    [DataField(required: true)] public EntProtoId<WreckGuardComponent> Guard;
    [DataField] public int ExtraGuards;
    [DataField] public EntProtoId<WreckGuardComponent>[] Replacements = [];
    [DataField] public float ReplacementChance = 1;
}

public readonly record struct WreckGuardSpawn(Vector2i Cell, EntProtoId<WreckGuardComponent> Mob);

/// <summary>Apply SpaceBlock's salvage rules to a generated hull. Local origin stays fixed for towing.</summary>
public sealed class SpaceBlockWreckPlan
{
    public static readonly Vector2i Center = new(7, 7);
    public readonly List<(Vector2i Cell, ProtoId<ContentTileDefinition> Tile)> Tiles = new();
    public readonly List<(Vector2i Cell, EntProtoId Item, int? Count)> Contents = new();
    public readonly Dictionary<Vector2i, EntProtoId[]> Packed = new();
    public readonly Dictionary<Vector2i, EntProtoId> Surface = new();
    public readonly Dictionary<Vector2i, Angle> Rotations = new();
    public readonly WreckGuardSpawn[] Guards;
    public readonly int QuarterTurns;

    public SpaceBlockWreckPlan(StructurePrototype preset, WreckHull settings, WreckProfile profile, int seed,
        WreckLoot loot, EntityTableSystem tables, bool guarded, int? starterLootSeed = null)
    {
        var random = new Random(seed);
        QuarterTurns = random.Next(4);
        var lootSeed = starterLootSeed ?? HashCode.Combine(seed, 1);
        var (bonus, canister) = loot.Roll(profile, lootSeed);
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var factory = IoCManager.Resolve<IComponentFactory>();
        bool BlocksCrew(EntProtoId item)
        {
            var prototype = prototypes.Index(item);
            if (!prototype.TryComp<PhysicsComponent>(out var physics, factory) || !physics.CanCollide ||
                !prototype.TryComp<FixturesComponent>(out var fixtures, factory))
                return false;
            var (layer, mask) = SharedPhysicsSystem.GetHardCollision(fixtures);
            return (layer & (int) CollisionGroup.MobMask) != 0 || (mask & (int) CollisionGroup.MobLayer) != 0;
        }

        // Reserve wall space for singletons and anything that could obstruct an aisle. Keep the
        // rest of each draw together, even when removing a machine leaves just one loose item.
        var used = profile.Cargo.Select(c => c.Item).ToHashSet();
        var wallItems = new List<EntProtoId>();
        var bundles = new List<List<EntProtoId>>();
        foreach (var draw in WreckLoot.RollExtras(tables, profile, HashCode.Combine(lootSeed, 2), settings.Caches))
        {
            var floor = new List<EntProtoId>();
            foreach (var item in draw)
            {
                used.Add(item);
                if (draw.Count == 1 || BlocksCrew(item))
                    wallItems.Add(item);
                else
                    floor.Add(item);
            }
            if (floor.Count > 0)
                bundles.Add(floor);
        }
        var guardCount = guarded ? profile.GuardCount(settings) : 0;
        var alcoves = wallItems.Count + (canister == null ? 0 : 1);
        var loose = checked(bundles.Sum(bundle => bundle.Count) + profile.Cargo.Length +
            (bonus == null ? 0 : 1) + guardCount + loot.LoosePerWorkshop * preset.Workshops);
        var hull = StructureGenerator.GenerateHull(preset, random.Next(), profile.Room, profile.Stripe, alcoves, loose);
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
            // A bundle can be larger than any one room. Fall back to the remaining floor across rooms.
            if (count > 1)
                return PickRoom(1, theme);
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

        if (canister is { } gas)
            Contents.Add((TakeAlcove(loot.CanisterTheme), gas, null));
        foreach (var item in wallItems)
            Contents.Add((TakeAlcove(profile.Room.Theme), item, null));

        if (canister is { } cylinder)
            used.Add(cylinder);
        if (bonus is { } rare)
            used.Add(rare);
        StructureGenerator.Stock(hull, preset, HashCode.Combine(lootSeed, 4), used);
        foreach (var (cell, item) in hull.Surface)
            Surface.Add(Center + cell, item);

        var supplyCount = checked(preset.Workshops * (loot.PackedPerWorkshop + loot.LoosePerWorkshop));
        var supplies = loot.RollSupplies(profile, HashCode.Combine(lootSeed, 3), supplyCount, used);
        var packed = 0;
        foreach (var (cell, contents) in hull.Packed)
        {
            var room = hull.Rooms.First(r => r.Cells.Contains(cell));
            var end = packed + loot.PackedPerWorkshop;
            for (var i = packed; i < end; i++)
                StructureGenerator.Assign(preset, random, room, supplies, i);
            Packed.Add(Center + cell, [.. contents, .. supplies[packed..end]]);
            packed = end;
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
            var room = PickRoom(bundle.Count, profile.Room.Theme);
            foreach (var item in bundle)
            {
                if (room.Count == 0)
                    room = PickRoom(1, profile.Room.Theme);
                Contents.Add((Take(room), item, null));
            }
        }
        foreach (var cargo in profile.Cargo)
        {
            var cell = Take(PickRoom(1, profile.Room.Theme));
            Contents.Add((cell, cargo.Item, cargo.CountRange is { } range ? random.Next(range.Min, range.Max + 1) : null));
        }
        if (bonus is { } special)
            Contents.Add((Take(PickRoom(1, profile.Room.Theme)), special, null));

        Guards = new WreckGuardSpawn[guardCount];
        // Both teams roll the same encounter even if their hulls differ.
        var replacements = settings.Replacements;
        if (guardCount > 0 && settings.ReplacementChance < 1)
        {
            var encounter = starterLootSeed == null ? random : new Random(HashCode.Combine(lootSeed, 5));
            if (encounter.NextDouble() < 1.0 - settings.ReplacementChance)
                replacements = [];
        }
        for (var i = 0; i < Guards.Length; i++)
            Guards[i] = new WreckGuardSpawn(Take(PickRoom(1)), i < replacements.Length ? replacements[i] : settings.Guard);

        for (var i = packed; i < supplies.Length; i++)
            Contents.Add((Take(PickRoom(1, supply: supplies[i])), supplies[i], null));
        foreach (var (cell, item) in hull.Fixtures)
            Contents.Add((Center + cell, item, null));
    }
}
