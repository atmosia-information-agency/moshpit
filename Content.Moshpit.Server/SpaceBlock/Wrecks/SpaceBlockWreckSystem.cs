using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.GameTicking;
using Content.Server.Stack;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Light.Components;
using Content.Shared.Lock;
using Content.Shared.Stacks;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager.Attributes;
using static Content.Moshpit.Server.SpaceBlock.SpaceBlockWreckField;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockWrecksComponent : Component
{
    [DataField(required: true)] public Dictionary<WreckKind, WreckProfile> Wrecks = new();
    [DataField(required: true)] public WreckStarters Starters = default!;
    [DataField(required: true)] public SpaceBlockWreckField Field = default!;
    [DataField(required: true)] public WreckLoot Loot = default!;
    [DataField(required: true)] public HashSet<ProtoId<StackPrototype>> RenewableMaterials = new();
    [DataField(required: true)] public TimeSpan RestockInterval;

    public IEnumerable<WreckKind> KindsFor(WreckSize size) => size switch
    {
        WreckSize.Compact => Starters.Flanks.Concat(Starters.Outer).Concat(
            Field.CenterLargeChance < 1 || Field.OuterLargeChance < 1 ? Field.Kinds : []),
        WreckSize.Large => Field.CenterLargeChance > 0 || Field.OuterLargeChance > 0 ? Field.Kinds : [],
        WreckSize.Flagship => [Starters.Midpoint],
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    public void Validate()
    {
        Field.Validate();
        Loot.Validate(Wrecks.Values);
        if (RestockInterval <= TimeSpan.Zero)
            throw new InvalidOperationException("SpaceBlock wrecks need a positive restock interval.");
        foreach (var (size, hull) in Field.Sizes)
        {
            if (hull.Caches < 0 || hull.ExtraGuards < 0 || hull.GuardChance is not (>= 0 and <= 1) ||
                hull.ReplacementChance is not (>= 0 and <= 1))
                throw new InvalidOperationException($"Invalid SpaceBlock cache count or guard encounter for {size}.");
            foreach (var kind in KindsFor(size))
            {
                if (!Wrecks.TryGetValue(kind, out var profile))
                    throw new InvalidOperationException($"Missing SpaceBlock wreck profile for {kind}.");
                if (profile.Guards < 0 || profile.GuardCount(hull) < hull.Replacements.Length)
                    throw new InvalidOperationException($"Invalid SpaceBlock guard encounter for {kind} on {size}.");
            }
        }
    }
}

/// <summary>Original cargo positions and capacities stay on the hull when a crew tows it away.</summary>
[RegisterComponent]
public sealed partial class SpaceBlockWreckResourcesComponent : Component
{
    public readonly List<(Vector2i Cell, ProtoId<StackPrototype> Material, int Capacity)> Spawns = new();
    public TimeSpan NextRestock;
}

public sealed partial class SpaceBlockWreckSystem : GameRuleSystem<SpaceBlockWrecksComponent>
{
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private LockSystem _locks = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    private static readonly Vector2 WreckCenter = (Vector2) SpaceBlockWreckPlan.Center + new Vector2(0.5f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockWrecksComponent, SpaceBlockArenaReadyEvent>(OnArenaReady);
    }

    private void OnArenaReady(Entity<SpaceBlockWrecksComponent> rule, ref SpaceBlockArenaReadyEvent args)
    {
        var sites = rule.Comp;
        var (layout, center, offset) = args;
        var axis = Vector2.Normalize(offset);
        var side = new Vector2(-axis.Y, axis.X);
        int Width(WreckSize size)
        {
            if (!sites.Field.Sizes.TryGetValue(size, out var hull))
                throw new InvalidOperationException($"Missing SpaceBlock wreck settings for {size}.");
            var dimensions = ProtoMan.Index(hull.Layout).Size;
            return Math.Max(dimensions.X, dimensions.Y);
        }
        sites.Field.CompactWidth = Width(WreckSize.Compact);
        sites.Field.LargeWidth = Width(WreckSize.Large);
        sites.Field.FlagshipWidth = Width(WreckSize.Flagship);
        sites.Validate();
        foreach (var profile in sites.Wrecks.Values)
        foreach (var cargo in profile.Cargo)
        {
            if (cargo.CountRange is not { } range)
                continue;
            if (!ProtoMan.Index(cargo.Item).TryComp<StackComponent>(out var stack, Factory) || stack.Unlimited ||
                range.Max > _stacks.GetMaxCount(stack))
                throw new InvalidOperationException($"{profile.Name} cargo {cargo.Item} needs a finite stack supporting {range.Max} units.");
        }

        sites.Field.Seed = RobustRandom.Next();
        sites.Field.Armory = center;
        sites.Field.ArenaRadius = args.Radius;
        sites.Field.RedStart = center + offset;
        sites.Field.BlueStart = center - offset;
        var clearance = (sites.Field.CompactWidth + sites.Field.LargeWidth) / MathF.Sqrt(2) + sites.Field.GridClearance;
        sites.Field.StartRadius = sites.Starters.Reach(layout.WreckDistance) + clearance;
        var maxOut = sites.Starters.OutwardLimit(sites.Field, layout.WreckDistance);
        if (!IsSiteClear(center, sites.Field.FlagshipWidth))
            throw new InvalidOperationException($"SpaceBlock midpoint wreck at {center} would overlap an existing grid.");

        // Check both home platforms before creating any wrecks. OutwardLimit already separates the pairs.
        var starts = new List<(WreckKind Kind, Vector2 Center)>();
        PlanFlanks(sites, layout.WreckDistance, maxOut, center + offset, axis, side, starts);
        PlanFlanks(sites, layout.WreckDistance, maxOut, center - offset, -axis, side, starts);
        foreach (var (kind, position) in starts)
            PlaceStarter(sites, kind, position, WreckSize.Compact);

        // The contested flagship doubles as a permanent, equidistant boarding target.
        PlaceStarter(sites, sites.Starters.Midpoint, center, WreckSize.Flagship);
    }

    private void PlanFlanks(SpaceBlockWrecksComponent sites, float distance, float maxOut,
        Vector2 position, Vector2 axis, Vector2 side, List<(WreckKind Kind, Vector2 Center)> starts)
    {
        var starters = sites.Starters;
        var flank = side * distance * (RobustRandom.Prob(0.5f) ? 1 : -1);
        foreach (var kind in starters.Flanks)
        {
            Add(kind, () => position + flank + axis * RobustRandom.NextFloat(-starters.FlankJitter, starters.FlankJitter));
            flank = -flank;
        }

        var across = RobustRandom.Prob(0.5f) ? side : -side;
        foreach (var kind in starters.Outer)
        {
            Add(kind, () => position + axis * RobustRandom.NextFloat(starters.MinOut, maxOut) +
                across * RobustRandom.NextFloat(starters.MinAcross, starters.MaxAcross));
            across = -across;
        }

        void Add(WreckKind kind, Func<Vector2> roll)
        {
            const int attempts = 20;
            for (var i = 0; i < attempts; i++)
            {
                var center = roll();
                if (!IsSiteClear(center, sites.Field.CompactWidth))
                    continue;
                starts.Add((kind, center));
                return;
            }
            throw new InvalidOperationException($"No clear SpaceBlock starter site for {kind} near {position} " +
                $"within the configured bounds after {attempts} attempts.");
        }
    }

    private bool IsSiteClear(Vector2 center, int width)
    {
        var nearby = new List<Entity<MapGridComponent>>();
        var bounds = Box2.CenteredAround(center, new Vector2(width));
        _map.FindGridsIntersecting(_ticker.DefaultMap, bounds, ref nearby, includeMap: false);
        return nearby.Count == 0;
    }

    private bool Gone(EntityUid uid) => TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid);

    protected override void ActiveTick(EntityUid uid, SpaceBlockWrecksComponent sites, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound)
            return;

        var field = sites.Field;
        if (Timing.CurTime >= field.NextSurvey)
        {
            field.NextSurvey = Timing.CurTime + TimeSpan.FromSeconds(0.25);
            RestockWrecks(sites);
            field.Viewers.Clear();
            foreach (var member in Comp<SpaceBlockRuleComponent>(uid).Members.Values)
            {
                if (member.Body is not { } body || Gone(body))
                    continue;
                var location = _transform.GetMapCoordinates(body);
                if (location.MapId == _ticker.DefaultMap)
                    field.Viewers.Add(location.Position);
            }
            field.Survey();
            var unloadSquared = field.UnloadRadius * field.UnloadRadius;
            foreach (var (sector, wreck) in field.Loaded)
            {
                if (Gone(wreck.Grid))
                {
                    field.Visited.Add(sector);
                    field.Loaded.Remove(sector);
                    continue;
                }

                var center = Vector2.Transform(WreckCenter, _transform.GetWorldMatrix(wreck.Grid));
                var distance = field.NearestSquared(center);
                if (distance > wreck.Site.Approach * wreck.Site.Approach && distance <= unloadSquared)
                    continue;
                if (distance > unloadSquared && Unchanged(wreck))
                {
                    QueueDel(wreck.Grid);
                    field.Loaded.Remove(sector);
                    continue;
                }

                // Shots and collisions can change a site before anyone boards. Keep those sites
                // and all visited sites in the world, without ever refilling their original sector.
                // Activate guards in both cases so distant damage can't bypass them on return.
                SpawnGuards(wreck.Grid, wreck.Guards);
                field.Visited.Add(sector);
                field.Loaded.Remove(sector);
            }
        }

        // Limit construction to one grid per tick. The next survey replaces stale work after a turn.
        if (!field.Pending.TryDequeue(out var site, out _))
            return;
        if (!IsSiteClear(site.Position, site.Width + 2 * field.GridClearance))
            return;
        var grid = PlaceWreck(sites, site.Kind, site.Position, site.Seed, site.Size, site.Guarded,
            out var objects, out var guards);
        var xform = Transform(grid);
        field.Loaded.Add(site.Sector, new UnvisitedWreck(grid, site, xform.LocalPosition, xform.LocalRotation,
            grid.Comp.LastTileModifiedTick, objects, guards));
    }

    private bool Unchanged(UnvisitedWreck wreck)
    {
        var xform = Transform(wreck.Grid);
        var grid = Comp<MapGridComponent>(wreck.Grid);
        // Physics can settle by millimetres on the first tick. Compare cargo by tile and
        // allow a centimetre of drift at the grid origin instead of pinning untouched wrecks.
        if (Vector2.DistanceSquared(xform.LocalPosition, wreck.Origin) > 0.01f * 0.01f ||
            !xform.LocalRotation.EqualsApprox(wreck.Rotation, 0.001) || grid.LastTileModifiedTick != wreck.LastChange ||
            xform.ChildCount != wreck.Objects.Length)
            return false;
        foreach (var item in wreck.Objects)
        {
            if (Gone(item.Uid))
                return false;
            var pose = Transform(item.Uid);
            if (pose.ParentUid != wreck.Grid ||
                _map.LocalToTile(wreck.Grid, grid, pose.Coordinates) != item.Cell ||
                TryComp<StackComponent>(item.Uid, out var stack) && stack.Count != item.Count ||
                TryComp<DamageableComponent>(item.Uid, out var damage) && _damage.GetPositiveDamage((item.Uid, damage)).GetTotal() > 0)
                return false;
        }
        return true;
    }

    private void PlaceStarter(SpaceBlockWrecksComponent sites, WreckKind kind, Vector2 center, WreckSize size)
    {
        // Pair special finds across the two starts independently of hull shape.
        var lootSeed = HashCode.Combine(sites.Field.Seed, kind, 1);
        var guarded = sites.Field.StarterGuarded(kind, size);
        var grid = PlaceWreck(sites, kind, center, RobustRandom.Next(), size, guarded, out _, out var guards, lootSeed);
        SpawnGuards(grid, guards);
    }

    private Entity<MapGridComponent> PlaceWreck(SpaceBlockWrecksComponent sites, WreckKind kind, Vector2 center, int seed,
        WreckSize size, bool guarded, out WreckObject[] objects, out WreckGuardSpawn[] guards, int? starterLootSeed = null)
    {
        var profile = sites.Wrecks[kind];
        var settings = sites.Field.Sizes[size];
        var preset = ProtoMan.Index(settings.Layout);
        var plan = new SpaceBlockWreckPlan(preset, settings, profile, seed, sites.Loot, _tables, guarded, starterLootSeed);
        guards = plan.Guards;
        var rotation = Angle.FromDegrees(90 * plan.QuarterTurns);
        var grid = _map.CreateGridEntity(_ticker.DefaultMap);
        _transform.SetWorldPositionRotation(grid, center - rotation.RotateVec(WreckCenter), rotation);
        _metadata.SetEntityName(grid, Loc.GetString(profile.Name));
        // Shuttle startup implicitly roofs every tile. These hulls are open to starlight.
        RemComp<ImplicitRoofComponent>(grid);
        EnsureComp<RoofComponent>(grid);
        var tiles = new List<(Vector2i, Tile)>(plan.Tiles.Count);
        foreach (var (cell, tile) in plan.Tiles)
            tiles.Add((cell, new Tile(_tiles[tile].TileId)));
        _map.SetTiles(grid, tiles);

        objects = new WreckObject[plan.Contents.Count + plan.Surface.Count];
        var index = 0;
        foreach (var (cell, item, count) in plan.Contents)
        {
            var position = _map.GridTileToLocal(grid, grid.Comp, cell);
            var uid = plan.Rotations.TryGetValue(cell, out var facing)
                ? SpawnAttachedTo(item, position, rotation: facing)
                : SpawnAtPosition(item, position);
            if (plan.Surface.TryGetValue(cell, out var top))
                objects[index++] = Snapshot(SpawnAtPosition(top, position), cell, out _);

            // Salvagers have no station ID to unlock hazardous gas controls or lockers.
            if (HasComp<GasCanisterComponent>(uid))
                _locks.Unlock(uid, null);
            if (plan.Packed.TryGetValue(cell, out var contents))
            {
                if (TryComp<LockComponent>(uid, out var locker))
                    _locks.Unlock(uid, null, locker);
                foreach (var supply in contents)
                    SpawnInContainerOrDrop(supply, uid, SharedEntityStorageSystem.ContainerName);
            }

            if (count is { } quantity)
                _stacks.SetCount((uid, null), quantity);
            objects[index++] = Snapshot(uid, cell, out var stack);
            if (stack != null && sites.RenewableMaterials.Contains(stack.StackTypeId))
            {
                var resources = EnsureComp<SpaceBlockWreckResourcesComponent>(grid);
                resources.Spawns.Add((cell, stack.StackTypeId, stack.Count));
                resources.NextRestock = Timing.CurTime + sites.RestockInterval;
            }
        }
        return grid;
    }

    // Unchanged compares the actual initial count even for parts left on a workbench.
    private WreckObject Snapshot(EntityUid uid, Vector2i cell, out StackComponent? stack) =>
        new(uid, cell, TryComp(uid, out stack) ? stack.Count : 0);

    private void RestockWrecks(SpaceBlockWrecksComponent sites)
    {
        var now = Timing.CurTime;
        var wrecks = EntityQueryEnumerator<SpaceBlockWreckResourcesComponent, MapGridComponent>();
        while (wrecks.MoveNext(out var uid, out var resources, out var grid))
        {
            if (now < resources.NextRestock || Gone(uid))
                continue;

            // All piles share the interval, but each depleted spawn gets its own unit.
            resources.NextRestock = now + sites.RestockInterval;
            foreach (var (cell, material, capacity) in resources.Spawns)
                RestockPile((uid, grid), cell, material, capacity);
        }
    }

    private void RestockPile(Entity<MapGridComponent> grid, Vector2i cell, ProtoId<StackPrototype> material, int capacity)
    {
        if (_map.GetTileRef(grid, cell).Tile.IsEmpty)
            return;

        // Count all matching loose stacks on this tile, including split or returned cargo.
        Entity<StackComponent>? partial = null;
        var nearby = _lookup.GetLocalEntitiesIntersecting(grid, cell, flags: LookupFlags.Uncontained, gridComp: grid.Comp);
        foreach (var item in nearby)
        {
            if (!TryComp<StackComponent>(item, out var stack) || stack.StackTypeId != material || Gone(item))
                continue;
            var pose = Transform(item);
            if (pose.ParentUid != grid.Owner || _map.LocalToTile(grid, grid.Comp, pose.Coordinates) != cell)
                continue;

            capacity -= stack.Count;
            if (capacity <= 0)
                return;
            if (stack.Count < _stacks.GetMaxCount(stack))
                partial = (item, stack);
        }

        if (partial is { } target)
            _stacks.SetCount(target.AsNullable(), target.Comp.Count + 1);
        else
            _stacks.SpawnAtPosition(1, material, _map.GridTileToLocal(grid, grid.Comp, cell));
    }

    private void SpawnGuards(EntityUid grid, WreckGuardSpawn[] guards)
    {
        if (guards.Length == 0)
            return;

        var hull = Comp<MapGridComponent>(grid);
        foreach (var (tile, mob) in guards)
        {
            if (!_map.GetTileRef(grid, hull, tile).Tile.IsEmpty)
                SpawnAtPosition(mob, _map.GridTileToLocal(grid, hull, tile));
        }
    }
}
