using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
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
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class WreckGuardComponent : Component
{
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
    private const float Sight = 9f;
    private const float Leash = 12f;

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
        guard.Target = homeDistance <= Leash ? FindTarget(uid, guard, xform, out visible) : null;
        if (guard.Target is { } target && visible)
        {
            var melee = EnsureComp<NPCMeleeCombatComponent>(uid);
            melee.Target = target;
            melee.MissChance = 0.2f;
            Seek(uid, new EntityCoordinates(target, Vector2.Zero), 1.1f);
            return;
        }

        // The melee system also steers straight at its target. Release it before taking a detour.
        RemComp<NPCMeleeCombatComponent>(uid);
        if (guard.Target is { } hidden)
            RouteAroundObstacle(uid, xform, new EntityCoordinates(hidden, Vector2.Zero));
        else if (homeDistance <= 0.45f)
            _steering.Unregister(uid);
        else if (homeDistance > 2 * Leash || Clear(_transform.GetMapCoordinates(uid), _transform.ToMapCoordinates(guard.Home)))
            Seek(uid, guard.Home, 0.35f);
        else
            RouteAroundObstacle(uid, xform, guard.Home);
    }

    private EntityUid? FindTarget(EntityUid uid, WreckGuardComponent guard, TransformComponent xform, out bool visible)
    {
        EntityUid? nearest = null;
        EntityUid? remembered = null;
        var range = Sight;
        foreach (var target in _factions.GetNearbyHostiles(uid, Sight))
        {
            if (!_mobs.IsAlive(target) ||
                TryComp<SpaceBlockPlayerComponent>(target, out var player) &&
                (player.Watching || player.ProtectionUntil > _timing.CurTime))
                continue;

            var other = Transform(target);
            if (!xform.Coordinates.TryDistance(EntityManager, other.Coordinates, out var distance) || distance > range ||
                !guard.Home.TryDistance(EntityManager, other.Coordinates, out var fromHome) || fromHome > Leash)
                continue;

            if (!_interaction.InRangeUnobstructed(uid, target, Sight, CollisionGroup.FlyingMobMask))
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
            guard.PursueUntil = _timing.CurTime + TimeSpan.FromSeconds(2);
        return nearest ?? remembered;
    }

    private void RouteAroundObstacle(EntityUid uid, TransformComponent xform, EntityCoordinates destination)
    {
        if (xform.GridUid != null && xform.GridUid == _transform.GetGrid(destination))
        {
            // On a common deck let the stock floor graph plan around bulkheads.
            Seek(uid, destination, 0.35f, direct: false);
            return;
        }

        // No connected floor graph: try one bend around the first obstruction. Check both legs
        // for the carp's width and re-evaluate on the next scan as the grids move.
        var start = _transform.GetMapCoordinates(uid);
        var end = _transform.ToMapCoordinates(destination);
        var forward = Vector2.Normalize(end.Position - start.Position);
        var distance = _interaction.UnobstructedDistance(start, end, (int) CollisionGroup.FlyingMobMask);
        var obstacle = start.Offset(forward * (distance + 0.5f));
        var side = new Vector2(-forward.Y, forward.X);
        ReadOnlySpan<float> offsets = [1.5f, -1.5f, 2.5f, -2.5f, 3.5f, -3.5f];
        foreach (var offset in offsets)
        {
            var via = obstacle.Offset(side * offset);
            if (!Fits(start, via) || !Fits(via, end))
                continue;

            Seek(uid, _transform.ToCoordinates(via), 0.25f);
            return;
        }

        _steering.Unregister(uid);
    }

    private bool Fits(MapCoordinates start, MapCoordinates end)
    {
        var direction = Vector2.Normalize(end.Position - start.Position);
        var edge = new Vector2(-direction.Y, direction.X) * 0.4f;
        return Clear(start, end) &&
               Clear(start.Offset(edge), end.Offset(edge)) &&
               Clear(start.Offset(-edge), end.Offset(-edge));
    }

    private bool Clear(MapCoordinates start, MapCoordinates end)
    {
        return _interaction.InRangeUnobstructed(start, end, 0f, CollisionGroup.FlyingMobMask);
    }

    private void Seek(EntityUid uid, EntityCoordinates destination, float range, bool direct = true)
    {
        // RepathRange is the distance below which NPC steering seeks directly with local
        // collision avoidance. Drop any old floor path when switching to free flight.
        var steering = _steering.Register(uid, destination);
        if (direct && (steering.Pathfind || steering.CurrentPath.Count > 0))
        {
            _steering.Unregister(uid, steering);
            steering = _steering.Register(uid, destination);
        }
        steering.Range = range;
        steering.RepathRange = direct ? float.MaxValue : 1.5f;
    }

    internal void Stop(EntityUid uid)
    {
        RemComp<NPCMeleeCombatComponent>(uid);
        _steering.Unregister(uid);
    }
}
