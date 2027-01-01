using System;
using System.Collections.Generic;
using Content.Moshpit.Server.GameRules;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Destructible;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem : GameRuleSystem<SpaceBlockRuleComponent>
{
    [Dependency] private SpaceBlockArenaSystem _arena = default!;
    [Dependency] private SpaceBlockSentrySystem _sentries = default!;
    [Dependency] private SpaceBlockStatusSystem _status = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IChatManager _chat = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializePlayers();
        SubscribeLocalEvent<SpaceBlockHubComponent, DamageDealtEvent>(OnHubDamage, after: [typeof(DamageableSystem)]);
    }

    protected override void Started(Entity<SpaceBlockRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        var settings = new RoundOverrides(_config, Log);
        var match = rule.Comp1;
        match.RespawnDelay = settings.Seconds(SpaceBlockCVars.RespawnDelay, match.RespawnDelay, allowZero: true);
        match.ReconnectGrace = settings.Seconds(SpaceBlockCVars.ReconnectGrace, match.ReconnectGrace, allowZero: true);
        match.LastStand = settings.Seconds(SpaceBlockCVars.LastStand, match.LastStand);
        match.SuddenDeath = settings.Seconds(SpaceBlockCVars.SuddenDeath, match.SuddenDeath);
        match.RosterGapCompensation = settings.Factor(SpaceBlockCVars.RosterGapCompensation, match.RosterGapCompensation);
        match.MaxRosterBonus = settings.Factor(SpaceBlockCVars.MaxRosterBonus, match.MaxRosterBonus);
        _arena.SetUp((rule.Owner, match));
    }

    protected override void Ended(Entity<SpaceBlockRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        // Restart already wipes minds and flushes entities. Only unwind a live match here.
        if (GameTicker.RunLevel != GameRunLevel.InRound || EntityManager.ShuttingDown || ActiveMatch() != null)
            return;

        _sentries.Disable(rule.Comp.Red);
        _sentries.Disable(rule.Comp.Blue);
        foreach (var (id, member) in rule.Comp.Members)
        {
            member.RespawnAt = null;
            _spectators.ReleaseMember(id);
        }
        _status.ClearPlayers();
        if (rule.Comp.JoiningClosed)
            _ticker.RefreshLateJoinAllowed();
    }

    private void OnHubDamage(Entity<SpaceBlockHubComponent> hub, ref DamageDealtEvent args)
    {
        if (Gone(hub) || ActiveMatch() is not { } match || !_destructible.TryGetDestroyedAt(hub.Owner, out var maximum))
            return;

        var home = match.Base(hub.Comp.Team);
        var damage = _damage.GetPositiveDamage((hub.Owner, Comp<DamageableComponent>(hub.Owner))).GetTotal();
        var integrity = (int) Math.Ceiling(100 * (1 - damage.Float() / maximum.Value.Float()));
        if (home.Hub != hub.Owner || integrity == home.Integrity)
            return;

        home.Integrity = Math.Clamp(integrity, 0, 100);
        foreach (var member in match.Members.Values)
        {
            if (member.Team == hub.Comp.Team && member.Body is { } body && !Gone(body))
                _status.Refresh(match, body);
        }
    }

    private bool Gone(EntityUid uid) => TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid);

    protected override void ActiveTick(EntityUid uid, SpaceBlockRuleComponent match, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || match.Result != null)
            return;

        // Resolve both sides from one snapshot. A second loss on the deadline tick takes priority over expiry.
        var changed = UpdateHubs(match);
        var watching = false;
        var redAlive = 0;
        var blueAlive = 0;
        foreach (var (id, member) in match.Members)
        {
            if (member.Body is { } body && (Gone(body) || _mobs.IsDead(body)))
                OnDeath(match, member);

            if (member.Body == null)
            {
                if (match.Base(member.Team).Lost)
                    member.RespawnAt = null;
                else if (member.ReconnectUntil == null && member.RespawnAt <= Timing.CurTime)
                    SpawnMember(match, id, member);
            }

            if (member.Body is not { } living)
            {
                watching = true;
                continue;
            }

            if (changed)
                _status.Refresh(match, living);
            if (!match.JoiningClosed || !IsSurvivor(member, living))
                continue;
            if (member.Team == SpaceBlockTeam.Red)
                redAlive++;
            else
                blueAlive++;
        }

        // Wait until every death and respawn has resolved before choosing follow targets.
        if (watching)
            RefreshSpectators(match);
        if (changed)
            _spectators.RefreshObservers(match);
        if (!match.JoiningClosed)
            return;

        var redOut = match.Red.Lost && redAlive == 0;
        var blueOut = match.Blue.Lost && blueAlive == 0;
        if (redOut || blueOut)
            match.Result = redOut && blueOut ? SpaceBlockResult.Draw : redOut ? SpaceBlockResult.Blue : SpaceBlockResult.Red;
        else if (match.Deadline <= Timing.CurTime)
            match.Result = match.Red.Lost && match.Blue.Lost ? ScoreSurvivors(match, redAlive, blueAlive) :
                match.Red.Lost ? SpaceBlockResult.Blue : SpaceBlockResult.Red;
        else
            return;

        _sentries.Disable(match.Red);
        _sentries.Disable(match.Blue);
        _roundEnd.EndRound();
    }

    private void RefreshSpectators(SpaceBlockRuleComponent match)
    {
        List<EntityUid>? red = null, blue = null;
        foreach (var (id, member) in match.Members)
        {
            if (member.Body != null)
                continue;

            var targets = member.Team == SpaceBlockTeam.Red
                ? red ??= LivingTeammates(match, SpaceBlockTeam.Red)
                : blue ??= LivingTeammates(match, SpaceBlockTeam.Blue);
            _spectators.RefreshMember(match, id, member, targets);
        }
    }

    private List<EntityUid> LivingTeammates(SpaceBlockRuleComponent match, SpaceBlockTeam team)
    {
        var targets = new List<EntityUid>();
        var connected = 0;
        foreach (var member in match.Members.Values)
        {
            if (member.Team != team || member.Body is not { } body || !IsSurvivor(member, body))
                continue;

            // Prefer a connected player for the initial view, but allow bodies still in reconnect grace.
            if (member.ReconnectUntil == null)
                targets.Insert(connected++, body);
            else
                targets.Add(body);
        }
        return targets;
    }

    // Critical players can still be rescued but can stay down indefinitely in vacuum.
    private bool IsSurvivor(SpaceBlockMember member, EntityUid body) =>
        (member.ReconnectUntil == null || member.ReconnectUntil > Timing.CurTime) && _mobs.IsAlive(body);

    private SpaceBlockResult ScoreSurvivors(SpaceBlockRuleComponent match, int red, int blue)
    {
        if (red != blue)
        {
            match.TimeoutSummary = Loc.GetString("spaceblock-time-count", ("red", red), ("blue", blue));
            return red > blue ? SpaceBlockResult.Red : SpaceBlockResult.Blue;
        }

        // Only walk inventories on a tie. Sum individual appraisals at the price gun's precision.
        decimal redValue = 0, blueValue = 0;
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || !IsSurvivor(member, body))
                continue;

            var value = (decimal) Math.Round(_pricing.GetPrice(body), 2);
            if (member.Team == SpaceBlockTeam.Red)
                redValue += value;
            else
                blueValue += value;
        }

        if (redValue == blueValue)
        {
            match.TimeoutSummary = Loc.GetString("spaceblock-time-random");
            return RobustRandom.Prob(0.5f) ? SpaceBlockResult.Red : SpaceBlockResult.Blue;
        }

        match.TimeoutSummary = Loc.GetString("spaceblock-time-value", ("red", $"{redValue:F2}"), ("blue", $"{blueValue:F2}"));
        return redValue > blueValue ? SpaceBlockResult.Red : SpaceBlockResult.Blue;
    }

    private bool UpdateHubs(SpaceBlockRuleComponent match)
    {
        var redLost = Gone(match.Red.Hub);
        var blueLost = Gone(match.Blue.Hub);
        if (redLost == match.Red.Lost && blueLost == match.Blue.Lost)
            return false;

        if (redLost && !match.Red.Lost)
            _sentries.Disable(match.Red);
        if (blueLost && !match.Blue.Lost)
            _sentries.Disable(match.Blue);
        match.Red.Lost = redLost;
        match.Blue.Lost = blueLost;
        var both = redLost && blueLost;
        match.Deadline = Timing.CurTime + (both ? match.SuddenDeath : match.LastStand);
        _ticker.RefreshLateJoinAllowed();
        _chat.DispatchServerAnnouncement(Loc.GetString(redLost && blueLost ? "spaceblock-sudden-death" :
            redLost ? "spaceblock-red-lost" : "spaceblock-blue-lost"));
        return true;
    }

    protected override void AppendRoundEndText(Entity<SpaceBlockRuleComponent> rule, ref RoundEndTextAppendEvent args)
    {
        if (rule.Comp.Result is { } result)
            args.AddLine(Loc.GetString(result switch
            {
                SpaceBlockResult.Red => "spaceblock-red-win",
                SpaceBlockResult.Blue => "spaceblock-blue-win",
                _ => "spaceblock-draw",
            }));
        if (rule.Comp.TimeoutSummary is { } summary)
            args.AddLine(summary);
    }
}
