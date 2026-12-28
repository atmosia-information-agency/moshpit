using System;
using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Controllers;

namespace Content.Moshpit.Shared.SpaceBlock;

[ByRefEvent]
public sealed partial class ToggleSpaceBlockEdgeGuardEvent : InstantActionEvent;

/// <summary>Limit manual steps after movement input, before the physics solver, on both simulation hosts.</summary>
public sealed partial class SpaceBlockEdgeGuardSystem : VirtualController
{
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedMapSystem _map = default!;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedMoverController));
        base.Initialize();
    }

    public override void UpdateBeforeSolve(bool prediction, float frameTime)
    {
        var players = EntityQueryEnumerator<SpaceBlockPlayerComponent, InputMoverComponent, PhysicsComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out var player, out var input, out var body, out var xform))
        {
            if (!player.EdgeGuard || player.Watching || prediction && !body.Predict ||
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
            var probe = step * (frameTime + 0.05f);
            probe = Vector2.Clamp(probe, new Vector2(-0.49f), new Vector2(0.49f));
            if (Supported(grid, deck, position + probe))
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
        }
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
