using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Server.GameRules;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Administration.Systems;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Server.RoundEnd;
using Content.Server.Suicide;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Ghost.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchRuleSystem : GameRuleSystem<LongMarchRuleComponent>
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private InfiniteBuildingSystem _buildings = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private LongMarchEquipmentSystem _equipment = default!;
    [Dependency] private LongMarchLoadoutSystem _loadouts = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private SpectatorSystem _spectators = default!;
    [Dependency] private SuicideSystem _suicide = default!;
    [Dependency] private IChatManager _chat = default!;

    private static readonly Vector2 Start = new(0.5f);
    private readonly List<EntityUid> _survivors = new();

    public override void Initialize()
    {
        base.Initialize();
        _players.PlayerStatusChanged += OnPlayerStatus;
        SubscribeNetworkEvent<MarchMapCommand>(OnMapCommand);
        SubscribeNetworkEvent<MarchMapTrack>(OnMapTrack);
        SubscribeNetworkEvent<MarchMapClose>(OnMapClose);
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnPlayerStatus;
        base.Shutdown();
    }

    private LongMarchRuleComponent? Match(bool includePaused = false)
    {
        // Disconnects, roster resets and round cleanup still apply while the rule is paused.
        var rules = AllEntityQuery<LongMarchRuleComponent, ActiveGameRuleComponent, GameRuleComponent>();
        while (rules.MoveNext(out var uid, out var match, out _, out _))
        {
            if (includePaused || !Paused(uid))
                return match;
        }
        return null;
    }

    [SubscribeLocalEvent]
    private void OnLoadingMaps(LoadingMapsEvent args)
    {
        // A development map override can bypass the preset pool.
        foreach (var rule in _ticker.GetAddedGameRules<LongMarchRuleComponent>())
        {
            args.Maps[0] = ProtoMan.Index(rule.Comp.Arena);
            break;
        }
    }

    protected override void Started(Entity<LongMarchRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        var match = rule.Comp1;
        if (match.ReconnectGrace < TimeSpan.Zero)
            throw new InvalidOperationException("Long March reconnect grace cannot be negative.");
        if (match.Distance <= match.Waves.ChargeRange)
            throw new InvalidOperationException("Long March requires a distant extraction point.");

        // Only scheduled attackers have a pursuit lifetime managed by this rule.
        foreach (var local in match.Encounters.Chances.Keys)
        {
            if (local.Get(ProtoMan, Factory).Relentless)
                throw new InvalidOperationException($"Long March map encounter {local} must use sight-based pursuit.");
        }
        if (!match.Waves.Drone.Get(ProtoMan, Factory).Relentless || !match.Waves.Runner.Get(ProtoMan, Factory).Relentless)
            throw new InvalidOperationException("Long March wave hunters must use relentless pursuit.");

        ApplyOverrides(match);
        var seed = _config.GetCVar(LongMarchCVars.Seed);
        match.Seed = seed == 0 ? RobustRandom.Next(1, int.MaxValue) : seed;
        match.Grid = _map.GetMap(_ticker.DefaultMap);
        var angle = new MarchRandom(match.Seed ^ 0x349ac71).Next() * Math.Tau;
        var target = Start + new Vector2((float) Math.Cos(angle), (float) Math.Sin(angle)) * match.Distance;
        match.Beacon = SpawnAttachedTo(match.Extraction, new EntityCoordinates(match.Grid, target));
        _buildings.StartMarch(match.Grid, ProtoMan.Index(match.Building), match.Seed, match.Beacon, match.Encounters);
        StartDay(match);
        Log.Info($"Long March seed {match.Seed}, extraction near {target}");
    }

    private void ApplyOverrides(LongMarchRuleComponent match)
    {
        var settings = new RoundOverrides(_config, Log);
        match.ReconnectGrace = settings.Seconds(LongMarchCVars.ReconnectGrace, match.ReconnectGrace, allowZero: true);
        var waves = match.Waves;
        waves.Day = settings.Seconds(LongMarchCVars.Day, waves.Day);
        var night = settings.Seconds(LongMarchCVars.Night, waves.Night);
        var charge = settings.Seconds(LongMarchCVars.ChargeTime, waves.ChargeTime);
        match.NightAttack.TimeScale = night / waves.Night;
        match.ExtractionAttack.TimeScale = charge / waves.ChargeTime;
        waves.Night = night;
        waves.ChargeTime = charge;

        var encounters = match.Encounters;
        encounters.SafeSections = settings.Integer(LongMarchCVars.SafeSections) ?? encounters.SafeSections;
        var multiplier = settings.Factor(LongMarchCVars.ExtractionMultiplier, encounters.ExtractionMultiplier);
        if (encounters.ValidMultiplier(multiplier))
            encounters.ExtractionMultiplier = multiplier;
        else
            Log.Warning($"Ignoring {LongMarchCVars.ExtractionMultiplier.Name}={multiplier}. " +
                "Expected at least 1 and combined encounter odds at most 100%.");

        // The ramp must finish before the destination. Check both overrides together so they can shrink together.
        // Leave sub-tile precision in the beacon's single-precision coordinates.
        var distance = settings.Integer(LongMarchCVars.Distance, waves.ChargeRange + 1, 1 << 22) ?? match.Distance;
        var ramp = settings.Integer(LongMarchCVars.RampDistance) ?? encounters.RampDistance;
        if (ramp >= distance)
        {
            Log.Warning($"Ignoring Long March distance overrides. {LongMarchCVars.RampDistance.Name} ({ramp}) " +
                $"must be less than {LongMarchCVars.Distance.Name} ({distance}).");
            return;
        }
        match.Distance = distance;
        encounters.RampDistance = ramp;
    }

    [SubscribeLocalEvent]
    private void OnSpawning(RulePlayerSpawningEvent args)
    {
        if (Match() is not { } match)
            return;

        foreach (var player in args.PlayerPool)
        {
            Join(match, player, args.Profiles[player.UserId], Start);
            GameTicker.PlayerJoinGame(player, silent: true);
        }
        args.PlayerPool.Clear();
    }

    [SubscribeLocalEvent]
    private void OnLateJoin(PlayerBeforeSpawnEvent args)
    {
        if (args.Handled || Match() is not { } match)
            return;
        args.Handled = true;
        if (match.Members.ContainsKey(args.Player.UserId) ||
            _minds.TryGetMind(args.Player.UserId, out _, out var mind) && HasComp<GhostComponent>(mind.CurrentEntity))
            return;

        EntityUid? rally = null;
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || !CanLead(match, member, body))
                continue;
            rally = body;
            if (member.ReconnectUntil == null)
                break;
        }
        // A join can arrive between the last explorer dying and the next rule tick.
        if (GameTicker.RunLevel == GameRunLevel.PostRound || rally == null && match.Members.Count > 0)
        {
            _ticker.SpawnObserver(args.Player);
            return;
        }

        // The ticker may have randomized the late joiner's species. Equip validates the
        // saved outfit against the new profile, including the ration and breathing gear.
        var profile = args.Profile;
        var selected = _ticker.GetPlayerProfile(args.Player);
        if (selected != profile && selected.Loadouts.TryGetValue(_loadouts.Catalog.Role, out var saved))
            profile = profile.WithLoadout(saved);
        Join(match, args.Player, profile, rally is { } leader ? _transform.GetWorldPosition(leader) : Start);
    }

    private void Join(LongMarchRuleComponent match, ICommonSession session, HumanoidCharacterProfile profile, Vector2 position)
    {
        var member = new LongMarchMember(profile);
        member.Navigation.Id = match.Atlas.NextId++;
        match.Members.Add(session.UserId, member);
        SpawnMember(match, session, member, position);
        _chat.DispatchServerMessage(session, Loc.GetString("long-march-welcome"));
    }

    private void SpawnMember(LongMarchRuleComponent match, ICommonSession session, LongMarchMember member, Vector2 position)
    {
        var mob = _spawning.SpawnPlayerMob(new EntityCoordinates(match.Grid, position), null, member.Profile, null);
        _equipment.Equip(mob, member.Profile, session, match.Beacon);
        member.Body = mob;
        member.Navigation.LastPosition = position;
        member.Navigation.Close();
        match.NextMapping = TimeSpan.Zero;
        UpdateStatus(match, mob, waiting: false);
        var mind = _minds.GetOrCreateMind(session.UserId);
        mind.Comp.CharacterName = member.Profile.Name;
        _minds.TransferTo(mind.Owner, mob);
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (Match(includePaused: true) is not { } match || !match.Members.TryGetValue(args.Session.UserId, out var member))
            return;
        if (args.NewStatus is SessionStatus.Disconnected or SessionStatus.Zombie)
        {
            member.Navigation.Disconnect();
            member.ReconnectUntil ??= Timing.CurTime + match.ReconnectGrace;
        }
        else if (args.NewStatus == SessionStatus.InGame)
            member.ReconnectUntil = null;
    }

    [SubscribeLocalEvent]
    private void OnReset(ref PlayerRespawnResetEvent args) => RemoveMember(args.UserId);

    [SubscribeLocalEvent]
    private void OnErase(ref EraseEvent args) => RemoveMember(args.PlayerNetUserId);

    private void RemoveMember(NetUserId id)
    {
        if (Match(includePaused: true) is { } match && match.Members.Remove(id, out var member))
        {
            foreach (var (key, marker) in match.Atlas.Markers)
            {
                if (marker.Author == id)
                    match.Atlas.Markers.Remove(key);
            }
            Release(id, member);
        }
    }

    [SubscribeLocalEvent]
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled || args.Forced || GameTicker.RunLevel != GameRunLevel.InRound ||
            args.Mind.OwnedEntity is not { } body || !TryComp<LongMarchStatusComponent>(body, out var explorer) ||
            explorer.Waiting || Match() == null)
            return;
        args.Handled = true;
        args.Result = args.ViaCommand && !args.Mind.IsVisitingEntity && _suicide.Suicide(body);
    }

    [SubscribeLocalEvent(before: [typeof(SuicideSystem)])]
    private void OnGiveUp(Entity<LongMarchStatusComponent> player, ref SuicideGhostEvent args)
    {
        if (!player.Comp.Waiting && GameTicker.RunLevel == GameRunLevel.InRound && Match() != null)
            args.Handled = true;
    }

    private bool CanLead(LongMarchRuleComponent match, LongMarchMember member, EntityUid body) =>
        (member.ReconnectUntil == null || member.ReconnectUntil > Timing.CurTime) &&
        !TerminatingOrDeleted(body) && !EntityManager.IsQueuedForDeletion(body) &&
        _mobs.IsAlive(body) && Transform(body).MapUid == match.Grid;

    protected override void ActiveTick(EntityUid uid, LongMarchRuleComponent match, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || match.Wiped || match.ExtractedBy != null)
            return;

        var dawn = Timing.CurTime >= match.NextDawn;
        // Death and the final charge tick both take precedence over dawn respawns.
        _survivors.Clear();
        var connected = 0;
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body)
                continue;
            if (TerminatingOrDeleted(body) || EntityManager.IsQueuedForDeletion(body) || _mobs.IsDead(body))
            {
                member.Navigation.Close();
                member.Body = null;
                if (!TerminatingOrDeleted(body))
                {
                    member.Navigation.LastPosition = _transform.GetWorldPosition(body);
                    RemComp<LongMarchStatusComponent>(body);
                }
                continue;
            }
            if (!CanLead(match, member, body))
                continue;
            if (member.ReconnectUntil != null)
            {
                _survivors.Add(body);
                continue;
            }
            // Prefer a connected explorer for respawns and the initial ghost view.
            _survivors.Insert(connected++, body);
        }
        if (_survivors.Count == 0)
        {
            if (match.Members.Count > 0)
            {
                match.Wiped = true;
                _roundEnd.EndRound();
            }
            return;
        }

        if (UpdateExtraction(match, connected, frameTime))
            return;
        UpdateNight(match, dawn);
        var candidates = connected > 0 ? connected : _survivors.Count;
        var rally = _transform.GetWorldPosition(dawn ? LargestGroup(match, candidates) : _survivors[0]);
        foreach (var (id, member) in match.Members)
        {
            if (member.Body is { } body)
            {
                UpdateStatus(match, body, waiting: false);
                continue;
            }
            if (dawn && member.ReconnectUntil == null && _players.TryGetSessionById(id, out var session))
            {
                SpawnMember(match, session, member, RespawnLocation(match, member, rally));
                match.Respawns++;
                continue;
            }
            if (_minds.TryGetMind(id, out var mind) &&
                _spectators.Watch(mind.Value, new EntityCoordinates(match.Grid, rally), _survivors) is { } view)
                UpdateStatus(match, view, waiting: true);
        }
        UpdateMentalMap(match);
    }

    private void UpdateStatus(LongMarchRuleComponent match, EntityUid uid, bool waiting)
    {
        var status = EnsureComp<LongMarchStatusComponent>(uid);
        status.MapAction ??= _actions.AddAction(uid, match.MentalMap.Action);
        int? charge = match.Charged is { } elapsed
            ? (int) Math.Ceiling((match.Waves.ChargeTime - elapsed).TotalSeconds)
            : null;
        if (status.NextDawn == match.NextDawn && status.NextNight == match.NextNight && status.Waiting == waiting &&
            status.ChargeSecondsLeft == charge && status.Charging == match.Charging && status.Nights == match.Nights)
            return;
        status.NextDawn = match.NextDawn;
        status.NextNight = match.NextNight;
        status.Nights = match.Nights;
        status.ChargeSecondsLeft = charge;
        status.Charging = match.Charging;
        status.Waiting = waiting;
        Dirty(uid, status);
    }

    [SubscribeLocalEvent]
    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.PostRound && Match(includePaused: true) is { } match)
            Clear(match);
    }

    protected override void Ended(Entity<LongMarchRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        if (GameTicker.RunLevel == GameRunLevel.InRound && !EntityManager.ShuttingDown &&
            rule.Comp.Beacon != EntityUid.Invalid)
            Clear(rule.Comp);
    }

    [SubscribeLocalEvent]
    private void OnRuleShutdown(Entity<LongMarchRuleComponent> rule, ref ComponentShutdown args)
    {
        // Removing the mode component alone does not raise GameRuleEndedEvent.
        if (GameTicker.RunLevel == GameRunLevel.InRound && !EntityManager.ShuttingDown &&
            HasComp<ActiveGameRuleComponent>(rule))
            Clear(rule.Comp);
    }

    private void Clear(LongMarchRuleComponent match)
    {
        EndAssault(match.NightAttack);
        EndAssault(match.ExtractionAttack);
        _equipment.ClearPointers(match.Beacon);
        match.Atlas.Clear();
        _buildings.StopMarch(match.Grid, match.Beacon);
        foreach (var (id, member) in match.Members)
            Release(id, member);
    }

    private void Release(NetUserId id, LongMarchMember member)
    {
        if (member.Body is { } body && !TerminatingOrDeleted(body))
            RemComp<LongMarchStatusComponent>(body);
        if (_minds.TryGetMind(id, out _, out var mind) && mind.OwnedEntity is { } ghost && HasComp<GhostComponent>(ghost))
        {
            _spectators.Release(ghost);
            RemComp<LongMarchStatusComponent>(ghost);
        }
    }

    protected override void AppendRoundEndText(Entity<LongMarchRuleComponent> rule, ref RoundEndTextAppendEvent args)
    {
        var match = rule.Comp;
        if (match.ExtractedBy is { } name)
            args.AddLine(Loc.GetString("long-march-victory", ("name", FormattedMessage.EscapeText(name))));
        else if (match.Wiped)
            args.AddLine(Loc.GetString("long-march-wipe"));
        var elapsed = GameTicker.GetRoundTime();
        args.AddLine(Loc.GetString("long-march-report", ("seed", match.Seed.ToString()),
            ("time", $"{(int) elapsed.TotalMinutes}:{elapsed.Seconds:00}"), ("respawns", match.Respawns),
            ("nights", match.Nights)));
    }
}
