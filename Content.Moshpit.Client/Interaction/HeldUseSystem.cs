using System;
using System.Numerics;
using Content.Shared.CombatMode;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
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
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.Interaction;

/// <summary>Set RepeatDelay to opt into repeats. Normal interaction still handles the initial click.</summary>
[ByRefEvent]
public struct HeldUseStartEvent(EntityUid user, EntityCoordinates coordinates)
{
    public readonly EntityUid User = user;
    public readonly EntityCoordinates Coordinates = coordinates;
    public TimeSpan? RepeatDelay;
}

/// <summary>Set RepeatDelay when acted on. Otherwise the next update can try again immediately.</summary>
[ByRefEvent]
public struct HeldUseRepeatEvent(EntityUid user, MapCoordinates cursor, Vector2 aim)
{
    public readonly EntityUid User = user;
    public readonly MapCoordinates Cursor = cursor;
    public readonly Vector2 Aim = aim;
    public TimeSpan? RepeatDelay;
}

public sealed partial class HeldUseSystem : EntitySystem
{
    [Dependency] private PlacementSystem _placement = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private InputSystem _input = default!;
    [Dependency] private IInputManager _mouse = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;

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
        // A hand swap can start and finish between repeats.
        if (_held == uid)
            _held = null;
    }

    private bool OnUse(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (_input.Predicted)
            return false;

        _held = null;
        if (args.State != BoundKeyState.Down || _placement.Hijack != null || _players.LocalEntity is not { } user ||
            _combat.IsInCombatMode(user) || !_hands.TryGetActiveItem(user, out var held))
            return false;

        var start = new HeldUseStartEvent(user, args.Coordinates);
        RaiseLocalEvent(held.Value, ref start);
        if (start.RepeatDelay is { } delay)
        {
            _held = held;
            _next = _timing.CurTime + delay;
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
        var repeat = new HeldUseRepeatEvent(user, cursor, aim);
        RaiseLocalEvent(held, ref repeat);
        if (repeat.RepeatDelay is { } delay)
            _next = _timing.CurTime + delay;
    }
}
