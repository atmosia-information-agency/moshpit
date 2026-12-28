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

    private void OnObserver(PlayerAttachedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || !TryComp<GhostComponent>(args.Entity, out var ghost))
            return;

        foreach (var rule in _ticker.GetActiveGameRules<SpaceBlockRuleComponent>())
        {
            var match = rule.Comp;
            if (match.Members.ContainsKey(args.Player.UserId))
                continue;

            // The ticker creates a fresh observer ghost on join and reconnect. Start near the action
            // without parenting the ghost to a player or overriding a later warp or follow.
            if (!ghost.CanGhostInteract && !HasComp<SpaceBlockPlayerComponent>(args.Entity))
                _transform.SetCoordinates(args.Entity, ObserverStart(match));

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

    // Dedicated observers have no team entry. Their attached ghost gets a snapshot on join and hub loss.
    public void RefreshObservers(SpaceBlockRuleComponent match)
    {
        var ghosts = EntityQueryEnumerator<SpaceBlockPlayerComponent, GhostComponent, ActorComponent>();
        while (ghosts.MoveNext(out var uid, out var player, out _, out _))
        {
            if (player.Team == null && player.Watching)
                _status.Refresh(match, uid);
        }
    }

    public void RefreshMember(SpaceBlockRuleComponent match, NetUserId id, SpaceBlockMember member)
    {
        var home = match.Base(member.Team);
        if ((home.Lost && member.ReconnectUntil != null) || !_mind.TryGetMind(id, out var mindId, out var mind))
            return;

        // A temporary admin visit changes CurrentEntity. The team's view belongs to the underlying mind.
        var position = new EntityCoordinates(home.Grid, home.HubPosition);
        EntityUid view;
        if (!home.Lost)
            view = _cameras.Watch((mindId.Value, mind), position);
        else if (mind.OwnedEntity is { } ghost && HasComp<GhostComponent>(ghost) &&
                 !TerminatingOrDeleted(ghost) && !EntityManager.IsQueuedForDeletion(ghost))
            view = ghost;
        else if (_ghosts.SpawnGhost((mindId.Value, mind), position) is { } spawned)
            view = spawned;
        else
            return;

        if (TryComp<SpaceBlockStatusComponent>(view, out var status) &&
            status.RedLost == match.Red.Lost && status.BlueLost == match.Blue.Lost && status.RespawnAt == member.RespawnAt)
            return;

        var player = EnsureComp<SpaceBlockPlayerComponent>(view);
        player.Team = member.Team;
        player.Watching = true;
        _status.Refresh(match, view, member.RespawnAt);
    }
}
