using System;
using System.Numerics;
using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.Events;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.NPC;

[ByRefEvent]
public struct WreckGuardTargetAttemptEvent
{
    public bool Cancelled;
}

[RegisterComponent]
public sealed partial class WreckGuardComponent : Component
{
    [DataField(required: true)] public float SightRange;
    [DataField(required: true)] public float LeashRange;
    [DataField] public TimeSpan PursuitDuration;
    [DataField(required: true)] public float MeleeApproachRange;
    [DataField] public float MissChance;
    [DataField(required: true)] public CollisionGroup CollisionMask;
    [DataField(required: true)] public float FlightClearance;
    [DataField(required: true)] public float HomeTolerance;
    [DataField(required: true)] public float ArrivalRange;
    [DataField(required: true)] public float RepathRange;
    [DataField(required: true)] public float WaypointRange;
    [DataField] public float[] DetourOffsets = [];

    public EntityCoordinates Home;
    public TimeSpan NextScan;
    public EntityUid? Target;
    public TimeSpan PursueUntil;
}

/// <summary>Keep the guard on the normal NPC update budget and stop it when its HTN sleeps.</summary>
public sealed partial class WreckGuardOperator : HTNOperator
{
    [Dependency] private WreckGuardSystem _guards = default!;

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        _guards.Guard(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        return HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        _guards.Stop(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
    }
}

public sealed partial class WreckGuardSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private NPCSteeringSystem _steering = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WreckGuardComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WreckGuardComponent, NPCSteeringEvent>(OnSteer);
    }

    private void OnMapInit(Entity<WreckGuardComponent> guard, ref MapInitEvent args)
    {
        // Keep the spawn point in the wreck's frame, even when the guard leaves its grid.
        guard.Comp.Home = Transform(guard).Coordinates;
    }

    private void OnSteer(Entity<WreckGuardComponent> guard, ref NPCSteeringEvent args)
    {
        // Blended interest would keep applying full thrust after arrival, even with no new input.
        if (args.Transform.Coordinates.TryDistance(EntityManager, args.Steering.Coordinates, out var distance) &&
            distance <= args.Steering.Range)
            Array.Clear(args.Steering.Interest);
    }

    internal void Guard(EntityUid uid)
    {
        if (!TryComp<WreckGuardComponent>(uid, out var guard) || guard.NextScan > _timing.CurTime)
            return;

        guard.NextScan = _timing.CurTime + TimeSpan.FromSeconds(0.25);
        var xform = Transform(uid);
        if (!xform.Coordinates.TryDistance(EntityManager, guard.Home, out var homeDistance))
        {
            Stop(uid);
            return;
        }

        if (TryComp<NPCSteeringComponent>(uid, out var steering) && steering.Status == SteeringStatus.NoPath)
        {
            Stop(uid);
            guard.NextScan = _timing.CurTime + TimeSpan.FromSeconds(1);
            return;
        }

        var visible = false;
        guard.Target = homeDistance <= guard.LeashRange ? FindTarget(uid, guard, xform, out visible) : null;
        if (guard.Target is { } target && visible)
        {
            var melee = EnsureComp<NPCMeleeCombatComponent>(uid);
            melee.Target = target;
            melee.MissChance = guard.MissChance;
            Seek(uid, new EntityCoordinates(target, Vector2.Zero), guard.MeleeApproachRange);
            return;
        }

        // The melee system also steers straight at its target. Release it before taking a detour.
        RemComp<NPCMeleeCombatComponent>(uid);
        if (guard.Target is { } hidden)
            RouteAroundObstacle(uid, guard, xform, new EntityCoordinates(hidden, Vector2.Zero));
        else if (homeDistance <= guard.HomeTolerance)
            _steering.Unregister(uid);
        else if (homeDistance > 2 * guard.LeashRange ||
                 Clear(guard, _transform.GetMapCoordinates(xform), _transform.ToMapCoordinates(guard.Home)))
            Seek(uid, guard.Home, guard.ArrivalRange);
        else
            RouteAroundObstacle(uid, guard, xform, guard.Home);
    }

    private EntityUid? FindTarget(EntityUid uid, WreckGuardComponent guard, TransformComponent xform, out bool visible)
    {
        EntityUid? nearest = null;
        EntityUid? remembered = null;
        var range = guard.SightRange;
        foreach (var target in _factions.GetNearbyHostiles(uid, guard.SightRange))
        {
            if (!_mobs.IsAlive(target))
                continue;

            var attempt = new WreckGuardTargetAttemptEvent();
            RaiseLocalEvent(target, ref attempt);
            if (attempt.Cancelled)
                continue;

            var other = Transform(target);
            if (!xform.Coordinates.TryDistance(EntityManager, other.Coordinates, out var distance) || distance > range ||
                !guard.Home.TryDistance(EntityManager, other.Coordinates, out var fromHome) || fromHome > guard.LeashRange)
                continue;

            if (!_interaction.InRangeUnobstructed(uid, target, guard.SightRange, guard.CollisionMask))
            {
                // Briefly follow a known target around a corner, never acquire one through a bulkhead.
                if (guard.Target == target && guard.PursueUntil > _timing.CurTime)
                    remembered = target;
                continue;
            }

            nearest = target;
            range = distance;
        }

        visible = nearest != null;
        if (visible)
            guard.PursueUntil = _timing.CurTime + guard.PursuitDuration;
        return nearest ?? remembered;
    }

    private void RouteAroundObstacle(EntityUid uid, WreckGuardComponent guard, TransformComponent xform, EntityCoordinates destination)
    {
        if (xform.GridUid != null && xform.GridUid == _transform.GetGrid(destination))
        {
            // On a common deck let the stock floor graph plan around bulkheads.
            Seek(uid, destination, guard.ArrivalRange, guard.RepathRange);
            return;
        }

        // No connected floor graph: try one bend around the first obstruction. Check both legs
        // for the guard's width and re-evaluate on the next scan as the grids move.
        var start = _transform.GetMapCoordinates(xform);
        var end = _transform.ToMapCoordinates(destination);
        var forward = Vector2.Normalize(end.Position - start.Position);
        var distance = _interaction.UnobstructedDistance(start, end, (int) guard.CollisionMask);
        var obstacle = start.Offset(forward * (distance + 0.5f));
        var side = new Vector2(-forward.Y, forward.X);
        foreach (var offset in guard.DetourOffsets)
        {
            var via = obstacle.Offset(side * offset);
            if (!Fits(guard, start, via) || !Fits(guard, via, end))
                continue;

            Seek(uid, _transform.ToCoordinates(via), guard.WaypointRange);
            return;
        }

        _steering.Unregister(uid);
    }

    private bool Fits(WreckGuardComponent guard, MapCoordinates start, MapCoordinates end)
    {
        var direction = Vector2.Normalize(end.Position - start.Position);
        var edge = new Vector2(-direction.Y, direction.X) * guard.FlightClearance;
        return Clear(guard, start, end) &&
               Clear(guard, start.Offset(edge), end.Offset(edge)) &&
               Clear(guard, start.Offset(-edge), end.Offset(-edge));
    }

    private bool Clear(WreckGuardComponent guard, MapCoordinates start, MapCoordinates end)
    {
        return _interaction.InRangeUnobstructed(start, end, 0f, guard.CollisionMask);
    }

    private void Seek(EntityUid uid, EntityCoordinates destination, float range, float? repathRange = null)
    {
        // RepathRange is the distance below which NPC steering seeks directly with local
        // collision avoidance. Drop any old floor path when switching to free flight.
        var steering = _steering.Register(uid, destination);
        if (repathRange == null && (steering.Pathfind || steering.CurrentPath.Count > 0))
        {
            _steering.Unregister(uid, steering);
            steering = _steering.Register(uid, destination);
        }
        steering.Range = range;
        steering.RepathRange = repathRange ?? float.MaxValue;
    }

    internal void Stop(EntityUid uid)
    {
        RemComp<NPCMeleeCombatComponent>(uid);
        _steering.Unregister(uid);
    }
}
