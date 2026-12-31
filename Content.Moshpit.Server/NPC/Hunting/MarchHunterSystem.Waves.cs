using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.Movement.Components;
using Content.Shared.Physics;
using Content.Shared.Prying.Components;
using Content.Shared.Weapons.Melee;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.NPC.Hunting;

public sealed partial class MarchHunterSystem
{
    // A cardinal flood visits at most 1 + 2r(r + 1) cells (8,321 here), even after a long march.
    public const int MaxWaveRange = 64;

    [Dependency] private ITileDefinitionManager _tiles = default!;

    private static readonly Vector2i[] Steps = [Vector2i.Right, Vector2i.Up, Vector2i.Left, Vector2i.Down];
    private static readonly (int Layer, int Mask) SpawnClearance = ((int) CollisionGroup.MobLayer, (int) CollisionGroup.MobMask);
    private readonly Dictionary<Vector2i, Vector2i> _towardFocus = new();
    private readonly Queue<(Vector2i Cell, int Distance)> _frontier = new();
    private readonly PriorityQueue<Vector2i, (int Rank, double Roll)> _entries = new();

    /// <summary>Find one approach on the live grid. A failed dispatch can retry with a new seed.</summary>
    public bool TryWaveEntry(EntityUid grid, EntProtoId<MarchHunterComponent> drone, Vector2i focus,
        IReadOnlyList<EntityUid> explorers, int minRange, int maxRange, int clearance, int seed,
        Vector2i? previous, bool reuse, out Vector2i entry)
    {
        entry = default;
        if (minRange < 0 || maxRange <= 0 || maxRange < minRange || maxRange > MaxWaveRange || clearance < 0 ||
            !TryComp<MapGridComponent>(grid, out var map))
            return false;
        Entity<MapGridComponent> floor = (grid, map);
        var prototype = ProtoMan.Index(drone);
        if (_map.GetTileRef(floor, focus).Tile.IsEmpty || !prototype.TryComp<MeleeWeaponComponent>(out var claws, Factory) ||
            !prototype.TryComp<MarchHunterComponent>(out var hunter, Factory) ||
            !prototype.TryComp<FixturesComponent>(out var fixtures, Factory) ||
            !prototype.TryComp<MovementSpeedModifierComponent>(out var speed, Factory) || speed.BaseSprintSpeed <= 0)
            return false;
        prototype.TryComp<PryingComponent>(out var pry, Factory);
        var body = SharedPhysicsSystem.GetHardCollision(fixtures);
        var traversal = new Traversal(this, floor, body, claws, pry, hunter);

        // A single reverse flood finds the cardinal path length to every candidate. Check
        // anchored fixtures through the grid's cheap index, then verify selected paths against
        // live physics as well (loose barricades, large machines spanning several tiles).
        var passage = TryComp<InfiniteBuildingComponent>(grid, out var building)
            ? _tiles[building.Layout.Passage].TileId : (int?) null;
        var random = new MarchRandom(seed);
        _entries.Clear();
        _towardFocus.Clear();
        _frontier.Clear();
        _towardFocus.Add(focus, focus);
        _frontier.Enqueue((focus, 0));
        while (_frontier.TryDequeue(out var current))
        {
            var distance = current.Distance + 1;
            foreach (var step in Steps)
            {
                var cell = current.Cell + step;
                if (!_towardFocus.TryAdd(cell, current.Cell))
                    continue;
                var tile = _map.GetTileRef(floor, cell).Tile;
                if (tile.IsEmpty || !CanCross(cell, out var occupied))
                    continue;
                if (distance < maxRange)
                    _frontier.Enqueue((cell, distance));
                if (occupied || distance < minRange)
                    continue;

                // Prefer a new bearing between attacks, hall floor, and sites that won't
                // fall short of the desired approach if the hunter takes a diagonal shortcut.
                var delta = cell - focus;
                var rank = delta.LengthSquared < minRange * minRange ? 1 : 0;
                if (passage != null && tile.TypeId != passage)
                    rank += 2;
                if (!reuse && previous is { } old && Vector2.Dot(old - focus, delta) > 0)
                    rank += 4;
                if (cell == previous)
                    rank = reuse ? -1 : 8;
                _entries.Enqueue(cell, (rank, random.Next()));
            }
        }

        // Limit raycasts and live physics searches per dispatch. Keep out-of-view but unoccluded
        // sites as a fallback for long open halls, not the first choice on an open circuit.
        var fallback = new Queue<Vector2i>();
        var candidates = 32;
        var probes = 4;
        while (probes > 0)
        {
            if (candidates-- > 0 && _entries.TryDequeue(out var cell, out _))
            {
                if (!WaveSite(floor, cell, explorers, clearance, out var covered))
                    continue;
                if (cell == previous ? !reuse : !covered)
                {
                    fallback.Enqueue(cell);
                    continue;
                }
            }
            else if (!fallback.TryDequeue(out cell))
                break;

            probes--;
            if (!HasRoute(cell))
                continue;
            entry = cell;
            return true;
        }
        return false;

        bool Impassable(EntityUid uid) => Blocks(uid, body) && !float.IsFinite(traversal.ObstacleCost(uid));

        bool CanCross(Vector2i cell, out bool occupied)
        {
            occupied = false;
            foreach (var uid in _map.GetAnchoredEntities(floor, cell))
            {
                occupied = true;
                if (Impassable(uid))
                    return false;
            }
            return true;
        }

        bool HasRoute(Vector2i cell)
        {
            while (cell != focus)
            {
                cell = _towardFocus[cell];
                foreach (var uid in Intersections(floor, cell))
                {
                    if (Impassable(uid))
                        return false;
                }
            }
            return true;
        }
    }

