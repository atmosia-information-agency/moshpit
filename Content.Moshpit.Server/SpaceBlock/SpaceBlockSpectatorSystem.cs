using System.Collections.Generic;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockSpectatorsComponent : Component
{
    // Invalid while waiting for a mind, including during reconnects.
    public readonly Dictionary<NetUserId, EntityUid> Cameras = new();
}

public sealed partial class SpaceBlockSpectatorSystem : EntitySystem
{
    [Dependency] private SpectatorCameraSystem _cameras = default!;
    [Dependency] private SpaceBlockStatusSystem _status = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnObserver);
    }

    public void Begin(EntityUid rule, NetUserId id) =>
        Comp<SpaceBlockSpectatorsComponent>(rule).Cameras.TryAdd(id, EntityUid.Invalid);

    private void OnObserver(PlayerAttachedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || !TryComp<GhostComponent>(args.Entity, out var ghost))
            return;

        foreach (var rule in _ticker.GetActiveGameRules<SpaceBlockSpectatorsComponent>())
        {
            var match = Comp<SpaceBlockRuleComponent>(rule);
            var id = args.Player.UserId;
            if (match.Members.ContainsKey(id))
                continue;

            // The ticker creates a fresh observer ghost on join and reconnect. Start near the action
            // without parenting the ghost to a player or overriding a later warp or follow.
            if (!ghost.CanGhostInteract && !HasComp<SpaceBlockPlayerComponent>(args.Entity))
                _transform.SetCoordinates(args.Entity, ObserverStart(match));

            rule.Comp.Cameras[id] = args.Entity;
            EnsureComp<SpaceBlockPlayerComponent>(args.Entity).Watching = true;
            _status.Refresh(match, args.Entity);
        }
    }

    private EntityCoordinates ObserverStart(SpaceBlockRuleComponent match)
    {
        foreach (var member in match.Members.Values)
        {
            if (member.Body is { } body && _transform.TryGetMapOrGridCoordinates(body, out var position))
                return position.Value;
        }

        return new EntityCoordinates(match.Red.Grid, match.Red.HubPosition);
    }

    // Resolve team cameras after all deaths and respawns for the tick.
    public void Refresh(Entity<SpaceBlockRuleComponent> rule)
    {
        var match = rule.Comp;
        var views = Comp<SpaceBlockSpectatorsComponent>(rule).Cameras;
        foreach (var (id, current) in views)
        {
            match.Members.TryGetValue(id, out var member);
            if (member?.Body != null)
            {
                views.Remove(id);
                continue;
            }

            var missing = TerminatingOrDeleted(current) || EntityManager.IsQueuedForDeletion(current);
            if (missing && member == null)
            {
                // The ticker will attach another ghost if the spectator reconnects.
                views.Remove(id);
                continue;
            }

            if (member != null && (missing || match.Base(member.Team).Lost && !HasComp<GhostComponent>(current)))
            {
                if (CreateView(match.Base(member.Team), id, member) is not { } camera)
                    continue;

                views[id] = camera;
                var player = EnsureComp<SpaceBlockPlayerComponent>(camera);
                player.Team = member.Team;
                player.Watching = true;
                _status.Refresh(match, camera, member.RespawnAt);
                continue;
            }

            var status = Comp<SpaceBlockStatusComponent>(current);
            if (status.RedLost != match.Red.Lost || status.BlueLost != match.Blue.Lost || status.RespawnAt != member?.RespawnAt)
                _status.Refresh(match, current, member?.RespawnAt);
        }
    }

    private EntityUid? CreateView(SpaceBlockBase home, NetUserId id, SpaceBlockMember member)
    {
        if (!_mind.TryGetMind(id, out var mindId, out var mind))
            return null;

        var position = new EntityCoordinates(home.Grid, home.HubPosition);
        if (!home.Lost)
            return _cameras.Watch((mindId.Value, mind), position);

        // Detached ghosts are deleted. The ticker may have already created a replacement on reconnect.
        if (member.ReconnectUntil != null)
            return null;
        if (mind.OwnedEntity is { } ghost && HasComp<GhostComponent>(ghost) &&
            !TerminatingOrDeleted(ghost) && !EntityManager.IsQueuedForDeletion(ghost))
            return ghost;

        return _ghosts.SpawnGhost((mindId.Value, mind), position);
    }
}
