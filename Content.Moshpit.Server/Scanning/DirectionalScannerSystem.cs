using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Maps;
using Content.Moshpit.Shared.Scanning;
using Content.Server.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.Scanning;

[ByRefEvent]
public struct RepeatScanAttemptEvent
{
    public bool Cancelled;
}

public sealed partial class DirectionalScannerSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DirectionalScannerComponent, AfterInteractEvent>(OnScan);
        SubscribeNetworkEvent<DirectionalScanEvent>(OnRepeat);
    }

    private void OnRepeat(DirectionalScanEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } user ||
            !_hands.TryGetActiveItem(user, out var held) || !TryComp<DirectionalScannerComponent>(held, out var scanner) ||
            _combat.IsInCombatMode(user) || !_actions.CanInteract(user, held.Value))
            return;

        // Repeat messages bypass AfterInteract, so validate the current holder on every pulse.
        var attempt = new RepeatScanAttemptEvent();
        RaiseLocalEvent(user, ref attempt);
        if (!attempt.Cancelled)
            Pulse((held.Value, scanner), user, args.Aim);
    }

    private void OnScan(Entity<DirectionalScannerComponent> scanner, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        var start = _transform.GetMapCoordinates(args.User);
        var target = _transform.ToMapCoordinates(args.ClickLocation);
        if (start.MapId == target.MapId)
            args.Handled = Pulse(scanner, args.User, target.Position - start.Position);
    }

    private bool Pulse(Entity<DirectionalScannerComponent> device, EntityUid user, Vector2 aim)
    {
        var scanner = device.Comp;
        if (Paused(device.Owner) || scanner.NextScan > _timing.CurTime || aim == Vector2.Zero || !float.IsFinite(aim.LengthSquared()))
            return false;

        scanner.NextScan = _timing.CurTime + scanner.Cooldown;
        var start = _transform.GetMapCoordinates(user);
        var skip = Transform(user).GridUid;
        if (scanner.ShowArcs && TryComp<ActorComponent>(user, out var actor))
        {
            var arcs = ScanArcs(start, skip, scanner.Range);
            RaiseNetworkEvent(new DirectionalScanResult(GetNetEntity(user), GetNetEntity(device.Owner), arcs),
                actor.PlayerSession.Channel);
        }

        var hit = Scan(start, skip, aim, scanner.Range);
        if (hit is { } result)
        {
            _popup.PopupEntity(Loc.GetString("spaceblock-scan-hit", ("tile", Loc.GetString(result.Tile.Name)),
                ("distance", result.Distance.ToString("0.0"))), user, user);
            if (scanner.HitSound is { } sound)
            {
                // Keep the farthest hit above the miss tone. Only adjust this pulse's playback parameters.
                var fraction = scanner.Range > 0 ? result.Distance / scanner.Range : 0f;
                var pitch = sound.Params.Pitch * float.Lerp(scanner.NearPitchScale, 1f, fraction);
                _audio.PlayEntity(sound, user, user, sound.Params.WithPitchScale(pitch));
            }
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("spaceblock-scan-miss", ("range", scanner.Range)), user, user);
            _audio.PlayEntity(scanner.MissSound, user, user);
        }
        return true;
    }

    public (ContentTileDefinition Tile, float Distance)? Scan(MapCoordinates start, EntityUid? skip, Vector2 aim, float range)
    {
        var direction = Vector2.Normalize(aim);
        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || direction == Vector2.Zero)
            return null;

        var grids = new List<Entity<MapGridComponent>>();
        var bounds = Box2.FromTwoPoints(start.Position, start.Position + direction * range).Enlarged(0.001f);
        _map.FindGridsIntersecting(start.MapId, bounds, ref grids, approx: true, includeMap: false);
        ContentTileDefinition? nearest = null;
        foreach (var grid in grids)
        {
            if (grid.Owner == skip)
                continue;

            var inverse = _transform.GetInvWorldMatrix(grid.Owner);
            var hit = TileRay.Cast(_map, grid, Vector2.Transform(start.Position, inverse),
                Vector2.TransformNormal(direction, inverse), range);
            if (hit is not { } surface)
                continue;

            nearest = _turf.GetContentTileDefinition(surface.Tile);
            range = surface.Distance;
        }

        return nearest == null ? null : (nearest, range);
    }
}
