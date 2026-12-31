using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Moshpit.Shared.Structures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.Generator;
using Content.Shared.Access.Components;
using Content.Shared.Atmos;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Gravity;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.Generator;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Moshpit.Server.Structures;

[RegisterComponent, UnsavedComponent]
public sealed partial class InfiniteBuildingComponent : Component
{
    public int Seed;
    public StructurePrototype Layout = default!;
    public readonly Dictionary<Vector2i, List<EntityUid>> Loaded = new();
    internal MarchPlan? March;
    internal LiveMarch? Live;
    // A changed Long March section loses its eviction snapshot and remains loaded until map deletion.
    internal readonly Dictionary<Vector2i, MarchSnapshot> Evictable = new();
}

internal sealed record MarchSnapshot(GameTick Created, List<(Vector2i, Tile)> Floors,
    Dictionary<EntityUid, IReadOnlyList<EntityUid>> Contents);

/// <summary>Stream nearby sections on preview and live map grids.</summary>
public sealed partial class InfiniteBuildingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private GeneratorSystem _generators = default!;
    [Dependency] private MarchHunterSystem _hunters = default!;
    [Dependency] private MarchStockSystem _stock = default!;
    [Dependency] private SharedDoorSystem _doors = default!;

    // Scratch bounds for the map currently being streamed.
    private readonly List<Box2> _retain = new();
    private readonly HashSet<EntityUid> _generated = new();

    public MapId Create(StructurePrototype layout, int seed) => Create(layout, seed, null);

    public MapId Create(LongMarchPreviewPrototype preview, int seed) => Create(_prototypes.Index(preview.Layout), seed, preview);

    private MapId Create(StructurePrototype layout, int seed, LongMarchPreviewPrototype? march)
    {
        var uid = _map.CreateMap(out var mapId, runMapInit: false);
        try
        {
            if (march == null)
                _map.SetAmbientLight(mapId, Color.White);
            SetUp(uid, layout, seed, march, null);
            return mapId;
        }
        catch
        {
            _map.DeleteMap(mapId);
            throw;
        }
    }

    public void StartMarch(EntityUid uid, LongMarchPreviewPrototype preset, int seed, EntityUid beacon,
        MarchEncounters encounters)
    {
        // Section centers are tile indices. Measure progress from the middle of the origin tile.
        var destination = Transform(beacon).LocalPosition - new Vector2(0.5f);
        if (destination.Length() <= encounters.RampDistance)
            throw new ArgumentException("Long March encounter ramp must end before extraction.", nameof(encounters));
        SetUp(uid, _prototypes.Index(preset.Layout), seed, preset, new LiveMarch(beacon, encounters, destination));
    }

    public void StopMarch(EntityUid grid, EntityUid beacon)
    {
        if (!TryComp(grid, out InfiniteBuildingComponent? building) || building.Live?.Beacon != beacon)
            return;
        RemComp<InfiniteBuildingComponent>(grid);
        QueueDel(beacon);
    }

    // The pinpointers can track the target immediately. Growing all intervening rooms here
    // would block round start, so finalize the beacon when its section streams in.
    private void AnchorBeacon(Entity<MapGridComponent> grid, InfiniteBuildingComponent building,
        EntityUid beacon, Vector2i center, StructurePlan plan)
    {
        if (!TryComp(beacon, out TransformComponent? transform) || transform.Anchored)
            return;

        var target = transform.LocalPosition;
        var half = building.Layout.Size / 2;
        if (!new Box2i(center - half, center + half).Contains(target.Floored()))
            return;

        var best = float.PositiveInfinity;
        var destination = Vector2i.Zero;
        foreach (var offset in plan.Tiles.Keys)
        {
            var cell = center + offset;
            var distance = Vector2.DistanceSquared((Vector2) cell + new Vector2(0.5f), target);
            if (distance >= best || plan.Fixtures.ContainsKey(offset) || _map.GetAnchoredEntities(grid, cell).MoveNext(out _))
                continue;
            best = distance;
            destination = cell;
        }
        if (float.IsPositiveInfinity(best) || !_transform.AnchorEntity((beacon, transform, null), grid, destination))
            throw new InvalidOperationException($"No extraction site near {target}, seed {building.Seed}.");
    }

    private void SetUp(EntityUid uid, StructurePrototype layout, int seed,
        LongMarchPreviewPrototype? march, LiveMarch? live)
    {
        var grid = EnsureComp<MapGridComponent>(uid);
        // Supply planetary gravity and air without a competing biome tile streamer or daylight cycle.
        var gravity = EnsureComp<GravityComponent>(uid);
        gravity.Enabled = gravity.Inherent = true;
        Dirty(uid, gravity);
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        _atmos.SetMapAtmosphere(uid, false, air);

        var building = AddComp<InfiniteBuildingComponent>(uid);
        building.Live = live;
        building.Seed = seed;
        building.Layout = layout;
        if (march != null)
        {
            if (layout.Size.X <= 0 || layout.Size.Y <= 0 || layout.Size.X % 2 == 0 || layout.Size.Y % 2 == 0 ||
                layout.Rooms.Length == 0 || layout.Supplies == null)
                throw new ArgumentException($"{layout.ID} needs odd dimensions, rooms and worktops for Long March.");
            foreach (var room in layout.Rooms)
            {
                if (!march.Furnishing.Uses.ContainsKey(room.Theme))
                    throw new ArgumentException($"{march.ID} has no room uses for {room.Theme} in {layout.ID}.");
            }
            building.March = new MarchPlan(seed, march, layout, _prototypes, Factory);
        }
        Load((uid, grid), building, Vector2i.Zero, immediate: true);
    }

    public override void Initialize()
    {
        base.Initialize();
        // Streaming can remove whole circuits. Rebuild their node groups before the power
        // solver reads any network that referenced a removed battery this tick.
        UpdatesBefore.Add(typeof(NodeGroupSystem));
        SubscribeLocalEvent<PortableGeneratorComponent, BoundUIOpenedEvent>(OnGeneratorOpened);
    }

    private void OnGeneratorOpened(Entity<PortableGeneratorComponent> ent, ref BoundUIOpenedEvent args)
    {
        // The normal portable generator UI updates only on simulation ticks. Show the real
        // fuel and controls when inspecting a disconnected machine on a paused preview.
        if (!args.UiKey.Equals(GeneratorComponentUiKey.Key) || !Paused(ent.Owner) ||
            !TryComp(Transform(ent).MapUid, out InfiniteBuildingComponent? building) || building.March == null ||
            !TryComp(ent, out FuelGeneratorComponent? fuel))
            return;
        _ui.SetUiState(ent.Owner, args.UiKey, new PortableGeneratorComponentBuiState(fuel,
            _generators.GetFuel(ent), _generators.GetIsClogged(ent), null));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var maps = AllEntityQuery<InfiniteBuildingComponent, MapGridComponent>();
        while (maps.MoveNext(out var uid, out var building, out var grid))
            Stream((uid, grid), building);
    }

    private void Stream(Entity<MapGridComponent> grid, InfiniteBuildingComponent building)
    {
        var size = building.Layout.Size;
        _retain.Clear();
        Vector2i? next = null;
        var nearest = float.PositiveInfinity;
        var observerOnly = true;
        var actors = AllEntityQuery<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out var actor, out _, out var transform))
        {
            if (transform.MapUid != grid.Owner)
                continue;

            // A spectator can fly much faster than the party. Always finish sections
            // needed by players before spending a tick on a distant observer's view.
            var observer = building.Live != null && HasComp<GhostComponent>(actor);
            if (observer && !observerOnly)
                continue;
            var eye = CompOrNull<EyeComponent>(actor);
            var position = _transform.GetWorldPosition(transform) + (eye?.Offset ?? Vector2.Zero);
            var viewer = (position - new Vector2(0.5f)) / (Vector2) size;
            // Cover the eye's view plus travel time, capped at two full sections beyond the
            // current one. Extreme admin zoom must not request an unbounded number of fixtures.
            var range = _config.GetCVar(CVars.NetMaxUpdateRange) * (eye?.PvsScale ?? 1) / 2;
            var radius = Vector2.Clamp(new Vector2(range) / (Vector2) size + Vector2.One,
                new Vector2(1.5f), new Vector2(2.5f));
            var bounds = new Box2(viewer - radius, viewer + radius);
            _retain.Add(bounds.Enlarged(0.25f));

            // Re-evaluate the nearest missing section each tick so a teleport supersedes pending work.
            var min = bounds.BottomLeft.Ceiled();
            var max = bounds.TopRight.Floored();
            for (var y = min.Y; y <= max.Y; y++)
            for (var x = min.X; x <= max.X; x++)
            {
                var section = new Vector2i(x, y);
                var distance = Vector2.DistanceSquared(viewer, section);
                if (building.Loaded.ContainsKey(section) || observer == observerOnly && distance >= nearest)
                    continue;
                observerOnly = observer;
                nearest = distance;
                next = section;
            }
        }
        if (_retain.Count == 0 && !building.Loaded.ContainsKey(Vector2i.Zero))
            next = Vector2i.Zero;
        if (next is { } missing)
            Load(grid, building, missing);

        // Running machines, dropped supplies and construction must survive a return trip. A snapshot
        // of a paused fixture cannot distinguish ordinary simulation from player edits.
        if (building.Live != null)
            return;

        foreach (var (section, fixtures) in building.Loaded)
        {
            if (InRange(section))
                continue;
            if (building.March != null)
            {
                // Keep changed sections for the life of this preview. In particular, never
                // respawn a removed item or discard a moved prop on the return trip.
                if (!building.Evictable.Remove(section, out var original) ||
                    Changed(grid, fixtures, original))
                    continue;
            }
            else if (!CanUnload(grid.Owner, fixtures))
                continue;

            foreach (var uid in fixtures)
                Del(uid);
            var min = section * size - size / 2;
            var tiles = new List<(Vector2i, Tile)>(size.X * size.Y);
            for (var y = 0; y < size.Y; y++)
            for (var x = 0; x < size.X; x++)
                tiles.Add((min + new Vector2i(x, y), Tile.Empty));
            _map.SetTiles(grid, tiles);
            building.Loaded.Remove(section);
            break;
        }
    }

    private bool InRange(Vector2i section)
    {
        if (_retain.Count == 0)
            return section == Vector2i.Zero;

        foreach (var area in _retain)
        {
            if (area.Contains(section))
                return true;
        }
        return false;
    }

    private bool CanUnload(EntityUid map, List<EntityUid> fixtures)
    {
        // Never delete a fixture moved off the preview or recursively delete an occupant.
        foreach (var uid in fixtures)
        {
            if (TryComp(uid, out TransformComponent? transform) &&
                (transform.ParentUid != map || transform.ChildCount != 0 || HasComp<ActorComponent>(uid)))
                return false;
        }
        return true;
    }

    private bool Changed(Entity<MapGridComponent> grid, List<EntityUid> fixtures, MarchSnapshot original)
    {
        _generated.Clear();
        foreach (var uid in fixtures)
        {
            // Deleting a container recursively deletes its children. Only its original stock
            // is disposable. A new occupant, a removed item or a changed stack pins the section.
            var contents = original.Contents.GetValueOrDefault(uid);
            if (ChangedEntity(uid, grid.Owner, contents?.Count ?? 0))
                return true;
            if (contents != null)
            {
                foreach (var item in contents)
                {
                    if (ChangedEntity(item, uid, 0))
                        return true;
                }
            }
            _generated.Add(uid);
        }
        foreach (var (cell, tile) in original.Floors)
        {
            if (_map.GetTileRef(grid, cell).Tile != tile)
                return true;
            // Removing the floor would unanchor a barricade built here after generation.
            foreach (var anchored in _map.GetAnchoredEntities(grid, cell))
            {
                if (!_generated.Contains(anchored))
                    return true;
            }
        }
        return false;

        bool ChangedEntity(EntityUid uid, EntityUid parent, int children)
        {
            if (!TryComp(uid, out MetaDataComponent? meta) || !TryComp(uid, out TransformComponent? transform) ||
                transform.ParentUid != parent || transform.ChildCount != children || HasComp<ActorComponent>(uid))
                return true;
            if (meta.EntityLastModifiedTick <= original.Created)
                return false;

            // As adjacent sections appear, cables redraw their connections and monitors rebuild
            // their grid-wide device lists. Neither is an edit. Preserve every other change.
            var cable = HasComp<CableComponent>(uid);
            var chart = HasComp<MarchMapComponent>(uid);
            if (meta.LastComponentRemoved > original.Created || !cable && !chart && !HasComp<PowerMonitoringConsoleComponent>(uid))
                return true;
            var derived = false;
            foreach (var component in AllComps(uid))
            {
                if (component.CreationTick > original.Created)
                    return true;
                if (component.LastModifiedTick <= original.Created)
                    continue;
                if (component is PowerMonitoringConsoleComponent or PowerMonitoringCableNetworksComponent ||
                    cable && component is AppearanceComponent ||
                    chart && component is UserInterfaceComponent && !_ui.IsAnyUiOpen(uid))
                    derived = true;
                else
                    return true;
            }
            return !derived;
        }
    }

    private void ConfigureMarchDoor(EntityUid uid, bool open)
    {
        RemComp<AccessReaderComponent>(uid);
        if (!open)
            return;

        // TryOpen cannot progress on a paused map. Apply the passable phase
        // (collision, occlusion and air) and the final visual state without a timer.
        var door = Comp<DoorComponent>(uid);
        if (door.State != DoorState.Open)
        {
            _doors.OnPartialOpen(uid, door);
            if (!_doors.SetState(uid, DoorState.Open, door))
                throw new InvalidOperationException($"Could not open Long March door {ToPrettyString(uid)}.");
        }
        _doors.SetNextStateChange(uid, null, door);
    }

    private void Load(Entity<MapGridComponent> grid, InfiniteBuildingComponent building, Vector2i section,
        bool immediate = false)
    {
        StructurePlan plan;
        MarchSection? finished = null;
        if (building.March is { } march)
        {
            // Grow in seed order with a per-tick work budget, even after an admin teleport.
            // Never spawn a half-formed bay or a wall the next proposal could still remove.
            var start = Stopwatch.GetTimestamp();
            while (true)
            {
                if (march.Advance(section, immediate ? int.MaxValue : 128) is { } result)
                {
                    finished = result;
                    plan = finished.Plan;
                    break;
                }
                if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 5)
                    return;
            }
        }
        else
            plan = StructureGenerator.GenerateSection(building.Layout, building.Seed, section);
        var center = section * building.Layout.Size;
        var tiles = new List<(Vector2i, Tile)>(plan.Tiles.Count);
        foreach (var (offset, tile) in plan.Tiles)
            tiles.Add((center + offset, new Tile(_tiles[tile].TileId)));
        _map.SetTiles(grid, tiles);

        var fixtures = new List<EntityUid>(plan.Fixtures.Count + plan.Surface.Count);
        var contents = new Dictionary<EntityUid, IReadOnlyList<EntityUid>>();
        foreach (var (offset, fixture) in plan.Fixtures)
        {
            var position = _map.GridTileToLocal(grid, grid.Comp, center + offset);
            var uid = SpawnAttachedTo(fixture, position, rotation: plan.Rotations.GetValueOrDefault(offset));
            fixtures.Add(uid);
            if (finished != null && finished.DoorOpen.TryGetValue(offset, out var open))
                ConfigureMarchDoor(uid, open);
            if (building.March is { Stock: { } stock } planner && stock.Fixtures.ContainsKey(fixture))
            {
                var cell = center + offset;
                var items = _stock.Fill(uid, fixture, stock, building.Seed, cell, planner);
                if (items.Count > 0)
                    contents.Add(uid, items);
                foreach (var child in items)
                    SetOrigin(child, cell);
            }
            if (plan.Surface.TryGetValue(offset, out var item))
                fixtures.Add(SpawnAttachedTo(item, position));
            if (finished != null && finished.Drops.TryGetValue(offset, out var bundle))
            {
                // Spread a bundle across the surface so the spare magazine is visible beside its gun.
                for (var i = 0; i < bundle.Length; i++)
                {
                    var shift = bundle.Length == 1 ? 0 : 0.44f * (i / (bundle.Length - 1f) - 0.5f);
                    var itemUid = SpawnAttachedTo(bundle[i], position.Offset(new Vector2(shift, 0)));
                    fixtures.Add(itemUid);
                    SetOrigin(itemUid, center + offset);
                }
            }
        }
        if (finished != null)
        {
            foreach (var (offset, entity) in finished.Utilities)
            {
                var position = _map.GridTileToLocal(grid, grid.Comp, center + offset);
                fixtures.Add(SpawnAttachedTo(entity, position));
            }
            foreach (var (offset, display) in finished.Displays)
            {
                var position = _map.GridTileToLocal(grid, grid.Comp, center + offset);
                var chart = SpawnAttachedTo(display.Entity, position, rotation: display.Rotation);
                fixtures.Add(chart);
                SetOrigin(chart, center + offset);
            }
            foreach (var (offset, light) in finished.Lights)
            {
                var position = _map.GridTileToLocal(grid, grid.Comp, center + offset);
                fixtures.Add(SpawnAttachedTo(light.Entity, position, rotation: light.Rotation));
            }
        }
        building.Loaded.Add(section, fixtures);
        if (building.Live is { } live)
        {
            AnchorBeacon(grid, building, live.Beacon, center, plan);
            SpawnEncounter(grid, live, building.Seed, section, center, plan);
        }
        else if (building.March != null)
            building.Evictable.Add(section, new MarchSnapshot(_timing.CurTick, tiles, contents));

        void SetOrigin(EntityUid uid, Vector2i cell)
        {
            if (!TryComp(uid, out MarchMapComponent? map))
                return;
            map.Grid = grid.Owner;
            map.Origin = cell;
        }
    }

    private void SpawnEncounter(Entity<MapGridComponent> grid, LiveMarch live, int seed, Vector2i section,
        Vector2i center, StructurePlan plan)
    {
        if (live.Roll(seed, section, center, out var random) is not { } mob)
            return;

        // Reservoir sampling gives every clear tile equal odds without a second list.
        var count = 0;
        var site = Vector2i.Zero;
        foreach (var offset in plan.Tiles.Keys)
        {
            var cell = center + offset;
            if (plan.Fixtures.ContainsKey(offset) || !_hunters.CanSpawnAt(grid, cell))
                continue;
            if (random.Next() * ++count < 1)
                site = cell;
        }
        if (count > 0)
            SpawnAttachedTo(mob, _map.GridTileToLocal(grid, grid.Comp, site));
    }
}
