using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Structures;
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
    [DataField(required: true)] public Dictionary<WreckSize, ProtoId<StructurePrototype>> Layouts = new();
    [DataField(required: true)] public WreckLoot Loot = default!;
    [DataField(required: true)] public HashSet<ProtoId<StackPrototype>> RenewableMaterials = new();
    [DataField(required: true)] public TimeSpan RestockInterval;
    public readonly SpaceBlockWreckField Field = new();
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

    public void SetUp(SpaceBlockWrecksComponent sites, SpaceBlockLayout layout, Vector2 center, Vector2 offset)
    {
        var axis = Vector2.Normalize(offset);
        var side = new Vector2(-axis.Y, axis.X);
        int Width(WreckSize size)
        {
            var dimensions = ProtoMan.Index(sites.Layouts[size]).Size;
            return Math.Max(dimensions.X, dimensions.Y);
        }
        sites.Field.CompactWidth = Width(WreckSize.Compact);
        sites.Field.LargeWidth = Width(WreckSize.Large);
        sites.Field.FlagshipWidth = Width(WreckSize.Flagship);
        if (sites.Field.LargeWidth > SectorSize - 6 || sites.Field.CompactWidth > sites.Field.LargeWidth)
            throw new InvalidOperationException("SpaceBlock exploration hulls must fit within a sector with a three-tile margin.");
        sites.Field.Seed = RobustRandom.Next();
        sites.Field.Armory = center;
        sites.Field.ArenaRadius = offset.Length() * 2;
        sites.Field.RedStart = center + offset;
        sites.Field.BlueStart = center - offset;
        // Reserve room for the four local wrecks even after crews tow them away.
        var clearance = (sites.Field.CompactWidth + sites.Field.LargeWidth) / MathF.Sqrt(2) + 4;
        sites.Field.StartRadius = Math.Max(58, layout.WreckDistance) + clearance;
        PlaceFlanks(sites, layout, center + offset, axis, side);
        PlaceFlanks(sites, layout, center - offset, -axis, side);

        // The contested armory doubles as a permanent, equidistant boarding target.
        PlaceWreck(sites, WreckKind.Armory, sites.Field.Armory, RobustRandom.Next());
    }

    private void PlaceFlanks(SpaceBlockWrecksComponent sites, SpaceBlockLayout layout, Vector2 position, Vector2 axis, Vector2 side)
    {
        var flank = side * layout.WreckDistance * (RobustRandom.Prob(0.5f) ? 1 : -1);
        PlaceWreck(sites, WreckKind.Drydock, position + flank + axis * RobustRandom.NextFloat(-8, 8), RobustRandom.Next());
        PlaceWreck(sites, WreckKind.Clinic, position - flank + axis * RobustRandom.NextFloat(-8, 8), RobustRandom.Next());

        // The guarded sites face away from the opposing hub, on separate bearings from the
        // two flanks. Even the farthest center (50 m out, 29 m across) is within 58 m.
        var across = RobustRandom.Prob(0.5f) ? side : -side;
        // On the shortest duel rolls, leave room for the outer corner of each starter hull.
        var limit = sites.Field.ArenaRadius - sites.Field.CompactWidth / MathF.Sqrt(2);
        var maxOut = MathF.Min(50, MathF.Sqrt(limit * limit - 29 * 29) - sites.Field.ArenaRadius / 2);
        Vector2 Outward(Vector2 lateral) =>
            position + axis * RobustRandom.NextFloat(44, maxOut) + lateral * RobustRandom.NextFloat(23, 29);
        PlaceWreck(sites, WreckKind.Freighter, Outward(across), RobustRandom.Next());
        PlaceWreck(sites, WreckKind.Solar, Outward(-across), RobustRandom.Next());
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
                if (distance > wreck.Site.Approach * wreck.Site.Approach && distance <= UnloadRadius * UnloadRadius)
                    continue;
                if (distance > UnloadRadius * UnloadRadius && Unchanged(wreck))
                {
                    QueueDel(wreck.Grid);
                    field.Loaded.Remove(sector);
                    continue;
                }

                // Shots and collisions can change a site before anyone boards. Keep those sites
                // and all visited sites in the world, without ever refilling their original sector.
                // Activate guards in both cases so distant damage can't bypass them on return.
                if (wreck.Site.Guarded)
                    SpawnGuards(wreck.Grid, wreck.Guards);
                field.Visited.Add(sector);
                field.Loaded.Remove(sector);
            }
        }

        // Limit construction to one grid per tick. The next survey replaces stale work after a turn.
        if (!field.Pending.TryDequeue(out var site, out _))
            return;
        var nearby = new List<Entity<MapGridComponent>>();
        _map.FindGridsIntersecting(_ticker.DefaultMap, Box2.CenteredAround(site.Position, new Vector2(site.Width + 8)),
            ref nearby, includeMap: false);
        if (nearby.Count != 0)
            return;
        var grid = PlaceWreck(sites, site.Kind, site.Position, site.Seed, site.Size, out var objects, out var guards);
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

    private void PlaceWreck(SpaceBlockWrecksComponent sites, WreckKind kind, Vector2 center, int seed)
    {
        // Pair special finds across the two starts, independently of hull shape and ordinary supplies.
        var size = kind == WreckKind.Armory ? WreckSize.Flagship : WreckSize.Compact;
        var grid = PlaceWreck(sites, kind, center, seed, size, out _, out var guards, HashCode.Combine(sites.Field.Seed, kind, 1));
        if (sites.Field.StarterGuarded(kind))
            SpawnGuards(grid, guards);
    }

    private Entity<MapGridComponent> PlaceWreck(SpaceBlockWrecksComponent sites, WreckKind kind, Vector2 center, int seed,
        WreckSize size, out WreckObject[] objects, out WreckGuardSpawn[] guards, int? starterLootSeed = null)
    {
        var profile = sites.Wrecks[kind];
        var preset = ProtoMan.Index(sites.Layouts[size]);
        var plan = new SpaceBlockWreckPlan(preset, size, profile, seed, sites.Loot, _tables, starterLootSeed);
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

            if (count > 1)
                _stacks.SetCount((uid, null), count);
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
        var hull = Comp<MapGridComponent>(grid);
        foreach (var (tile, mob) in guards)
        {
            if (!_map.GetTileRef(grid, hull, tile).Tile.IsEmpty)
                SpawnAtPosition(mob, _map.GridTileToLocal(grid, hull, tile));
        }
    }
}
