using System;
using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Movement;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Implants;
using Content.Server.Mind;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Pinpointer;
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
    [Dependency] private SpaceBlockLoadoutSystem _loadouts = default!;
    [Dependency] private SpaceBlockHubSystem _hubs = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SpaceBlockSpectatorSystem _spectators = default!;
    [Dependency] private SubdermalImplantSystem _implants = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPinpointerSystem _pinpointers = default!;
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
        var red = SpaceBlockLoadoutSystem.Priority(profile, SpaceBlockTeam.Red);
        var blue = SpaceBlockLoadoutSystem.Priority(profile, SpaceBlockTeam.Blue);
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

    private void OnJoinedLobby(PlayerJoinedLobbyEvent args)
    {
        // Round restart sends everyone to the lobby before deleting the entire match.
        if (GameTicker.RunLevel != GameRunLevel.InRound)
            return;

        // Admin respawn wipes the mind. Drop the whole previous life, including any pending respawn,
        // before the player can choose to join a team or observe. Reconnects with a mind skip the lobby.
        if (ActiveMatch() is { } match)
            ResetPlayer(match, args.PlayerSession.UserId);
    }

    private void ResetPlayer(SpaceBlockRuleComponent match, NetUserId id)
    {
        if (match.Members.Remove(id, out var member) && member.ReconnectUntil == null)
            ChangeRoster(match, member.Team, -1);
    }

    private void OnLateJoin(PlayerBeforeSpawnEvent args)
    {
        if (args.Handled || ActiveMatch() is not { } match)
            return;

        args.Handled = true;
        var id = args.Player.UserId;
        // With the lobby disabled, respawn goes directly from mind wipe to late join.
        if (!_mind.TryGetMind(id, out _, out var mind))
            ResetPlayer(match, id);
        else if (match.Members.ContainsKey(id) || HasComp<GhostComponent>(mind.CurrentEntity))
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
            ShopSignFadeAt = Timing.CurTime + TimeSpan.FromSeconds(30),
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

        _players.TryGetSessionById(id, out var session);
        _loadouts.Equip(mob, _loadouts.GetOutfit(member.Profile, session, member.Team), member.Team);
        _spawning.EquipStartingGear(mob, member.Team == SpaceBlockTeam.Red ? "SpaceBlockRedGear" : "SpaceBlockBlueGear");
        _implants.AddImplant(mob, member.Team == SpaceBlockTeam.Red
            ? "MoshpitSpaceBlockRedRadioImplant"
            : "MoshpitSpaceBlockBlueRadioImplant");
        if (_inventory.TryGetSlotEntity(mob, "pocket1", out var item) && TryComp<PinpointerComponent>(item, out var pin))
        {
            var enemy = member.Team == SpaceBlockTeam.Red ? match.Blue : match.Red;
            if (!Gone(enemy.Hub))
                _pinpointers.SetTarget((item.Value, pin), enemy.Hub);
            _pinpointers.TogglePinpointer((item.Value, pin));
        }

        member.Body = mob;
        member.RespawnAt = null;
        var status = EnsureComp<SpaceBlockPlayerComponent>(mob);
        status.Team = member.Team;
        AddComp(mob, new EdgeGuardComponent
        {
            Enabled = member.EdgeGuard,
            SafeDistance = 12f,
        });
        _factions.AddFaction(mob, TeamFaction(member.Team));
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
