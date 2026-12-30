using Content.Moshpit.Server.NPC;
using Content.Moshpit.Server.Scanning;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Server.Suicide;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Interaction.Events;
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
    [Dependency] private SuicideSystem _suicide = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnObserver);
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttempt);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, SuicideGhostEvent>(OnGiveUp, before: [typeof(SuicideSystem)]);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, WreckGuardTargetAttemptEvent>(OnGuardTarget);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, RepeatScanAttemptEvent>(OnRepeatScan);
    }

    private void OnGuardTarget(Entity<SpaceBlockPlayerComponent> player, ref WreckGuardTargetAttemptEvent args)
    {
        if (player.Comp.Watching)
            args.Cancelled = true;
    }

    private void OnRepeatScan(Entity<SpaceBlockPlayerComponent> player, ref RepeatScanAttemptEvent args)
    {
        if (player.Comp.Watching)
            args.Cancelled = true;
    }

    // A body keeps its team access when an admin ends the rule mid-round, but not the match's death policy.
    private bool HandlesDeath(SpaceBlockPlayerComponent player) =>
        !player.Watching && _ticker.RunLevel == GameRunLevel.InRound && _ticker.IsGameRuleActive<SpaceBlockRuleComponent>();

    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled || args.Forced || args.Mind.OwnedEntity is not { } body ||
            !TryComp<SpaceBlockPlayerComponent>(body, out var player) || !HandlesDeath(player))
            return;

        // Succumb and Last Words issue /ghost. Automatic attempts must never abandon or kill the body.
        args.Handled = true;
        args.Result = args.ViaCommand && !args.Mind.IsVisitingEntity && _suicide.Suicide(body);
    }

    private void OnGiveUp(Entity<SpaceBlockPlayerComponent> player, ref SuicideGhostEvent args)
    {
        // /suicide normally creates a free ghost before dealing damage. Our death handler owns the camera.
        if (HandlesDeath(player.Comp))
            args.Handled = true;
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

            InitializeObserver(match, (args.Entity, ghost));
        }
    }

    internal void InitializeObserver(SpaceBlockRuleComponent match, Entity<GhostComponent> ghost)
    {
        // Start near the action without parenting the ghost to a player or overriding a later warp or follow.
        if (!ghost.Comp.CanGhostInteract && !HasComp<SpaceBlockPlayerComponent>(ghost.Owner))
            _transform.SetCoordinates(ghost.Owner, ObserverStart(match));

        EnsureComp<SpaceBlockPlayerComponent>(ghost.Owner).Watching = true;
        _status.Refresh(match, ghost.Owner);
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

    public void ReleaseCamera(NetUserId id, SpaceBlockMember member)
    {
        if (!_mind.TryGetMind(id, out var mindId, out var mind) || mind.OwnedEntity is not { } camera ||
            !HasComp<SpectatorCameraComponent>(camera) || !HasComp<SpaceBlockPlayerComponent>(camera))
            return;

        // The ticker gives a disconnected mind without a body an observer on reconnect.
        if (member.ReconnectUntil != null)
            _mind.TransferTo(mindId.Value, null, createGhost: false, mind: mind);
        else
            _ghosts.SpawnGhost((mindId.Value, mind), camera);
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
            view = _cameras.Watch((mindId.Value, mind), position, match.SpectatorCamera);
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
