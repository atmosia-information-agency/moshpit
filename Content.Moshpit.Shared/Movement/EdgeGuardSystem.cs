using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Maps;
using Content.Shared.Actions;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;
using Robust.Shared.Timing;

namespace Content.Moshpit.Shared.Movement;

/// <summary>Limit manual steps after movement input, before the physics solver, on both simulation hosts.</summary>
public sealed partial class EdgeGuardSystem : VirtualController
{
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    private List<Entity<MapGridComponent>> _nearby = new();

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedMoverController));
        base.Initialize();
        if (_net.IsServer)
        {
            SubscribeLocalEvent<EdgeGuardComponent, MapInitEvent>(OnInit);
            SubscribeLocalEvent<EdgeGuardComponent, ComponentShutdown>(OnShutdown);
            SubscribeLocalEvent<EdgeGuardComponent, ToggleEdgeGuardEvent>(OnToggle);
        }
    }

    private void OnInit(Entity<EdgeGuardComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.ToggleAction is not { } action)
            return;

        ent.Comp.Action = _actions.AddAction(ent, action);
        _actions.SetToggled(ent.Comp.Action, ent.Comp.Enabled);
    }

    public void SetEnabled(Entity<EdgeGuardComponent> ent, bool enabled)
    {
        if (ent.Comp.Enabled == enabled)
            return;

        ent.Comp.Enabled = enabled;
        _actions.SetToggled(ent.Comp.Action, enabled);
        Dirty(ent);
    }

    private void OnShutdown(Entity<EdgeGuardComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Comp.Action);
    }

    private void OnToggle(Entity<EdgeGuardComponent> ent, ref ToggleEdgeGuardEvent args)
    {
        if (args.Handled)
            return;

        SetEnabled(ent, !ent.Comp.Enabled);
        args.Handled = true;
        var toggled = new EdgeGuardToggledEvent(ent.Comp.Enabled);
        RaiseLocalEvent(ent, ref toggled);
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        var players = EntityQueryEnumerator<EdgeGuardComponent, InputMoverComponent, PhysicsComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out var guard, out var input, out var body, out var xform))
        {
            if (!guard.Enabled || prediction && !body.Predict ||
                body.BodyStatus != BodyStatus.OnGround || !_mover.UseMobMovement(uid) ||
                xform.GridUid is not { } grid || xform.ParentUid != grid)
                continue;

            var wish = _mover.GetWishDir((uid, input));
            // The mover only accelerates up to the requested speed along the input axis.
            // Faster motion along it came from an impulse, even if a key is still held.
            var along = Vector2.Dot(wish, body.LinearVelocity);
            if (along <= 0 || along > wish.LengthSquared() + 0.001f)
                continue;

            // Work in deck axes. The body's velocity excludes the motion of the grid it rides.
            var rotation = TransformSystem.GetWorldRotation(grid);
            var step = (-rotation).RotateVec(body.LinearVelocity);
            var intention = (-rotation).RotateVec(wish);
            var deck = Comp<MapGridComponent>(grid);
            var position = xform.LocalPosition;
            // Include the short coast after releasing a key. Never look past the next tile.
            var horizon = MathF.Min(frameTime + 0.05f, 0.49f / MathF.Max(MathF.Abs(step.X), MathF.Abs(step.Y)));
            var probe = step * horizon;
            if (Supported(grid, deck, position + probe))
                continue;

            if (guard.SafeDistance > 0 &&
                TileRay.Cast(_map, (grid, deck), position, step, horizon, empty: true) is { } exit &&
                HasLanding(uid, body, xform, step, exit, guard.SafeDistance))
                continue;

            // Slide along a ledge when just one component of diagonal input would leave it.
            var blockedX = !Supported(grid, deck, position + new Vector2(probe.X, 0));
            var blockedY = !Supported(grid, deck, position + new Vector2(0, probe.Y));
            var manualX = step.X * intention.X > 0.0001f;
            var manualY = step.Y * intention.Y > 0.0001f;
            if (!blockedX && !blockedY)
            {
                // At a missing diagonal, prefer sliding along the faster axis. Never cancel a sideways push.
                blockedX = manualX && (!manualY || MathF.Abs(step.X) < MathF.Abs(step.Y));
                blockedY = !blockedX;
            }
            var blockX = blockedX && manualX;
            var blockY = blockedY && manualY;
            if (!blockX && !blockY)
                continue;
            if (blockX)
                step.X = 0;
            if (blockY)
                step.Y = 0;
            PhysicsSystem.SetLinearVelocity(uid, rotation.RotateVec(step), body: body);
            if (_net.IsServer && _timing.CurTime >= guard.NextPopup)
            {
                guard.NextPopup = _timing.CurTime + TimeSpan.FromSeconds(5);
                _popup.PopupEntity(Loc.GetString("edge-guard-blocked"), uid, uid);
            }
        }
    }

    private bool HasLanding(EntityUid uid, PhysicsComponent body, TransformComponent xform, Vector2 step,
        (TileRef Tile, float Distance) exit, float range)
    {
        // A jumper carries the launch grid's motion into space.
        var motion = PhysicsSystem.GetMapLinearVelocity(uid, body, xform);
        var speed = motion.Length();
        if (speed < 0.01f)
            return false;

        var position = TransformSystem.GetWorldPosition(xform);
        var exitTime = exit.Distance;
        var start = position + motion * exitTime;
        var bounds = Box2.CenteredAround(start, new Vector2(2 * (range + 0.2f)));
        _map.FindGridsIntersecting(xform.MapID, bounds, ref _nearby, approx: true, includeMap: false);
        var found = false;
        foreach (var grid in _nearby)
        {
            // Start in the first empty cell even when the exact boundary rounds onto the launch tile.
            var relative = step;
            var origin = xform.LocalPosition;
            Vector2i? firstCell = exit.Tile.GridIndices;
            if (grid.Owner != xform.GridUid)
            {
                var inverse = TransformSystem.GetInvWorldMatrix(grid.Owner);
                origin = Vector2.Transform(position, inverse);
                var drift = PhysicsSystem.GetLinearVelocity(grid.Owner, origin);
                relative = Vector2.TransformNormal(motion - drift, inverse);
                firstCell = null;
            }

            // Scale relative travel per metre of world displacement. Allow for transform roundoff at full range.
            var takeoff = origin + relative * exitTime;
            if (TileRay.Cast(_map, grid, takeoff, relative / speed, range + 0.0001f, firstCell: firstCell) == null)
                continue;

            found = true;
            break;
        }
        _nearby.Clear();
        return found;
    }

    private bool Supported(EntityUid grid, MapGridComponent deck, Vector2 position)
    {
        var coordinates = new EntityCoordinates(grid, position);
        if (_map.TryGetTileRef(grid, deck, coordinates, out var tile) && !tile.Tile.IsEmpty)
            return true;

        // A flush transition to another grid is walkable too.
        return _map.TryFindGridAt(TransformSystem.ToMapCoordinates(coordinates), out _, out _);
    }
}
