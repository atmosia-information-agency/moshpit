using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Interaction;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed partial class SpaceBlockDragSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private InputSystem _input = default!;
    [Dependency] private IInputManager _mouse = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SpaceBlockBridgeSystem _bridge = default!;

    private TimeSpan? _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_timing.IsFirstTimePredicted)
            return;

        if (_input.CmdStates.GetState(EngineKeyFunctions.Use) != BoundKeyState.Down ||
            _players.LocalEntity is not { } user || !HasComp<SpaceBlockPlayerComponent>(user))
        {
            _next = null;
            return;
        }

        // The initial click belongs to the normal interaction system. A hold repeats as the player moves.
        var now = _timing.CurTime;
        _next ??= now + TimeSpan.FromSeconds(0.12);
        if (now < _next)
            return;
        _next = now + TimeSpan.FromSeconds(0.1);

        var xform = Transform(user);
        var cursor = _eye.PixelToMap(_mouse.MouseScreenPosition);
        if (cursor.MapId != xform.MapID || xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var mapGrid))
            return;

        var aim = cursor.Position - _transform.GetWorldPosition(xform);
        var cell = _map.TileIndicesFor(grid, mapGrid, cursor);
        if (aim.LengthSquared() > SharedInteractionSystem.InteractionRangeSquared)
        {
            // Holding far ahead continuously extends a straight path, without pixel-perfect aiming at the edge.
            var local = Vector2.TransformNormal(aim, _transform.GetInvWorldMatrix(grid));
            var step = MathF.Abs(local.X) >= MathF.Abs(local.Y)
                ? new Vector2i(Math.Sign(local.X), 0)
                : new Vector2i(0, Math.Sign(local.Y));
            cell = _transform.GetGridTilePositionOrDefault((user, xform), mapGrid) + step;
        }

        if (_bridge.CanBuild(user, (grid, mapGrid), cell))
            RaisePredictiveEvent(new SpaceBlockBuildEvent(GetNetEntity(grid), cell));
    }
}
