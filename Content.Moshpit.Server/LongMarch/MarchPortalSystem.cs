using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Physics;
using Content.Shared.TextScreen;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class MarchPortalSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;

    private readonly HashSet<EntityUid> _nearby = new();
    private readonly HashSet<EntityUid> _travelers = new();

    public bool TryLink(EntityUid user, EntityUid source, EntityUid destination)
    {
        if (source == destination || !CanUseDeployed(user, source) ||
            !IsDeployed(destination, Transform(source).ParentUid))
            return false;

        var first = Comp<MarchPortalComponent>(source);
        var second = Comp<MarchPortalComponent>(destination);
        var now = _timing.CurTime;
        if (first.Partner != null || second.Partner != null || first.ReadyAt > now || second.ReadyAt > now)
            return false;

        first.Partner = destination;
        second.Partner = source;
        first.ActiveUntil = second.ActiveUntil = now + first.Duration;
        first.ReadyAt = first.ActiveUntil + first.Cooldown;
        second.ReadyAt = second.ActiveUntil + second.Cooldown;
        Refresh((source, first));
        Refresh((destination, second));
        _audio.PlayPvs(first.OpenSound, source);
        _audio.PlayPvs(second.ReceiveSound, destination);
        _popup.PopupEntity(Loc.GetString("march-portal-incoming"), destination);
        return true;
    }

    [SubscribeLocalEvent]
    private void OnInit(Entity<MarchPortalComponent> beacon, ref MapInitEvent args) => Refresh(beacon);

    [SubscribeLocalEvent]
    private void OnAnchor(Entity<MarchPortalComponent> beacon, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            ClosePair(beacon);
        Refresh(beacon);
    }

    [SubscribeLocalEvent]
    private void OnPause(Entity<MarchPortalComponent> beacon, ref EntityPausedEvent args)
    {
        ClosePair(beacon);
        // Refresh on the first unpaused update, after the engine has shifted the cooldown deadline.
        beacon.Comp.RefreshOnResume = true;
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<MarchPortalComponent> beacon, ref ComponentShutdown args)
    {
        ClosePair(beacon);
        if (!TerminatingOrDeleted(beacon))
        {
            _transform.Unanchor(beacon);
            Refresh(beacon);
        }
    }

    private void ClosePair(Entity<MarchPortalComponent> beacon)
    {
        if (beacon.Comp.Partner is not { } other)
            return;

        if (TryComp<MarchPortalComponent>(other, out var partner) && partner.Partner == beacon.Owner)
            Close((other, partner));
        Close(beacon);
    }

    private void Close(Entity<MarchPortalComponent> beacon)
    {
        var portal = beacon.Comp;
        portal.Partner = null;
        portal.Arrivals.Clear();
        if (TerminatingOrDeleted(beacon))
            return;

        // A broken link starts a full cooldown immediately. Ordinary expiry must not drift by a tick.
        var now = _timing.CurTime - _metadata.GetPauseTime(beacon);
        if (portal.ActiveUntil > now)
        {
            portal.ActiveUntil = now;
            portal.ReadyAt = now + portal.Cooldown;
        }
        Refresh(beacon);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var portals = EntityQueryEnumerator<MarchPortalComponent, TransformComponent>();
        while (portals.MoveNext(out var uid, out var portal, out var transform))
        {
            if (portal.Partner is not { } other)
            {
                if (portal.ReadyAt != TimeSpan.Zero && portal.ReadyAt <= now)
                    portal.ReadyAt = TimeSpan.Zero;
                else if (!portal.RefreshOnResume)
                    continue;

                portal.RefreshOnResume = false;
                Refresh((uid, portal));
                continue;
            }

            var grid = transform.ParentUid;
            if (portal.ActiveUntil <= now || !IsDeployed(uid, grid) || !IsDeployed(other, grid) ||
                !TryComp<MarchPortalComponent>(other, out var partner) || partner.Partner != uid || partner.ActiveUntil <= now)
            {
                ClosePair((uid, portal));
                continue;
            }

            Transfer(portal, grid, transform.LocalPosition.Floored(), partner, Transform(other).Coordinates);
        }
    }

    private void Transfer(MarchPortalComponent source, EntityUid grid, Vector2i cell,
        MarchPortalComponent destination, EntityCoordinates exit)
    {
        // Sample centers, not just new physics contacts: the burst can open underneath cargo.
        source.Arrivals.RemoveWhere(uid => !OnTile(uid, grid, cell));
        _nearby.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, cell, _nearby, flags: LookupFlags.Dynamic | LookupFlags.Sensors);
        foreach (var uid in _nearby)
        {
            if (source.Arrivals.Contains(uid) || !OnTile(uid, grid, cell) ||
                !HasComp<MobStateComponent>(uid) && !HasComp<PullableComponent>(uid) ||
                TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled ||
                !CollectTravelers(uid, grid))
                continue;

            if (!ClearExit(exit))
                return;

            foreach (var traveler in _travelers)
            {
                destination.Arrivals.Add(traveler);
                _transform.SetCoordinates(traveler, exit);
            }
        }
    }

    private bool OnTile(EntityUid uid, EntityUid grid, Vector2i cell) =>
        TryComp(uid, out TransformComponent? transform) && transform.ParentUid == grid &&
        transform.LocalPosition.Floored() == cell;

    private bool ClearExit(EntityCoordinates exit)
    {
        var tile = _map.GetTileRef(exit.EntityId, Comp<MapGridComponent>(exit.EntityId), exit);
        if (tile.Tile.IsEmpty)
            return false;
        foreach (var other in _lookup.GetLocalEntitiesIntersecting(tile, flags: LookupFlags.Static))
        {
            var (layer, mask) = _physics.GetHardCollision(other);
            if ((layer & (int) CollisionGroup.MobMask) != 0 || (mask & (int) CollisionGroup.MobLayer) != 0)
                return false;
        }
        return true;
    }

    // Only the leader triggers transit. Move the entire pull chain in one tick so its distance joints
    // never span the map, and refuse a crossing with a tether to anything left behind.
    private bool CollectTravelers(EntityUid leader, EntityUid grid)
    {
        _travelers.Clear();
        var current = leader;
        while (_travelers.Add(current))
        {
            if (!Available(current) || Transform(current).Anchored || Transform(current).ParentUid != grid)
                return false;
            if (!TryComp<PullerComponent>(current, out var puller) || puller.Pulling is not { } next)
                break;
            current = next;
        }

        foreach (var uid in _travelers)
        {
            if (!TryComp<JointComponent>(uid, out var joints))
                continue;
            foreach (var joint in joints.GetJoints.Values)
            {
                if (!_travelers.Contains(joint.GetOther(uid)))
                    return false;
            }
        }
        return true;
    }

    private void Refresh(Entity<MarchPortalComponent> beacon)
    {
        var portal = beacon.Comp;
        var deployed = Transform(beacon).Anchored;
        var state = !deployed ? MarchPortalState.Packed : portal.Partner != null ? MarchPortalState.Active :
            portal.ReadyAt > _timing.CurTime ? MarchPortalState.Cooling : MarchPortalState.Ready;
        var color = state switch
        {
            MarchPortalState.Active => portal.ActiveColor,
            MarchPortalState.Cooling => portal.CoolingColor,
            _ => portal.ReadyColor,
        };
        var deadline = state switch
        {
            MarchPortalState.Active => portal.ActiveUntil,
            MarchPortalState.Cooling => portal.ReadyAt,
            _ => TimeSpan.Zero,
        };
        _lights.SetEnabled(beacon, deployed);
        _lights.SetColor(beacon, color);
        _appearance.SetData(beacon, MarchPortalVisuals.State, state);
        _appearance.SetData(beacon, TextScreenVisuals.TargetTime, deadline);
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<MarchPortalComponent> beacon, ref ExaminedEvent args)
    {
        var portal = beacon.Comp;
        if (portal.Label.Length > 0)
            args.PushText(Loc.GetString("march-portal-label", ("label", FormattedMessage.EscapeText(portal.Label))));
        var active = portal.Partner != null;
        var remaining = (active ? portal.ActiveUntil : portal.ReadyAt) - _timing.CurTime + _metadata.GetPauseTime(beacon);
        if (remaining > TimeSpan.Zero)
            args.PushText(Loc.GetString(active ? "march-portal-open" : "march-portal-cooling",
                ("seconds", Math.Ceiling(remaining.TotalSeconds))));
        else if (Transform(beacon).Anchored)
            args.PushText(Loc.GetString("march-portal-ready", ("duration", portal.Duration.TotalSeconds),
                ("cooldown", portal.Cooldown.TotalSeconds)));
        else
            args.PushText(Loc.GetString("march-portal-deploy", ("seconds", portal.DeployTime.TotalSeconds)));
    }
}
