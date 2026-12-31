using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.HTN;
using Content.Shared.CCVar;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Moshpit.Server.NPC.Hunting;

/// <summary>Perception supplies a position. Navigation and combat never chase a hidden entity's transform.</summary>
public sealed partial class MarchHunterSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private readonly List<(EntityUid Explorer, Entity<TransformComponent> Body)> _explorers = new();
    private readonly List<Entity<MarchHunterComponent>> _planning = new();
    private readonly List<MarchHunterComponent> _following = new();
    // Scratch index of the routes on live hunters, rebuilt only when someone needs a path.
    private readonly Dictionary<(EntityUid Grid, Vector2i Cell), int> _traffic = new();
    private readonly Dictionary<EntityUid, int> _breaches = new();
    private readonly HashSet<EntityUid> _counted = new();
    private int _cursor;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(SharedPhysicsSystem));
    }

    [SubscribeLocalEvent]
    private void OnInit(Entity<MarchHunterComponent> ent, ref ComponentInit args)
    {
        // Inherit the body and claws without starting a second controller or advertising a ghost role.
        RemComp<HTNComponent>(ent);
        RemComp<GhostTakeoverAvailableComponent>(ent);
        RemComp<GhostRoleComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<MarchHunterComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            Stop(ent);
    }

    /// <summary>At dawn, discard the wave's trail and require a fresh sighting before moving again.</summary>
    public void EndWave(EntityUid uid)
    {
        if (!TryComp<MarchHunterComponent>(uid, out var hunter) || !hunter.Relentless)
            return;

        hunter.Relentless = false;
        Stop((uid, hunter));
    }

    private void Stop(Entity<MarchHunterComponent> ent)
    {
        Forget(ent.Comp);
        ent.Comp.Unreachable.Clear();
        ent.Comp.NextScan = default;
        if (ent.Comp.Moving && TryComp<InputMoverComponent>(ent, out var mover))
            Drive((ent.Owner, ent.Comp, mover), Vector2.Zero);
    }

    public override void Update(float frameTime)
    {
        _explorers.Clear();
        _planning.Clear();
        _following.Clear();
        _traffic.Clear();
        _breaches.Clear();
        if (Count<MarchHunterComponent>() == 0)
            return;

        var players = EntityQueryEnumerator<LongMarchStatusComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out var status, out var xform))
        {
            if (!status.Waiting && _mobs.IsAlive(uid) && !EntityManager.IsQueuedForDeletion(uid))
                _explorers.Add((uid, OuterBody((uid, xform))));
        }

        var enabled = _config.GetCVar(CCVars.NPCEnabled);
        var hunters = EntityQueryEnumerator<MarchHunterComponent, InputMoverComponent, TransformComponent>();
        while (hunters.MoveNext(out var uid, out var hunter, out var mover, out var xform))
        {
            if (!hunter.Running)
                continue;
            if (HasComp<ActorComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind)
            {
                // Relinquish our movement animation without overwriting the player's input.
                SetMoving((uid, hunter), false);
                if (hunter.Target != null || hunter.Unreachable.Count > 0)
                    Stop((uid, hunter));
                continue;
            }
            var direction = Vector2.Zero;
            if (!enabled || _explorers.Count == 0 || !_mobs.IsAlive(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                !TryComp<MapGridComponent>(xform.ParentUid, out var grid))
            {
                if (hunter.Target != null || hunter.Unreachable.Count > 0)
                    Stop((uid, hunter));
            }
            else if (mover.CanMove)
            {
                direction = Hunt((uid, hunter), (xform.ParentUid, grid), xform.LocalPosition);
                if (hunter.Route.Count > 0)
                    _following.Add(hunter);
            }
            if (hunter.Moving || direction != Vector2.Zero)
                Drive((uid, hunter, mover), direction);
        }

        if (_planning.Count == 0)
            return;
        foreach (var hunter in _following)
            CountRoute(hunter);

        // Bound total route work across the whole wave. Rotate the first slice on overloaded ticks.
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < _planning.Count; i++)
        {
            _cursor %= _planning.Count;
            var ent = _planning[_cursor++];
            AdvanceSearch(ent);
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 1.5)
                break;
        }
    }

    private void AdvanceSearch(Entity<MarchHunterComponent> ent)
    {
        var hunter = ent.Comp;
        if (hunter.Search is not { } search || !hunter.Running || EntityManager.IsQueuedForDeletion(ent) ||
            !TryComp<MapGridComponent>(hunter.Grid, out var grid))
            return;

        var route = hunter.Route;
        var traversal = new Traversal(this, ent, (hunter.Grid, grid));
        if (!search.Advance(64, traversal.Cost, route))
            return;

        hunter.Search = null;
        if (route.Count == 0)
        {
            hunter.Unreachable[search.Goal] = _timing.CurTime + hunter.RetryInterval;
            return;
        }
        if (search.NeedsRefresh(route, traversal.Traffic) &&
            TryComp<MovementSpeedModifierComponent>(ent, out var speed) && speed.CurrentSprintSpeed > 0)
        {
            route.Clear();
            hunter.Search = new HuntSearch(search.Start, hunter.LastKnown.Floored(), speed.CurrentSprintSpeed, refreshed: true);
            return;
        }
        CountRoute(hunter);
    }

    private void CountRoute(MarchHunterComponent hunter)
    {
        // A wide obstacle can occupy several consecutive cells of one route.
        _counted.Clear();
        foreach (var step in hunter.Route)
        {
            var key = (hunter.Grid, step.Cell);
            _traffic[key] = _traffic.GetValueOrDefault(key) + 1;
            if (step.Obstacle is { } obstacle && _counted.Add(obstacle))
                _breaches[obstacle] = _breaches.GetValueOrDefault(obstacle) + 1;
        }
    }

    private Vector2 Hunt(Entity<MarchHunterComponent> ent, Entity<MapGridComponent> grid, Vector2 position)
    {
        var hunter = ent.Comp;
        var now = _timing.CurTime;
        if (hunter.Grid != grid.Owner)
        {
            Forget(hunter);
            hunter.Unreachable.Clear();
            hunter.Grid = grid.Owner;
            hunter.NextScan = now;
        }
        if (now >= hunter.NextScan)
            Scan(ent, position, now);
        if (hunter.Target is not { } target)
            return Vector2.Zero;
        if (!hunter.Tracking && now >= hunter.ForgetAt)
        {
            Forget(hunter);
            return Vector2.Zero;
        }

        if (hunter.Pry != null)
        {
            if (_doAfter.IsRunning(hunter.Pry) && IsClosed(hunter.PryDoor))
                return Vector2.Zero;
            CancelPry(hunter);
        }

        if (hunter.Tracking && TryComp<MeleeWeaponComponent>(ent, out var claws) &&
            Vector2.DistanceSquared(position, hunter.LastKnown) <= claws.Range * claws.Range &&
            TryComp<LongMarchStatusComponent>(target, out var status) && !status.Waiting &&
            _mobs.IsAlive(target) && !EntityManager.IsQueuedForDeletion(target) &&
            Engage((ent.Owner, hunter, claws), target))
            return Vector2.Zero;

        var cell = position.Floored();
        var goal = hunter.LastKnown.Floored();
        var route = hunter.Route;
        if (cell == goal)
        {
            ResetRoute(hunter);
            var delta = hunter.LastKnown - position;
            if (delta.LengthSquared() > hunter.WaypointTolerance * hunter.WaypointTolerance)
                return Vector2.Normalize(delta);
            if (!hunter.Tracking)
                Forget(hunter);
            return Vector2.Zero;
        }

        // The destination may have changed during a long search or pry. Check the route
        // we actually received, even if the explorer has stopped moving since then.
        if (hunter.Search != null && hunter.Search.Start != cell ||
            route.Count > 0 && ((route[^1].Cell - cell).LengthSquared > 2 || GoalMoved(hunter, position, goal)))
            ResetRoute(hunter);
        if (route.Count > 0 && Vector2.DistanceSquared(position, Center(route[^1].Cell)) <=
            hunter.WaypointTolerance * hunter.WaypointTolerance)
        {
            route.RemoveAt(route.Count - 1);
            hunter.Approaching = null;
        }
        if (route.Count == 0)
        {
            if (!hunter.Unreachable.ContainsKey(goal) && TryComp<MovementSpeedModifierComponent>(ent, out var speed) &&
                speed.CurrentSprintSpeed > 0)
            {
                hunter.Search ??= new HuntSearch(cell, goal, speed.CurrentSprintSpeed);
                _planning.Add(ent);
            }
            return Vector2.Zero;
        }

        var next = route[^1].Cell;
        if (ResolveObstacle(ent, grid, route[^1]))
        {
            hunter.Approaching = null;
            return Vector2.Zero;
        }
        if (hunter.Approaching != next)
        {
            hunter.Approaching = next;
            hunter.StuckAt = now + hunter.StuckTimeout;
        }
        else if (now >= hunter.StuckAt)
        {
            Avoid(ent.Comp, next);
            return Vector2.Zero;
        }
        return Vector2.Normalize(Center(next) - position);
    }

    private static bool GoalMoved(MarchHunterComponent hunter, Vector2 position, Vector2i goal)
    {
        var planned = hunter.Route[0].Cell;
        var distance = Vector2.DistanceSquared(position, hunter.LastKnown);
        return planned != goal && Vector2.DistanceSquared(planned, goal) >= distance * hunter.RepathRatio * hunter.RepathRatio;
    }

    private Entity<TransformComponent> OuterBody(Entity<TransformComponent> ent)
    {
        if (ent.Comp.ParentUid != ent.Comp.GridUid && _containers.TryGetOuterContainer(ent.Owner, ent.Comp, out var outer))
            return (outer.Owner, Transform(outer.Owner));
        return ent;
    }

    private bool Engage(Entity<MarchHunterComponent, MeleeWeaponComponent> hunter, EntityUid target)
    {
        // A locker can close between perception ticks. Never send a melee hit to its contents.
        var body = OuterBody((target, Transform(target)));
        if (body.Comp.ParentUid != hunter.Comp1.Grid || body.Owner != target && !hunter.Comp1.Relentless ||
            !_interaction.InRangeUnobstructed(hunter.Owner, body.Owner, hunter.Comp2.Range))
            return false;

        if (body.Owner == target)
            ResetRoute(hunter.Comp1);
        Strike(hunter, body.Owner);
        return true;
    }

    private void Scan(Entity<MarchHunterComponent> ent, Vector2 origin, TimeSpan now)
    {
        var hunter = ent.Comp;
        hunter.NextScan = now + hunter.ScanInterval;
        foreach (var (cell, retryAt) in hunter.Unreachable)
        {
            if (now >= retryAt)
                hunter.Unreachable.Remove(cell);
        }

        var best = hunter.Relentless ? float.PositiveInfinity : hunter.Sight * hunter.Sight;
        EntityUid? target = null;
        var lastKnown = hunter.LastKnown;
        foreach (var (uid, body) in _explorers)
        {
            var transform = body.Comp;
            if (transform.ParentUid != hunter.Grid || body.Owner != uid && !hunter.Relentless ||
                hunter.Unreachable.ContainsKey(transform.LocalPosition.Floored()))
                continue;
            var distance = Vector2.DistanceSquared(origin, transform.LocalPosition);
            if (distance > best || !hunter.Relentless && !_examine.InRangeUnOccluded(ent.Owner, uid, hunter.Sight))
                continue;
            best = distance;
            target = uid;
            lastKnown = transform.LocalPosition;
        }

        if (target == null)
        {
            hunter.Tracking = false;
            if (hunter.Relentless)
                Forget(hunter);
            return;
        }
        if (target != hunter.Target)
            Forget(hunter);
        hunter.Target = target;
        hunter.Tracking = true;
        hunter.LastKnown = lastKnown;
        hunter.ForgetAt = now + hunter.Memory;
    }

    private static Vector2 Center(Vector2i at) => (Vector2) at + new Vector2(0.5f);

    private static void ResetRoute(MarchHunterComponent hunter)
    {
        hunter.Search = null;
        hunter.Route.Clear();
        hunter.Approaching = null;
    }

    private void Avoid(MarchHunterComponent hunter, Vector2i cell)
    {
        hunter.Avoid = cell;
        hunter.AvoidUntil = _timing.CurTime + hunter.RetryInterval;
        ResetRoute(hunter);
    }

    private void CancelPry(MarchHunterComponent hunter)
    {
        var id = hunter.Pry;
        hunter.Pry = null;
        hunter.PryDoor = default;
        if (_doAfter.IsRunning(id))
            _doAfter.Cancel(id);
    }

    private void Forget(MarchHunterComponent hunter)
    {
        CancelPry(hunter);
        ResetRoute(hunter);
        hunter.Target = null;
        hunter.LastKnown = default;
        hunter.ForgetAt = default;
        hunter.Tracking = false;
        hunter.Avoid = null;
    }

    private void Drive(Entity<MarchHunterComponent, InputMoverComponent> ent, Vector2 direction)
    {
        var mover = ent.Comp2;
        // Long March uses grid-local waypoints. The mover applies the relative rotation itself.
        if (direction != Vector2.Zero)
        {
            var rotation = _transform.GetWorldRotation(Transform(ent.Comp1.Grid));
            if (_config.GetCVar(CCVars.RelativeMovement))
                rotation -= _mover.GetParentGridAngle(mover);
            direction = rotation.RotateVec(direction);
        }
        mover.CurTickWalkMovement = Vector2.Zero;
        mover.CurTickSprintMovement = direction;
        mover.LastInputTick = _timing.CurTick;
        mover.LastInputSubTick = ushort.MaxValue;
        SetMoving(ent, direction != Vector2.Zero);
    }

    private void SetMoving(Entity<MarchHunterComponent> ent, bool moving)
    {
        if (moving == ent.Comp.Moving)
            return;
        ent.Comp.Moving = moving;
        var ev = new SpriteMoveEvent(moving);
        RaiseLocalEvent(ent.Owner, ref ev);
    }
}
