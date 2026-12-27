using System;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Systems;
using Content.Server.Suicide;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power;
using Content.Shared.Shuttles.Components;
using Content.Shared.Spawners.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem : GameRuleSystem<SpaceBlockRuleComponent>
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IChatManager _chat = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializePlayers();
        InitializeFabrication();
        SubscribeLocalEvent<LoadingMapsEvent>(OnLoadingMaps);
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeDamageChangedEvent>(OnHubHit);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, BeforeDamageChangedEvent>(OnPlayerHit);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, SuicideGhostEvent>(OnGiveUp, before: [typeof(SuicideSystem)]);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, SelfBeforeGunShotEvent>(OnShoot);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, ThrowEvent>(OnThrow);
    }

    private void OnLoadingMaps(LoadingMapsEvent args)
    {
        // A development map override can bypass the preset pool. This rule requires both starting grids.
        foreach (var rule in GameTicker.GetAddedGameRules<SpaceBlockRuleComponent>())
        {
            args.Maps[0] = _prototypes.Index(rule.Comp.Arena);
            break;
        }
    }

    protected override void Started(Entity<SpaceBlockRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        var match = rule.Comp1;
        // The map is loaded but paused until after rules start. Place the platforms before players spawn.
        var hubs = AllEntityQuery<SpaceBlockHubComponent, TransformComponent>();
        while (hubs.MoveNext(out var uid, out var hub, out var xform))
        {
            if (xform.GridUid is not { } grid || xform.MapID != _ticker.DefaultMap)
                continue;

            var home = match.Base(hub.Team);
            if (home.Hub.IsValid())
                throw new InvalidOperationException($"Duplicate {hub.Team} SpaceBlock hub");
            home.Hub = uid;
            hub.NextSheet = Timing.CurTime + TimeSpan.FromSeconds(hub.SecondsPerSheet);
            home.Grid = grid;
            home.HubPosition = xform.LocalPosition;
            if (_config.GetCVar(SpaceBlockCVars.FixedBases))
                FixGrid(grid);
        }

        if (!match.Red.Hub.IsValid() || !match.Blue.Hub.IsValid() || match.Red.Grid == match.Blue.Grid)
            throw new InvalidOperationException("SpaceBlock needs two separate platforms with one hub each.");

        var spawns = AllEntityQuery<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out _, out var point, out var transform))
        {
            if (point.SpawnType is not (SpawnPointType.LateJoin or SpawnPointType.Job))
                continue;
            if (transform.GridUid == match.Red.Grid)
                match.Red.SpawnPoints.Add(transform.LocalPosition);
            else if (transform.GridUid == match.Blue.Grid)
                match.Blue.SpawnPoints.Add(transform.LocalPosition);
        }
        if (match.Red.SpawnPoints.Count == 0 || match.Blue.SpawnPoints.Count == 0)
            throw new InvalidOperationException("Each SpaceBlock platform needs spawn points.");

        SetUpArena(match, GameTicker.ReadyPlayerCount());
        StartSong(match, RobustRandom.Prob(0.5f) ? SpaceBlockSong.EndlessSpace : SpaceBlockSong.VoyageNeverending,
            Timing.CurTime + TimeSpan.FromSeconds(4));
    }

    private void FixGrid(EntityUid grid)
    {
        // ShuttleSystem enables every grid at startup, even when the map specified static physics.
        if (TryComp<ShuttleComponent>(grid, out var shuttle) && shuttle.Enabled)
            _shuttles.Toggle(grid, shuttle);
    }

    private void OnHubHit(Entity<SpaceBlockHubComponent> hub, ref BeforeDamageChangedEvent args)
    {
        if (TryComp<SpaceBlockPlayerComponent>(args.Origin, out var player) && player.Team == hub.Comp.Team)
            args.Cancelled = true;
    }

    private void OnPlayerHit(Entity<SpaceBlockPlayerComponent> player, ref BeforeDamageChangedEvent args)
    {
        if (Timing.CurTime < player.Comp.ProtectionUntil && args.Damage.GetTotal() > 0)
            args.Cancelled = true;
    }

    private void OnGiveUp(Entity<SpaceBlockPlayerComponent> player, ref SuicideGhostEvent args)
    {
        // /suicide normally creates a free ghost before dealing damage. Our death handler owns the camera.
        if (player.Comp.Watching || GameTicker.RunLevel != GameRunLevel.InRound)
            return;

        EndProtection(player);
        args.Handled = true;
    }

    private void OnAttack(Entity<SpaceBlockPlayerComponent> player, ref AttackAttemptEvent args) => EndProtection(player);
    private void OnShoot(Entity<SpaceBlockPlayerComponent> player, ref SelfBeforeGunShotEvent args) => EndProtection(player);
    private void OnThrow(Entity<SpaceBlockPlayerComponent> player, ref ThrowEvent args) => EndProtection(player);

    private void EndProtection(Entity<SpaceBlockPlayerComponent> player)
    {
        if (player.Comp.ProtectionUntil <= Timing.CurTime)
            return;

        player.Comp.ProtectionUntil = TimeSpan.Zero;
        Dirty(player);
    }

    private bool Gone(EntityUid uid) => TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid);

    protected override void ActiveTick(EntityUid uid, SpaceBlockRuleComponent match, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || match.Result != null)
            return;

        // Resolve both sides from one snapshot. A second loss on the deadline tick takes priority over expiry.
        var changed = UpdateHubs(match);
        changed |= UpdateMusic(match);
        DefendBase(match, SpaceBlockTeam.Red);
        DefendBase(match, SpaceBlockTeam.Blue);
        Supply(match, match.Red, match.Blue);
        Supply(match, match.Blue, match.Red);
        var redAlive = 0;
        var blueAlive = 0;
        foreach (var (id, member) in match.Members)
        {
            if (member.Body is { } body)
            {
                if (!Gone(body) && !_mobs.IsDead(body))
                    UpdateOpenSpace(body);
                if (Gone(body) || _mobs.IsDead(body))
                    OnDeath(match, id, member);
            }

            if (member.Body == null)
            {
                if (match.Base(member.Team).Lost)
                    member.RespawnAt = null;
                else if (member.ReconnectUntil == null && member.RespawnAt <= Timing.CurTime)
                    SpawnMember(match, id, member);
            }

            if (member.Body is not { } living)
                continue;

            if (changed)
                UpdateStatus(match, living);
            if (!match.JoiningClosed || !IsSurvivor(member, living))
                continue;
            if (member.Team == SpaceBlockTeam.Red)
                redAlive++;
            else
                blueAlive++;
        }

        UpdateCameras(match);
        UpdateWrecks(match);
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

        _roundEnd.EndRound();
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

        if (redLost && !match.Red.Lost && !Gone(match.Red.Sentry))
            _appearance.SetData(match.Red.Sentry, PowerDeviceVisuals.Powered, false);
        if (blueLost && !match.Blue.Lost && !Gone(match.Blue.Sentry))
            _appearance.SetData(match.Blue.Sentry, PowerDeviceVisuals.Powered, false);
        match.Red.Lost = redLost;
        match.Blue.Lost = blueLost;
        var both = redLost && blueLost;
        match.Deadline = Timing.CurTime + (both ? match.SuddenDeath : match.LastStand);
        ScheduleFinale(match, both ? SpaceBlockSong.BlatantlyNuclear : SpaceBlockSong.SoundStation14, match.Deadline.Value);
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
