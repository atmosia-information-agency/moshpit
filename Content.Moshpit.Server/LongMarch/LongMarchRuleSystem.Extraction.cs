using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchRuleSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    private readonly HashSet<EntityUid> _intersections = new();
    private readonly HashSet<Vector2i> _surveyed = new();
    private readonly List<Vector2i> _floor = new();

    [SubscribeLocalEvent]
    private void OnStartExtraction(Entity<MarchBeaconComponent> beacon, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || GameTicker.RunLevel != GameRunLevel.InRound ||
            Match() is not { } match || match.Beacon != beacon.Owner || match.Charged != null ||
            EntityManager.IsQueuedForDeletion(beacon) || !Transform(beacon).Anchored ||
            !TryComp<ActorComponent>(args.User, out var actor) ||
            !match.Members.TryGetValue(actor.PlayerSession.UserId, out var member) || member.Body != args.User ||
            member.ReconnectUntil != null || !CanLead(match, member, args.User))
            return;

        args.Handled = true;
        match.Charged = TimeSpan.Zero;
        match.NextSurvey = TimeSpan.Zero;
        var players = 0;
        foreach (var explorer in match.Members.Values)
        {
            if (explorer.Body is { } body && CanLead(match, explorer, body))
                players++;
        }
        ScheduleExtraction(match, players);
        Announce(Loc.GetString("long-march-extraction-start"), match.Waves.WarningSound);
    }

    private bool UpdateExtraction(LongMarchRuleComponent match, int connected, float frameTime)
    {
        match.Charging = false;
        if (!TryComp<MarchBeaconComponent>(match.Beacon, out var beacon) ||
            EntityManager.IsQueuedForDeletion(match.Beacon) || !Transform(match.Beacon).Anchored)
            return false;

        // Doors can change reachability without the defenders moving. Replicate only changes.
        var next = match.Charged + TimeSpan.FromSeconds(frameTime);
        var finalTick = next >= match.Waves.ChargeTime;
        var surveyed = Timing.CurTime >= match.NextSurvey;
        if (surveyed)
            Survey(match, (match.Beacon, beacon));
        if (next == null)
            return false;

        EntityUid? defender = null;
        for (var i = 0; i < connected; i++)
        {
            var body = _survivors[i];
            var transform = Transform(body);
            if (transform.ParentUid != match.Grid)
                continue;
            var cell = transform.LocalPosition.Floored();
            if (Array.IndexOf(beacon.Floor, cell) < 0)
                continue;
            // Recheck the winning tile against any gate changes since the last survey.
            if (finalTick && !surveyed)
            {
                Survey(match, (match.Beacon, beacon));
                surveyed = true;
                if (Array.IndexOf(beacon.Floor, cell) < 0)
                    continue;
            }
            defender = body;
            break;
        }
        match.Charging = defender != null;
        if (defender == null)
            return false;
        match.Charged = next;
        if (finalTick)
        {
            foreach (var member in match.Members.Values)
            {
                if (member.Body == defender)
                {
                    match.ExtractedBy = member.Profile.Name;
                    break;
                }
            }
            _roundEnd.EndRound();
            return true;
        }
        Dispatch(match, match.ExtractionAttack, next.Value, extraction: true);
        return false;
    }

    private void Survey(LongMarchRuleComponent match, Entity<MarchBeaconComponent> beacon)
    {
        match.NextSurvey = Timing.CurTime + match.Waves.SurveyInterval;
        var grid = Comp<MapGridComponent>(match.Grid);
        var origin = Transform(beacon).LocalPosition.Floored();
        _surveyed.Clear();
        _floor.Clear();
        _surveyed.Add(origin);
        _floor.Add(origin);
        var start = 0;
        for (var depth = 0; depth < match.Waves.ChargeRange && start < _floor.Count; depth++)
        {
            var end = _floor.Count;
            for (; start < end; start++)
            {
                var cell = _floor[start];
                Visit(cell + Vector2i.Right);
                Visit(cell - Vector2i.Right);
                Visit(cell + Vector2i.Up);
                Visit(cell - Vector2i.Up);
            }
        }
        if (CollectionsMarshal.AsSpan(_floor).SequenceEqual(beacon.Comp.Floor))
            return;
        beacon.Comp.Floor = _floor.ToArray();
        Dirty(beacon);

        void Visit(Vector2i cell)
        {
            if (_surveyed.Add(cell) && Walkable((match.Grid, grid), cell))
                _floor.Add(cell);
        }
    }

    private bool Walkable(Entity<MapGridComponent> grid, Vector2i cell)
    {
        if (_map.GetTileRef(grid, cell).Tile.IsEmpty)
            return false;
        _intersections.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, cell, _intersections,
            flags: LookupFlags.Static | LookupFlags.Dynamic, gridComp: grid.Comp);
        foreach (var uid in _intersections)
        {
            if (!TryComp<PhysicsComponent>(uid, out var body) || !body.CanCollide || HasComp<MobStateComponent>(uid))
                continue;
            var (layer, mask) = _physics.GetHardCollision(uid);
            if ((layer & (int) CollisionGroup.MobMask) != 0 || (mask & (int) CollisionGroup.MobLayer) != 0)
                return false;
        }
        return true;
    }
}
