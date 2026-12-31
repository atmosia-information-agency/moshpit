using System.Collections.Generic;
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
using Content.Shared.Implants.Components;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockSpectatorSystem : EntitySystem
{
    [Dependency] private SpectatorSystem _spectators = default!;
    [Dependency] private SpaceBlockStatusSystem _status = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private SuicideSystem _suicide = default!;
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

    [SubscribeLocalEvent]
    private void OnSpectatorRadio(Entity<SpaceBlockPlayerComponent> ghost, ref CanSpectatorHearRadioEvent args)
    {
        if (ghost.Comp.Team is not { } team)
            return;

        foreach (var rule in _ticker.GetActiveGameRules<SpaceBlockRuleComponent>())
        {
            if (rule.Comp.Base(team).RadioImplant is { } implant &&
                ProtoMan.Index(implant).TryComp<RadioImplantComponent>(out var radio, Factory) &&
                radio.RadioChannels.Contains(args.Channel))
                args.Allowed = true;
        }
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
        // /suicide normally creates a free ghost before dealing damage. Our death handler sets up the locked observer.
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

    public void ReleaseMember(NetUserId id)
    {
        if (_mind.TryGetMind(id, out _, out var mind) && mind.OwnedEntity is { } view)
            _spectators.Release(view);
    }

    public void RefreshMember(SpaceBlockRuleComponent match, NetUserId id, SpaceBlockMember member, IReadOnlyList<EntityUid> targets)
    {
        if (!_mind.TryGetMind(id, out var mind))
            return;

        var home = match.Base(member.Team);
        var fallback = new EntityCoordinates(home.Grid, home.HubPosition);
        if (_spectators.Watch(mind.Value, fallback, targets) is not { } view)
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
