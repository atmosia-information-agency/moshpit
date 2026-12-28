using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Interaction;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.CombatMode;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Tiles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.Placement;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.Interaction;

public sealed partial class HeldUseSystem : EntitySystem
{
    [Dependency] private PlacementSystem _placement = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private InputSystem _input = default!;
    [Dependency] private IInputManager _mouse = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private FloorDragSystem _floors = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;

    private static readonly TimeSpan BuildInterval = TimeSpan.FromSeconds(0.1);
    private readonly HashSet<(EntityUid Grid, Vector2i Cell)> _visited = new();
    private EntityUid? _held;
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ItemComponent, HandDeselectedEvent>(OnDeselected);
        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.Use, new PointerInputCmdHandler(OnUse, ignoreUp: false, outsidePrediction: true),
                new[] { typeof(SharedInteractionSystem) })
            .Register<HeldUseSystem>();
    }

    public override void Shutdown()
    {
        CommandBinds.Unregister<HeldUseSystem>();
        base.Shutdown();
    }

    private void OnDeselected(EntityUid uid, ItemComponent item, HandDeselectedEvent args)
    {
        // A hand swap can start and finish between two scanner pulses or tile placements.
        if (_held == uid)
            _held = null;
    }

    private bool OnUse(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (_input.Predicted)
            return false;

        _visited.Clear();
        _held = null;
        if (args.State != BoundKeyState.Down || _placement.Hijack != null || _players.LocalEntity is not { } user ||
            _combat.IsInCombatMode(user) || !_hands.TryGetActiveItem(user, out var held))
            return false;

        if (TryComp<SpaceBlockScannerComponent>(held, out var scanner))
        {
            _held = held;
            _next = _timing.CurTime + scanner.Cooldown;
        }
        else if (HasComp<FloorTileComponent>(held))
        {
            _held = held;
            _next = _timing.CurTime + BuildInterval;
            // Normal interaction owns the initial press. Record its actual coordinates before the
            // mouse moves, but don't skip a distant bridge cell that the player hasn't reached yet.
            var click = args.Coordinates.AlignWithClosestGridTile();
            if (TryComp<MapGridComponent>(click.EntityId, out var grid) &&
                _transform.InRange(Transform(user).Coordinates, args.Coordinates, SharedInteractionSystem.InteractionRange))
                _visited.Add((click.EntityId, _map.CoordinatesToTile(click.EntityId, grid, click)));
        }
        return false;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_timing.IsFirstTimePredicted || _held == null || _timing.CurTime < _next ||
            _input.CmdStates.GetState(EngineKeyFunctions.Use) != BoundKeyState.Down)
            return;

        ContinueUse(_eye.PixelToMap(_mouse.MouseScreenPosition));
    }

    public void ContinueUse(MapCoordinates cursor)
    {
        if (_held is not { } held || _placement.Hijack != null || _players.LocalEntity is not { } user || _combat.IsInCombatMode(user) ||
            !_hands.TryGetActiveItem(user, out var item) || item != held)
        {
            _held = null;
            return;
        }

        var xform = Transform(user);
        if (cursor.MapId != xform.MapID)
            return;

        var aim = cursor.Position - _transform.GetWorldPosition(xform);
        if (TryComp<SpaceBlockScannerComponent>(held, out var scanner))
        {
            _next = _timing.CurTime + scanner.Cooldown;
            RaiseNetworkEvent(new SpaceBlockScanEvent(aim));
            return;
        }

        if (aim.LengthSquared() <= SharedInteractionSystem.InteractionRangeSquared)
        {
            var target = _transform.ToCoordinates(cursor).AlignWithClosestGridTile();
            if (TryComp<MapGridComponent>(target.EntityId, out var grid))
                Paint(user, held, (target.EntityId, grid), _map.CoordinatesToTile(target.EntityId, grid, target));
        }
        else if (xform.GridUid is { } current && TryComp<MapGridComponent>(current, out var mapGrid))
        {
            // Aim far ahead to build a straight path while walking, including on a moving grid.
            var local = Vector2.TransformNormal(aim, _transform.GetInvWorldMatrix(current));
            var step = MathF.Abs(local.X) >= MathF.Abs(local.Y)
                ? new Vector2i(Math.Sign(local.X), 0)
                : new Vector2i(0, Math.Sign(local.Y));
            Paint(user, held, (current, mapGrid), _transform.GetGridTilePositionOrDefault((user, xform), mapGrid) + step);
        }
    }

    private void Paint(EntityUid user, EntityUid item, Entity<MapGridComponent> grid, Vector2i cell)
    {
        var key = (grid.Owner, cell);
        if (_visited.Contains(key) || !_floors.CanBuild(user, item, grid, cell, out var baseTile))
            return;

        _visited.Add(key);
        _next = _timing.CurTime + BuildInterval;
        RaisePredictiveEvent(new FloorDragEvent(GetNetEntity(grid), cell, GetNetEntity(item), baseTile));
    }
}
