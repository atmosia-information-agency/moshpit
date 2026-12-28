using System;
using Content.Moshpit.Shared.Movement;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.GameTicking;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SpaceBlockHubSystem _hubs = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SpaceBlockSpectatorSystem _spectators = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;

    private void InitializePlayers()
    {
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnStartSpawning);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        SubscribeLocalEvent<PlayerBeforeSpawnEvent>(OnLateJoin);
        SubscribeLocalEvent<RefreshLateJoinAllowedEvent>(OnRefreshLateJoin);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, EdgeGuardToggledEvent>(OnEdgeGuardToggled);
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        base.Shutdown();
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (ActiveMatch() is not { } match || !match.Members.TryGetValue(args.Session.UserId, out var member))
            return;

        if (args.NewStatus is SessionStatus.Disconnected or SessionStatus.Zombie && member.ReconnectUntil == null)
        {
            member.ReconnectUntil = Timing.CurTime + match.ReconnectGrace;
            ChangeRoster(match, member.Team, -1);
        }
        else if (args.NewStatus == SessionStatus.InGame && member.ReconnectUntil != null)
        {
            member.ReconnectUntil = null;
            ChangeRoster(match, member.Team, 1);
        }
    }

    private void ChangeRoster(SpaceBlockRuleComponent match, SpaceBlockTeam team, int delta)
    {
        match.Base(team).Members += delta;
        UpdateBonus(match, match.Red, match.Blue);
        UpdateBonus(match, match.Blue, match.Red);
    }

    private void UpdateBonus(SpaceBlockRuleComponent match, SpaceBlockBase home, SpaceBlockBase enemy)
    {
        if (home.Lost || !TryComp<SpaceBlockHubComponent>(home.Hub, out var hub))
            return;

        // Compensate for half the relative roster gap, up to 50% faster in a 2v1.
        var rate = home.Members > 0 && home.Members < enemy.Members
            ? Math.Min(1.5, 1 + (enemy.Members - home.Members) / (2d * home.Members))
            : 1;
        if (rate == hub.Rate)
            return;

        // Preserve the fraction completed on pending respawns and the next sheet.
        var scale = hub.Rate / rate;
        var now = Timing.CurTime;
        foreach (var member in match.Members.Values)
        {
            if (member.Team == hub.Team && member.RespawnAt is { } due && due > now)
                member.RespawnAt = now + (due - now) * scale;
        }
        _hubs.SetRate((home.Hub, hub), rate);
    }

    private SpaceBlockRuleComponent? ActiveMatch()
    {
        var rules = QueryActiveRules();
        return rules.MoveNext(out _, out var match, out _, out _) ? match : null;
    }

    private void OnStartSpawning(RulePlayerSpawningEvent args)
    {
        if (ActiveMatch() is not { } match)
            return;

        RobustRandom.Shuffle(args.PlayerPool);
        foreach (var session in args.PlayerPool)
        {
            Join(match, session, args.Profiles[session.UserId]);
            GameTicker.PlayerJoinGame(session, silent: true);
        }
        args.PlayerPool.Clear();
    }

    private void OnRefreshLateJoin(RefreshLateJoinAllowedEvent args)
    {
        if (ActiveMatch() is { JoiningClosed: true })
            args.Disallow();
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent args)
    {
        // Round restart sends everyone to the lobby before deleting the entire match.
        if (GameTicker.RunLevel != GameRunLevel.InRound)
            return;

        // Admin respawn wipes the mind. Drop the whole previous life, including any pending respawn,
        // before the player can choose to join a team or observe. Reconnects with a mind skip the lobby.
        foreach (var rule in GameTicker.GetActiveGameRules<SpaceBlockRuleComponent>())
            ResetPlayer(rule, args.PlayerSession.UserId);
    }

    private void ResetPlayer(Entity<SpaceBlockRuleComponent> rule, NetUserId id)
    {
        Comp<SpaceBlockSpectatorsComponent>(rule).Cameras.Remove(id);
        if (rule.Comp.Members.Remove(id, out var member) && member.ReconnectUntil == null)
            ChangeRoster(rule.Comp, member.Team, -1);
    }

    private void OnLateJoin(PlayerBeforeSpawnEvent args)
    {
        var rules = QueryActiveRules();
        if (args.Handled || !rules.MoveNext(out var uid, out var match, out _, out _))
            return;

        args.Handled = true;
        var id = args.Player.UserId;
        if (match.Members.ContainsKey(id) || Comp<SpaceBlockSpectatorsComponent>(uid).Cameras.ContainsKey(id))
        {
            if (_mind.TryGetMind(id, out _))
                return;

            // With the lobby disabled, respawn goes directly from mind wipe to late join.
            ResetPlayer((uid, match), id);
        }

        // The lobby update can lag the destruction event by a tick.
        if (match.JoiningClosed || Gone(match.Red.Hub) || Gone(match.Blue.Hub))
        {
            _ticker.SpawnObserver(args.Player);
            return;
        }

        Join(match, args.Player, args.Profile);
    }

    private void Join(SpaceBlockRuleComponent match, ICommonSession player, HumanoidCharacterProfile profile)
    {
        var red = match.Red.Members < match.Blue.Members ||
                  match.Red.Members == match.Blue.Members && RobustRandom.Prob(0.5f);
        var member = new SpaceBlockMember(red ? SpaceBlockTeam.Red : SpaceBlockTeam.Blue, profile);
        match.Members.Add(player.UserId, member);
        ChangeRoster(match, member.Team, 1);
        SpawnMember(match, player.UserId, member);
        _chat.DispatchServerMessage(player, Loc.GetString("spaceblock-welcome"));
    }

    private void SpawnMember(SpaceBlockRuleComponent match, NetUserId id, SpaceBlockMember member)
    {
        var home = match.Base(member.Team);
        var position = home.SpawnPoints[home.NextSpawn++ % home.SpawnPoints.Count];
        var mob = _spawning.SpawnPlayerMob(new EntityCoordinates(home.Grid, position), null, member.Profile, null);
        RemComp<RespiratorComponent>(mob);
        RemComp<BarotraumaComponent>(mob);
        RemComp<SatiationComponent>(mob);
        RemComp<TemperatureSpeedComponent>(mob);
        var speed = Comp<MovementSpeedModifierComponent>(mob);
        _movementSpeed.ChangeBaseSpeed(mob, speed.BaseWalkSpeed, 6f, speed.Acceleration, speed);
        // Match a welding mask's protection on every life, including manual tool use.
        EnsureComp<EyeProtectionComponent>(mob);
        if (TryComp<TemperatureDamageComponent>(mob, out var temperature))
            temperature.ColdDamageThreshold = 0;

        _spawning.EquipStartingGear(mob, member.Team == SpaceBlockTeam.Red ? "SpaceBlockRedGear" : "SpaceBlockBlueGear");
        member.Body = mob;
        member.RespawnAt = null;
        EnsureComp<SpaceBlockExposureComponent>(mob);
        var status = EnsureComp<SpaceBlockPlayerComponent>(mob);
        status.Team = member.Team;
        AddComp(mob, new EdgeGuardComponent
        {
            Enabled = member.EdgeGuard,
            SafeDistance = SpaceBlockExposureComponent.SafeDistance,
        });
        _factions.AddFaction(mob, TeamFaction(member.Team));
        _status.Refresh(match, mob);

        // Keep one mind per player across lives. The old body and its inventory stay in the world.
        var mind = _mind.GetOrCreateMind(id);
        mind.Comp.CharacterName = member.Profile.Name;
        mind.Comp.PreventGhosting = true;
        _mind.TransferTo(mind.Owner, mob);
    }

    private void OnEdgeGuardToggled(Entity<SpaceBlockPlayerComponent> player, ref EdgeGuardToggledEvent args)
    {
        if (TryComp<ActorComponent>(player, out var actor) && ActiveMatch() is { } match &&
            match.Members.TryGetValue(actor.PlayerSession.UserId, out var member) && member.Body == player.Owner)
            member.EdgeGuard = args.Enabled;
    }

    private void OnDeath(Entity<SpaceBlockRuleComponent> match, NetUserId id, SpaceBlockMember member)
    {
        member.Body = null;
        var home = match.Comp.Base(member.Team);
        if (!home.Lost)
            member.RespawnAt = Timing.CurTime + match.Comp.RespawnDelay / Comp<SpaceBlockHubComponent>(home.Hub).Rate;
        _spectators.Begin(match.Owner, id);
    }
}
