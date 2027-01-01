using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Popups;
using Content.Shared.Actions;
using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchRuleSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MarchPortalSystem _portals = default!;
    [Dependency] private PopupSystem _mapPopups = default!;

    [SubscribeLocalEvent]
    private void OnStatusShutdown(Entity<LongMarchStatusComponent> player, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(player))
            _actions.RemoveAction(player.Comp.MapAction);
    }

    [SubscribeLocalEvent]
    private void OnMapReaderDetached(Entity<LongMarchStatusComponent> player, ref PlayerDetachedEvent args)
    {
        if (Match(includePaused: true) is { } match && match.Members.TryGetValue(args.Player.UserId, out var member))
            member.Navigation.Close();
    }

    [SubscribeLocalEvent]
    private void OnOpenMap(Entity<LongMarchStatusComponent> player, ref OpenMentalMapEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(player, out var actor) ||
            !MapReader(actor.PlayerSession, out var match, out var nav))
            return;

        args.Handled = true;
        if (nav.Viewing)
            CloseMap(actor.PlayerSession, nav);
        else
            OpenMap(match, actor.PlayerSession, nav, null);
    }

    [SubscribeLocalEvent]
    private void OnUsePortal(Entity<MarchPortalComponent> portal, ref MarchPortalUseEvent args)
    {
        if (!TryComp<ActorComponent>(args.User, out var actor) ||
            !MapReader(actor.PlayerSession, out var match, out var nav) ||
            !_portals.IsDeployed(portal, match.Grid))
            return;

        OpenMap(match, actor.PlayerSession, nav, PortalId(match, portal));
    }

    private bool MapReader(ICommonSession session, [NotNullWhen(true)] out LongMarchRuleComponent? match,
        [NotNullWhen(true)] out MarchNavigator? nav)
    {
        nav = null;
        match = Match();
        if (match == null || GameTicker.RunLevel != GameRunLevel.InRound || session.AttachedEntity is not { } user ||
            !match.Members.TryGetValue(session.UserId, out var member) || member.ReconnectUntil != null ||
            !TryComp<LongMarchStatusComponent>(user, out var status) ||
            !(member.Body == user || member.Body == null && status.Waiting &&
              _minds.TryGetMind(session.UserId, out var mind) && mind.Value.Comp.OwnedEntity == user))
            return false;

        nav = member.Navigation;
        return true;
    }

    private void OpenMap(LongMarchRuleComponent match, ICommonSession session, MarchNavigator nav, int? source)
    {
        nav.Viewing = true;
        nav.Source = source;
        SendMap(match, session, nav, MapPoints(match), true);
    }

    private void CloseMap(ICommonSession session, MarchNavigator nav)
    {
        nav.Close();
        RaiseNetworkEvent(new MarchMapClose(), session.Channel);
    }

    private void OnMapClose(MarchMapClose args, EntitySessionEventArgs sender)
    {
        if (Match(includePaused: true) is { } match && match.Members.TryGetValue(sender.SenderSession.UserId, out var member))
            member.Navigation.Close();
    }

    private void OnMapTrack(MarchMapTrack args, EntitySessionEventArgs sender)
    {
        if (!MapReader(sender.SenderSession, out var match, out var nav) || !nav.Viewing ||
            args.Id == null && !match.Atlas.Explored(args.Position))
            return;

        nav.Target = args.Id;
        nav.Waypoint = args.Position;
    }

    private void OnMapCommand(MarchMapCommand args, EntitySessionEventArgs sender)
    {
        var session = sender.SenderSession;
        if (!MapReader(session, out var match, out var nav) || !nav.Viewing || session.AttachedEntity is not { } user)
            return;

        var atlas = match.Atlas;
        var portal = Portal(match, args.Id);
        if (args.Operation == MarchMapOperation.Respawn)
        {
            if (args.Id == 0 || portal != null)
                nav.Spawn = portal == null ? null : args.Id;
            return;
        }

        // Waiting explorers can review the expedition and choose a respawn, but cannot direct it.
        if (match.Members[session.UserId].Body != user || !_mobs.IsAlive(user))
            return;

        switch (args.Operation)
        {
            case MarchMapOperation.Link:
                if (nav.Source == args.Source && Portal(match, args.Source) is { } source && portal is { } destination &&
                    _portals.TryLink(user, source, destination))
                    CloseMap(session, nav);
                else
                    _mapPopups.PopupEntity(Loc.GetString("march-map-link-unavailable"), user, user);
                break;
            case MarchMapOperation.Rename:
                if (portal is { } beacon && ValidName(args.Name))
                    Comp<MarchPortalComponent>(beacon).Label = args.Name.Trim();
                break;
            case MarchMapOperation.Add:
                if (args.Kind is < MarchPointKind.Rally or > MarchPointKind.Explore || !ValidName(args.Name) ||
                    !atlas.Explored(args.Position))
                    return;
                if (atlas.Markers.Values.Count(marker => marker.Author == session.UserId) >= match.MentalMap.MarkersPerExplorer)
                {
                    _mapPopups.PopupEntity(Loc.GetString("march-map-limit"), user, user);
                    return;
                }
                var marker = new MarchMapPoint(atlas.NextId++, args.Kind, args.Position, args.Name.Trim());
                atlas.Markers.Add(marker.Id, (session.UserId, marker));
                break;
            case MarchMapOperation.Remove:
                if (atlas.Markers.TryGetValue(args.Id, out var selected) && selected.Author == session.UserId)
                    atlas.Markers.Remove(args.Id);
                break;
        }
    }

    private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) &&
        name.Length <= MarchMapCommand.MaxNameLength && !name.Any(char.IsControl);

    private static int PortalId(LongMarchRuleComponent match, EntityUid uid)
    {
        if (!match.Atlas.Portals.TryGetValue(uid, out var id))
            match.Atlas.Portals.Add(uid, id = match.Atlas.NextId++);
        return id;
    }

    private EntityUid? Portal(LongMarchRuleComponent match, int id)
    {
        foreach (var (uid, number) in match.Atlas.Portals)
        {
            if (id == number && _portals.IsDeployed(uid, match.Grid))
                return uid;
        }
        return null;
    }

    private Vector2 RespawnLocation(LongMarchRuleComponent match, LongMarchMember member, Vector2 fallback)
    {
        if (member.Navigation.Spawn is not { } id || Portal(match, id) is not { } beacon ||
            !TryComp<MapGridComponent>(match.Grid, out var grid))
            return fallback;

        // Leave the portal pad free, especially if a connection is active at dawn.
        var center = _transform.GetWorldPosition(beacon).Floored();
        foreach (var offset in new[] { Vector2i.Down, Vector2i.Left, Vector2i.Right, Vector2i.Up })
        {
            if (Walkable((match.Grid, grid), center + offset))
                return (Vector2) (center + offset) + Start;
        }
        return fallback;
    }

    private void UpdateMentalMap(LongMarchRuleComponent match)
    {
        if (Timing.CurTime < match.NextMapping)
            return;
        match.NextMapping = Timing.CurTime + match.MentalMap.Interval;
        Explore(match);
        var points = MapPoints(match);
        foreach (var (id, member) in match.Members)
        {
            if (member.ReconnectUntil != null || !_players.TryGetSessionById(id, out var session) ||
                !HasComp<LongMarchStatusComponent>(session.AttachedEntity))
                continue;

            var nav = member.Navigation;
            if (nav.Spawn is { } spawn && !points.ContainsKey(spawn))
                nav.Spawn = null;
            if (nav.Source is { } source && !points.ContainsKey(source))
                CloseMap(session, nav);
            if (nav.Target is { } target && !points.ContainsKey(target))
                nav.Target = MarchAtlas.ExtractionId;
            if (nav.Viewing)
                SendMap(match, session, nav, points, false);
        }
    }

    private void SendMap(LongMarchRuleComponent match, ICommonSession session, MarchNavigator nav,
        Dictionary<int, MarchMapPoint> points, bool open)
    {
        var visible = points.Values.ToArray();
        for (var i = 0; i < visible.Length; i++)
        {
            if (match.Atlas.Markers.TryGetValue(visible[i].Id, out var marker) && marker.Author == session.UserId)
                visible[i] = visible[i] with { CanRemove = true };
        }
        RaiseNetworkEvent(new MarchMapFrame(GetNetEntity(session.AttachedEntity!.Value), GetNetEntity(match.Grid),
            nav.Id, nav.Spawn, nav.Source, nav.Target, nav.Waypoint, visible, nav.Changes(match.Atlas), open), session.Channel);
    }

    private Dictionary<int, MarchMapPoint> MapPoints(LongMarchRuleComponent match)
    {
        var atlas = match.Atlas;
        var points = new Dictionary<int, MarchMapPoint>
        {
            [MarchAtlas.StartId] = new(MarchAtlas.StartId, MarchPointKind.Start, Start, Loc.GetString("march-map-start")),
        };
        if (!TerminatingOrDeleted(match.Beacon))
            points.Add(MarchAtlas.ExtractionId, new MarchMapPoint(MarchAtlas.ExtractionId, MarchPointKind.Extraction,
                _transform.GetWorldPosition(match.Beacon), Loc.GetString("march-map-extraction")));
        foreach (var member in match.Members.Values)
        {
            var nav = member.Navigation;
            var kind = MarchPointKind.Fallen;
            if (member.Body is { } body && !TerminatingOrDeleted(body) && Transform(body).MapUid == match.Grid)
            {
                nav.LastPosition = _transform.GetWorldPosition(body);
                kind = _mobs.IsCritical(body) ? MarchPointKind.Critical : MarchPointKind.Explorer;
            }
            points.Add(nav.Id, new MarchMapPoint(nav.Id, kind, nav.LastPosition, member.Profile.Name));
        }
        foreach (var (_, marker) in atlas.Markers.Values)
            points.Add(marker.Id, marker);

        foreach (var uid in atlas.Portals.Keys)
        {
            if (!_portals.IsDeployed(uid, match.Grid))
                atlas.Portals.Remove(uid);
        }
        var portals = EntityQueryEnumerator<MarchPortalComponent>();
        while (portals.MoveNext(out var uid, out var portal))
        {
            if (!_portals.IsDeployed(uid, match.Grid))
                continue;
            var id = PortalId(match, uid);
            var label = string.IsNullOrWhiteSpace(portal.Label) ? Loc.GetString("march-map-portal", ("id", id)) : portal.Label;
            points.Add(id, new MarchMapPoint(id, MarchPointKind.Portal, _transform.GetWorldPosition(uid), label,
                Seconds(portal.ActiveUntil), Seconds(portal.ReadyAt)));
        }
        return points;

        int Seconds(TimeSpan end) => Math.Max(0, (int) Math.Ceiling((end - Timing.CurTime).TotalSeconds));
    }
}
