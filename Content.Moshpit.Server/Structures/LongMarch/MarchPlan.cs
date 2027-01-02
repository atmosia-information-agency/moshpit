using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

public sealed class MarchSection
{
    public readonly StructurePlan Plan = new();
    public readonly Dictionary<Vector2i, bool> DoorOpen = new();
    public readonly Dictionary<Vector2i, EntProtoId[]> Drops = new();
    public readonly HashSet<(Vector2i At, EntProtoId Entity)> Utilities = new();
    internal readonly List<MarchCircuit> Circuits = new();
    public readonly Dictionary<Vector2i, (EntProtoId<MarchMapComponent> Entity, Angle Rotation)> Displays = new();
    // Wall lights share the adjacent floor cell with furniture, but have their own rotation.
    public readonly Dictionary<Vector2i, (EntProtoId Entity, Angle Rotation)> Lights = new();
}

/// <summary>One continuous plan for the lifetime of a building. Sections only batch materialization.</summary>
public sealed class MarchPlan(int seed, LongMarchPreviewPrototype preset, StructurePrototype layout,
    IPrototypeManager prototypes, IComponentFactory factory)
{
    private readonly MarchWiring? _wiring = preset.Power is { } id && prototypes.Index(id) is { WiringRange: > 0 } powerSettings
        ? new MarchWiring(powerSettings, layout.Size, preset.Furnishing.BaySize, prototypes, factory)
        : null;
    private readonly MarchRoutes? _routes = preset.Detours is { } detours ? new MarchRoutes(detours.Radius) : null;
    private readonly MarchGrowth _growth = new(seed, preset.Architecture, layout);
    private readonly MarchFurniture _furniture = new(seed, preset.Furnishing, layout, prototypes, factory,
        preset.Power is { } power ? prototypes.Index(power) : null);
    internal readonly MarchStockPrototype? Stock = preset.Stock is { } stock ? prototypes.Index(stock) : null;
    internal MarchMaps? Maps => preset.Maps;
    private MarchLights.SpawnMap? _spawnMap;
    // Lighting, wiring and adjacent sections repeatedly inspect the same completed bays.
    // Cache only original plans, never live entities or the results of looting a room.
    private const int RecentBayLimit = 256;
    private readonly Dictionary<(int, Vector2i), MarchBay> _recentBays = new();

    // Bound the neighborhood search so a lone locker never needs a global detour calculation.
    // Chebyshev rings stop at the nearest other room, ignoring hall pieces and reclaimed walls.
    internal double StockChance(Vector2i at, MarchStockPrototype stock)
    {
        var owner = _growth.Tiles[at];
        var room = _growth.Piece(owner);
        var area = (long) room.Width * room.Height;
        var distance = 1;
        while (distance < stock.IsolationRadius && !Neighbor(distance))
            distance++;
        var isolation = stock.IsolationWeight * distance / stock.IsolationRadius +
                        (1 - stock.IsolationWeight) * Math.Clamp(_growth.HallChance(at) / 100, 0, 1);
        var scale = Math.Min(1, stock.SmallRoomArea / (double) area);
        var chance = stock.BaseChance + (stock.IsolatedChance - stock.BaseChance) * isolation * scale;
        return chance + (stock.IsolatedChance - chance) * BonusChance(at);

        bool Neighbor(int r)
        {
            for (var i = -r; i < r; i++)
            {
                if (Other(i, -r) || Other(r, i) || Other(-i, r) || Other(-r, -i))
                    return true;
            }
            return false;
        }

        bool Other(int x, int y)
        {
            var cell = at + new Vector2i(x, y);
            return _growth.Tiles.TryGetValue(cell, out var id) && id > 0 && id != owner &&
                   _growth.Piece(id).Theme >= 0 && !_growth.IsSeam(cell);
        }
    }

    private double BonusChance(Vector2i at) => _routes == null ? 0 :
        preset.Detours!.Chance * _routes.Detour(_growth.Tiles, at);

    // Look up an already visible floor without growing the plan.
    internal MarchMapTile RoomFloor(Vector2i cell) => _growth.Tiles.TryGetValue(cell, out var owner) && owner > 0
        ? MarchSurvey.RoomFloor(_growth, layout, owner)
        : MarchMapTile.Passage;

    public Vector2i SurveyCenter(Vector2i spawn)
    {
        if (_spawnMap?.At == spawn)
            return Vector2i.Zero;

        // Rejection sampling gives each tile in the disk the same chance, including the center.
        // This stream depends only on the original placement, never the order of discoveries.
        var radius = Maps?.MaxOffset ?? 0;
        var random = new MarchRandom(unchecked((seed ^ 0x4af58e21) + spawn.X * 73856093 + spawn.Y * 19349663));
        int Draw() => (int) (random.Next() * (2 * radius + 1)) - radius;
        Vector2i delta;
        do
        {
            delta = new Vector2i(Draw(), Draw());
        } while (delta.X * delta.X + delta.Y * delta.Y > radius * radius);
        return spawn + delta;
    }

    public MarchSurvey Survey(Vector2i origin)
    {
        var maps = Maps ?? throw new InvalidOperationException("This building has no station maps.");
        var bays = new Dictionary<(int, Vector2i), MarchBay>();
        var walls = new MarchPartitions(seed, preset, layout, _growth, (cell, id) => Prop(cell, id, bays));
        var limit = Distance(origin) + maps.Radius + GrowthMargin + BayReach;
        return new MarchSurvey(layout, _growth, walls, origin, maps.Radius, limit);
    }

    // Finish growth beyond every furnishing bay that can affect a door or window. The longest
    // bay side is under 1.5 times the nominal size. Allow for late fronts, wall cleanup and glass.
    private int BayReach => 3 * preset.Furnishing.BaySize;
    private const int GrowthMargin = 12;
    private static int Distance(Vector2i cell) =>
        (int) Math.Ceiling(Math.Sqrt((double) cell.X * cell.X + (double) cell.Y * cell.Y));

    private int RequiredRadius(Vector2i section)
    {
        var center = section * layout.Size;
        var corner = new Vector2i(Math.Abs(center.X), Math.Abs(center.Y)) + layout.Size / 2;
        var furniture = BayReach + 2 * preset.Lighting.Spacing;
        var nearby = Math.Max(Maps?.Separation ?? 0, 2 * (Stock?.IsolationRadius ?? 0));
        if (_wiring != null)
            nearby = Math.Max(nearby, _wiring.Lookahead + BayReach);
        return Distance(corner) + GrowthMargin + Math.Max(preset.Detours?.Radius ?? 0, Math.Max(nearby, furniture));
    }

    /// <summary>Advance the front in seed order. Return a complete section once its surroundings are known.</summary>
    public MarchSection? Advance(Vector2i section, int attempts)
    {
        var radius = RequiredRadius(section);
        _growth.Grow(radius, attempts);
        if (_growth.Radius <= radius)
            return null;
        var result = Section(section);
        _wiring?.Connect(section, result, this);
        return result;
    }

    // A competing APC affects the nearest-source decision even when none of its devices
    // are in view. Only furnish industrial bays for this outer part of the survey.
    internal List<MarchCircuit> Sources(Vector2i section, RoomTheme engineering)
    {
        var center = section * layout.Size;
        var bounds = new Box2i(center - layout.Size / 2, center + layout.Size / 2);
        var bays = new Dictionary<(int, Vector2i), MarchBay>();
        for (var y = bounds.Bottom; y <= bounds.Top; y++)
        for (var x = bounds.Left; x <= bounds.Right; x++)
        {
            var at = new Vector2i(x, y);
            var id = _growth.Tiles[at];
            if (id > 0 && _growth.Piece(id).Theme is >= 0 and var theme && layout.Rooms[theme].Theme == engineering)
                Furniture(at, id, bays);
        }
        var sources = new List<MarchCircuit>();
        foreach (var bay in bays.Values)
        {
            if (bay.Circuit is { } source && bounds.Contains(source.Apc))
                sources.Add(source);
        }
        return sources;
    }

    // Fresh scratch space on each load. The same bay can be queried from either side of a
    // section boundary, including through the line of sight of a window in a neighboring room.
    internal MarchSection Section(Vector2i section, bool survey = false)
    {
        var bays = new Dictionary<(int Id, Vector2i Bay), MarchBay>();
        var center = section * layout.Size;
        var half = layout.Size / 2;
        var result = new MarchSection();
        var plan = result.Plan;
        EntProtoId? Fixture(Vector2i cell, int id) => Prop(cell, id, bays);
        var walls = new MarchPartitions(seed, preset, layout, _growth, Fixture);
        for (var y = -half.Y; y <= half.Y; y++)
        for (var x = -half.X; x <= half.X; x++)
        {
            var offset = new Vector2i(x, y);
            var cell = center + offset;
            if (!_growth.Tiles.TryGetValue(cell, out var owner))
                continue;
            var index = owner > 0 ? _growth.Piece(owner).Theme : -1;
            if (index >= 0)
            {
                var room = layout.Rooms[index];
                var bay = Furniture(cell, owner, bays);
                plan.Tiles.Add(offset, bay?.Floor(cell) ?? room.Floor);
                if (bay == null || !bay.Props.TryGetValue(cell, out var prop))
                    continue;
                plan.Fixtures.Add(offset, prop.Entity);
                plan.Rotations.Add(offset, prop.Rotation);
                continue;
            }

            plan.Tiles.Add(offset, layout.Passage);
            if (owner > 0)
                continue;
            var partition = walls.Partition(cell, owner, out var vertical);
            if (partition == MarchMapTile.Passage)
                continue;
            if (partition == MarchMapTile.Door)
            {
                var door = walls.Door(cell, vertical);
                plan.Fixtures.Add(offset, door.Entity);
                result.DoorOpen.Add(offset, door.Open);
            }
            else
                plan.Fixtures.Add(offset, partition == MarchMapTile.Window ? layout.Window : layout.Wall);
            if (vertical)
                plan.Rotations.Add(offset, Angle.FromDegrees(90));
        }
        // Reserve the same site even when an adjacent section is requested before the origin.
        if (Maps is { } maps)
            _spawnMap ??= MarchLights.FindSpawnMap(maps, half, _growth, walls.Solid, Fixture);
        MarchLights.Place(seed, preset, layout, _growth, center, result, walls.Solid, Fixture, _spawnMap);

        // The entire bay chooses its equipment and supply roll. Each section materializes its share.
        var bounds = new Box2i(center - half, center + half);
        foreach (var ((id, _), bay) in bays)
        {
            if (bay.Circuit != null)
                result.Circuits.Add(bay.Circuit);
            if (survey)
                continue;
            foreach (var (at, entity) in bay.Utilities)
            {
                if (bounds.Contains(at))
                    result.Utilities.Add((at - center, entity));
            }
            var room = layout.Rooms[_growth.Piece(id).Theme];
            if (RollLoot(bay.Props, room.Theme, bounds) is { } drop)
                result.Drops.Add(drop.At - center, drop.Items);
        }
        return result;
    }

    private EntProtoId? Prop(Vector2i cell, int id, Dictionary<(int, Vector2i), MarchBay> bays) =>
        Furniture(cell, id, bays)?.Props.TryGetValue(cell, out var prop) == true ? prop.Entity : (EntProtoId?) null;

    private MarchBay? Furniture(Vector2i cell, int id, Dictionary<(int, Vector2i), MarchBay> bays)
    {
        if (_growth.IsSeam(cell))
            return null;
        var bay = _furniture.Bay(_growth.Piece(id), cell);
        if (bay == Vector2i.DownLeft)
            return null;
        var key = (id, bay);
        if (!bays.TryGetValue(key, out var contents))
        {
            if (!_recentBays.TryGetValue(key, out contents))
            {
                if (_recentBays.Count >= RecentBayLimit)
                    _recentBays.Clear();
                contents = _furniture.Furnish(_growth, id, cell);
                _recentBays.Add(key, contents);
            }
            bays.Add(key, contents);
        }
        return contents;
    }

    // Every eligible surface gets a chance, but keep only the lowest roll in a furnishing bay.
    // Consider the whole bay even when neighboring sections stream in separately.
    private (Vector2i At, EntProtoId[] Items)? RollLoot(
        Dictionary<Vector2i, (EntProtoId Entity, Angle Rotation)> props, RoomTheme theme, Box2i bounds)
    {
        if (layout.Supplies == null)
            return null;
        var best = 1.0;
        var at = Vector2i.Zero;
        MarchRandom? random = null;
        foreach (var (cell, prop) in props)
        {
            if (!layout.Supplies.Worktops.Contains(prop.Entity))
                continue;
            var candidate = new MarchRandom(unchecked(seed ^ cell.X * 73856093 ^ cell.Y * 19349663 ^ 0x4ab6745));
            var score = candidate.Next();
            if (score >= best)
                continue;
            best = score;
            random = candidate;
            at = cell;
        }
        if (random == null || !bounds.Contains(at))
            return null;

        // The extra roll can rescue an otherwise empty bay. Never replace a normal bundle.
        EntProtoId[] items = [];
        if (best < preset.LootChance && preset.Loot.TryGetValue(theme, out var drops))
        {
            // Keep the detour stream independent of the two new pools, including changes
            // to their weights. The coordinate salts match the Room Lab survey.
            if (preset.Finds is { } finds)
            {
                var site = unchecked(seed ^ at.X * 73856093 ^ at.Y * 19349663 ^ 0x4ab6745);
                var bundle = new MarchRandom(site ^ 0x657ee24d);
                var bonus = new MarchRandom(site ^ 0x179ced2f);
                if (bundle.Next() < finds.AlternativeChance && finds.Alternatives.TryGetValue(theme, out var alternatives))
                    drops = alternatives;
                items = Pick(bundle, drops);
                if (bonus.Next() < finds.JackpotChance)
                    items = [.. items, .. Pick(bonus, finds.Jackpots)];
                random.Next(); // The original bundle draw precedes the detour check.
            }
            else
                items = Pick(random, drops);
        }
        if (preset.Detours?.Loot.TryGetValue(theme, out var rewards) == true && random.Next() < BonusChance(at))
            items = [.. items, .. Pick(random, rewards)];
        return items.Length == 0 ? null : (at, items);
    }

    private static EntProtoId[] Pick(MarchRandom random, MarchDrop[] drops)
    {
        var total = 0;
        foreach (var entry in drops)
            total += entry.Weight;
        var roll = (int)(random.Next() * total);
        foreach (var entry in drops)
        {
            roll -= entry.Weight;
            if (roll < 0)
                return entry.Items;
        }
        throw new InvalidOperationException("Empty March loot pool.");
    }
}
