using System;
using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Movement;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Administration.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Mind;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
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
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SpaceBlockLoadoutSystem _loadouts = default!;
    [Dependency] private SpaceBlockHubSystem _hubs = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SpaceBlockSpectatorSystem _spectators = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;

    private void InitializePlayers()
    {
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnStartSpawning);
        SubscribeLocalEvent<PlayerRespawnResetEvent>(OnRespawnReset);
        SubscribeLocalEvent<EraseEvent>(OnErase);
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

        // Scale the bonus by the roster gap relative to the smaller team.
        var gap = enemy.Members - home.Members;
        var rate = home.Members > 0 && gap > 0
            ? 1 + Math.Min(match.MaxRosterBonus, match.RosterGapCompensation * gap / home.Members)
            : 1;
        if (rate == hub.Rate)
            return;

        // Preserve the fraction completed on pending respawns and the next income grant.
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

        // A balanced pair takes the strongest remaining preference at either end. Shuffle ties first.
        RobustRandom.Shuffle(args.PlayerPool);
        var queue = new List<(ICommonSession Player, HumanoidCharacterProfile Profile, TeamPreferences Preference)>();
        foreach (var player in args.PlayerPool)
        {
            var profile = args.Profiles[player.UserId];
            var preference = Preferences(profile);
            if (preference.Red || preference.Blue)
                queue.Add((player, profile, preference));
            else
                Unavailable(player);
        }
        var candidates = queue.OrderByDescending(candidate => candidate.Preference.Score).ToArray();
        args.PlayerPool.Clear();

        void Assign(int index, SpaceBlockTeam team)
        {
            var (player, profile, _) = candidates[index];
            Join(match, player, profile, team);
            GameTicker.PlayerJoinGame(player, silent: true);
        }

        var first = 0;
        var last = candidates.Length - 1;
        while (first < last && candidates[first].Preference.Red && candidates[last].Preference.Blue)
        {
            Assign(first++, SpaceBlockTeam.Red);
            Assign(last--, SpaceBlockTeam.Blue);
        }

        // One extra seat is legal. Any remaining players all require the same side.
        if (first <= last)
        {
            if (PreferRed(candidates[first].Preference.Score))
                Assign(first++, SpaceBlockTeam.Red);
            else
                Assign(last--, SpaceBlockTeam.Blue);
        }
        for (var i = first; i <= last; i++)
            Unavailable(candidates[i].Player);
    }

    private readonly record struct TeamPreferences(bool Red, bool Blue, int Score);

    private TeamPreferences Preferences(HumanoidCharacterProfile profile)
    {
        var red = _loadouts.Priority(profile, SpaceBlockTeam.Red);
        var blue = _loadouts.Priority(profile, SpaceBlockTeam.Blue);
        var either = !_ticker.LobbyEnabled || profile.PreferenceUnavailable == PreferenceUnavailableMode.SpawnAsOverflow;
        // Exclusive choices sort outside the full range of flexible preferences.
        var score = (int)red - (int)blue;
        if (!either && (red == JobPriority.Never || blue == JobPriority.Never))
            score += Math.Sign(score) * ((int)JobPriority.High + 1);
        return new TeamPreferences(either || red != JobPriority.Never, either || blue != JobPriority.Never, score);
    }

    private bool PreferRed(int score) => score > 0 || score == 0 && RobustRandom.Prob(0.5f);

    private void Unavailable(ICommonSession player) =>
        _chat.DispatchServerMessage(player, Loc.GetString("spaceblock-team-unavailable"));

    private void OnRefreshLateJoin(RefreshLateJoinAllowedEvent args)
    {
        if (ActiveMatch() is { JoiningClosed: true })
            args.Disallow();
    }

    private void OnRespawnReset(ref PlayerRespawnResetEvent args) => RemoveMember(args.UserId);

    private void OnErase(ref EraseEvent args)
    {
        var id = args.PlayerNetUserId;
        // Erase attaches a connected player's observer before raising the event, while still on the roster.
        if (RemoveMember(id) is { } match && _players.TryGetSessionById(id, out var session) &&
            session.AttachedEntity is { } uid && TryComp<GhostComponent>(uid, out var ghost))
            _spectators.InitializeObserver(match, (uid, ghost));
    }

    private SpaceBlockRuleComponent? RemoveMember(NetUserId id)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || ActiveMatch() is not { } match ||
            !match.Members.Remove(id, out var member))
            return null;

        if (member.ReconnectUntil == null)
            ChangeRoster(match, member.Team, -1);
        return match;
    }

    private void OnLateJoin(PlayerBeforeSpawnEvent args)
    {
        if (args.Handled || ActiveMatch() is not { } match)
            return;

        args.Handled = true;
        var id = args.Player.UserId;
        if (match.Members.ContainsKey(id) ||
            _mind.TryGetMind(id, out _, out var mind) && HasComp<GhostComponent>(mind.CurrentEntity))
            return;

        // The lobby update can lag the destruction event by a tick.
        if (match.JoiningClosed || Gone(match.Red.Hub) || Gone(match.Blue.Hub))
        {
            _ticker.SpawnObserver(args.Player);
            return;
        }

        // The ticker can randomize the late joiner's appearance before raising this event.
        var selected = _ticker.GetPlayerProfile(args.Player);
        var preference = Preferences(selected);
        var red = match.Red.Members < match.Blue.Members ||
            match.Red.Members == match.Blue.Members && PreferRed(preference.Score);
        if (!(red ? preference.Red : preference.Blue))
        {
            args.StayInLobby = true;
            Unavailable(args.Player);
            return;
        }

        var team = red ? SpaceBlockTeam.Red : SpaceBlockTeam.Blue;
        var profile = args.Profile;
        if (profile != selected)
            profile = profile.WithLoadout(_loadouts.GetOutfit(selected, args.Player, team));
        Join(match, args.Player, profile, team);
    }

    private void Join(SpaceBlockRuleComponent match, ICommonSession player, HumanoidCharacterProfile profile, SpaceBlockTeam team)
    {
        var member = new SpaceBlockMember(team, profile)
        {
            ShopSignFadeAt = Timing.CurTime + match.ShopSignDuration,
        };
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
        EntityManager.AddComponents(mob, match.PlayerComponents, removeExisting: false);
        var player = EnsureComp<SpaceBlockPlayerComponent>(mob);
        player.Team = member.Team;
        player.Access = home.Access;
        _players.TryGetSessionById(id, out var session);
        var enemy = member.Team == SpaceBlockTeam.Red ? match.Blue : match.Red;
        var spawned = new SpaceBlockSpawnEvent(member, home, session, Gone(enemy.Hub) ? null : enemy.Hub);
        RaiseLocalEvent(mob, ref spawned);

        member.Body = mob;
        member.RespawnAt = null;
        _factions.AddFaction(mob, home.Faction);
        // Preserve the original deadline across lives. Refresh dirties the owner-only snapshot.
        var hud = EnsureComp<SpaceBlockStatusComponent>(mob);
        hud.ShopHub = GetNetEntity(home.Hub);
        hud.ShopSignFadeAt = member.ShopSignFadeAt;
        _status.Refresh(match, mob);

        // Keep one mind per player across lives. The old body and its inventory stay in the world.
        var mind = _mind.GetOrCreateMind(id);
        mind.Comp.CharacterName = member.Profile.Name;
        _mind.TransferTo(mind.Owner, mob);
    }

    private void OnEdgeGuardToggled(Entity<SpaceBlockPlayerComponent> player, ref EdgeGuardToggledEvent args)
    {
        if (TryComp<ActorComponent>(player, out var actor) && ActiveMatch() is { } match &&
            match.Members.TryGetValue(actor.PlayerSession.UserId, out var member) && member.Body == player.Owner)
            member.EdgeGuard = args.Enabled;
    }

    private void OnDeath(SpaceBlockRuleComponent match, SpaceBlockMember member)
    {
        member.Body = null;
        var home = match.Base(member.Team);
        if (!home.Lost)
            member.RespawnAt = Timing.CurTime + match.RespawnDelay / Comp<SpaceBlockHubComponent>(home.Hub).Rate;
    }
}