    // Generated doors have no access checks. For altered doors, only count a pry the
    // configured hunter can perform. Don't initiate a door action or impersonate a user.
    private float? WaveDoorTime(Entity<DoorComponent> door, PryingComponent? pry)
    {
        if (_weld.IsWelded(door.Owner))
            return null;
        var opening = (float) door.Comp.OpenTimeOne.TotalSeconds;
        var airlock = CompOrNull<AirlockComponent>(door);
        var bolted = CompOrNull<DoorBoltComponent>(door) is { BoltsDown: true };
        if (door.Comp.State == DoorState.Opening || !bolted && !HasComp<AccessReaderComponent>(door) &&
            (airlock == null || _airlocks.CanChangeState((door.Owner, airlock))))
            return opening;
        if (!door.Comp.CanPry || pry is not { Enabled: true, SpeedModifier: > 0 } ||
            !pry.PryPowered && airlock is { Powered: true } ||
            !pry.Force && bolted)
            return null;
        return opening;
    }

    /// <summary>Include the entry first, then fill adjacent safe floor. Return fewer sites if the pack cannot fit.</summary>
    public List<Vector2i> WavePack(EntityUid grid, Vector2i entry, IReadOnlyList<EntityUid> explorers, int clearance, int count)
    {
        var pack = new List<Vector2i>();
        if (count <= 0 || clearance < 0 || !TryComp<MapGridComponent>(grid, out var map))
            return pack;

        var seen = new HashSet<Vector2i>();
        Add(entry);
        for (var i = 0; i < pack.Count && pack.Count < count; i++)
        {
            foreach (var step in Steps)
                Add(pack[i] + step);
        }
        return pack;

        void Add(Vector2i cell)
        {
            if (pack.Count < count && seen.Add(cell) && WaveSite((grid, map), cell, explorers, clearance, out _))
                pack.Add(cell);
        }
    }

    // Map encounters and incoming packs can both land on newly streamed floor. Anchored
    // fixtures alone miss explorers, loose obstacles and objects spanning multiple tiles.
    internal bool CanSpawnAt(Entity<MapGridComponent> grid, Vector2i cell) =>
        !_map.GetTileRef(grid, cell).Tile.IsEmpty && !_map.GetAnchoredEntities(grid, cell).MoveNext(out _) &&
        Blocker(grid, cell, SpawnClearance, spawning: true) == null;

    private bool WaveSite(Entity<MapGridComponent> grid, Vector2i cell, IReadOnlyList<EntityUid> explorers,
        int clearance, out bool covered)
    {
        covered = true;
        if (!CanSpawnAt(grid, cell))
            return false;

        var site = _transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, Center(cell)));
        foreach (var uid in explorers)
        {
            if (!TryComp(uid, out TransformComponent? transform) || transform.MapID != site.MapId)
                continue;
            var body = _transform.GetMapCoordinates(uid, transform);
            if (body.InRange(site, clearance))
                return false;
            var eye = CompOrNull<EyeComponent>(uid);
            var view = eye?.Target is { } target && TryComp(target, out TransformComponent? camera)
                ? _transform.GetMapCoordinates(camera) : body;
            view = new MapCoordinates(view.Position + (eye?.Offset ?? Vector2.Zero), view.MapId);
            // Enclose the entire PVS square, including its corners, even for zoomed eyes.
            var range = _config.GetCVar(CVars.NetMaxUpdateRange) * (eye?.PvsScale ?? 1) / MathF.Sqrt(2);
            var inView = view.InRange(site, range);
            if (!view.InRange(site, ExamineSystemShared.MaxRaycastRange))
            {
                if (inView)
                    return false;
                continue;
            }
            if (eye?.DrawFov != false && !_examine.InRangeUnOccluded(view, site, ExamineSystemShared.MaxRaycastRange, null))
                continue;
            if (inView)
                return false;
            covered = false;
        }
        return true;
    }
}
