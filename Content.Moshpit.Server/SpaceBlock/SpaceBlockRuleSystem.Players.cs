using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.Actions;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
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
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SpaceBlockHubSystem _hubs = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedActionsSystem _playerActions = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;

    private static readonly EntProtoId EdgeGuardAction = "ActionSpaceBlockEdgeGuard";

    private void InitializePlayers()
    {
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnStartSpawning);
        SubscribeLocalEvent<PlayerBeforeSpawnEvent>(OnLateJoin);
        SubscribeLocalEvent<RefreshLateJoinAllowedEvent>(OnRefreshLateJoin);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnObserver);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, ToggleSpaceBlockEdgeGuardEvent>(OnToggleEdgeGuard);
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

    private void OnLateJoin(PlayerBeforeSpawnEvent args)
    {
        if (args.Handled || ActiveMatch() is not { } match)
            return;

        args.Handled = true;
        if (match.Members.ContainsKey(args.Player.UserId) || match.Cameras.ContainsKey(args.Player.UserId))
            return;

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
        status.EdgeGuard = member.EdgeGuard;
        var guard = _playerActions.AddAction(mob, EdgeGuardAction);
        _playerActions.SetToggled(guard, member.EdgeGuard);
        _factions.AddFaction(mob, TeamFaction(member.Team));
        UpdateStatus(match, mob);

        // Keep one mind per player across lives. The old body and its inventory stay in the world.
        var mind = _mind.GetOrCreateMind(id);
        mind.Comp.CharacterName = member.Profile.Name;
        mind.Comp.PreventGhosting = true;
        _mind.TransferTo(mind.Owner, mob);
        if (match.Cameras.Remove(id, out var camera) && !Gone(camera))
            QueueDel(camera);
    }

    private void OnToggleEdgeGuard(Entity<SpaceBlockPlayerComponent> player, ref ToggleSpaceBlockEdgeGuardEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(player, out var actor) || ActiveMatch() is not { } match ||
            !match.Members.TryGetValue(actor.PlayerSession.UserId, out var member) || member.Body != player.Owner)
            return;

        member.EdgeGuard = !member.EdgeGuard;
        player.Comp.EdgeGuard = member.EdgeGuard;
        Dirty(player);
        args.Toggle = true;
        args.Handled = true;
    }

    private void OnDeath(SpaceBlockRuleComponent match, NetUserId id, SpaceBlockMember member)
    {
        member.Body = null;
        var home = match.Base(member.Team);
        if (!home.Lost)
            member.RespawnAt = Timing.CurTime + match.RespawnDelay / Comp<SpaceBlockHubComponent>(home.Hub).Rate;
        match.Cameras.TryAdd(id, EntityUid.Invalid);
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent args)
    {
        // Admin respawn wipes the observer's mind. A stale camera would consume the next
        // late join without attaching the session to anything. Keep team respawns intact.
        var id = args.PlayerSession.UserId;
        if (ActiveMatch() is { } match && !match.Members.ContainsKey(id) &&
            match.Cameras.Remove(id, out var camera) && !Gone(camera))
            QueueDel(camera);
    }

    private void OnObserver(PlayerAttachedEvent args)
    {
        // Route engine-created observers through the same spectator rules as deaths.
        if (GameTicker.RunLevel == GameRunLevel.InRound && HasComp<GhostComponent>(args.Entity) && ActiveMatch() is { } match)
            match.Cameras.TryAdd(args.Player.UserId, EntityUid.Invalid);
    }

    private void UpdateCameras(SpaceBlockRuleComponent match)
    {
        foreach (var (id, current) in match.Cameras)
        {
            match.Members.TryGetValue(id, out var member);
            var free = member != null && match.Base(member.Team).Lost;
            if (Gone(current) || free && !HasComp<GhostComponent>(current))
            {
                if (CreateCamera(match, id, member, free) is not { } camera)
                    continue;
                if (!Gone(current))
                    QueueDel(current);

                match.Cameras[id] = camera;
                var status = EnsureComp<SpaceBlockPlayerComponent>(camera);
                status.Team = member?.Team;
                status.Watching = true;
                UpdateStatus(match, camera, member?.RespawnAt);
                continue;
            }

            var view = Comp<SpaceBlockStatusComponent>(current);
            var changed = view.RedLost != match.Red.Lost || view.BlueLost != match.Blue.Lost;
            if (changed || view.RespawnAt != member?.RespawnAt || view.Music != match.Music)
                UpdateStatus(match, current, member?.RespawnAt);
            if (free)
                continue;

            var parent = Transform(current).ParentUid;
            // A spectator can be waiting at the hub during a wipe. Only move when a target is available.
            var waiting = member == null && parent == match.Red.Grid;
            var targetDied = HasComp<SpaceBlockPlayerComponent>(parent) && _mobs.IsDead(parent);
            if (!changed && !waiting && !targetDied)
                continue;

            var destination = CameraPosition(match, member);
            if (parent != destination.EntityId)
                _transform.SetCoordinates(current, destination);
        }
    }

    private EntityUid? CreateCamera(SpaceBlockRuleComponent match, NetUserId id, SpaceBlockMember? member, bool free)
    {
        if (!_mind.TryGetMind(id, out var mindId, out var mind))
            return null;

        if (free)
        {
            // Detached ghosts are deleted. On reconnect the ticker may already have supplied a new one.
            if (member?.ReconnectUntil != null)
                return null;
            if (mind.OwnedEntity is { } ghost && !Gone(ghost) && HasComp<GhostComponent>(ghost))
                return ghost;

            return _ghosts.SpawnGhost((mindId.Value, mind), CameraPosition(match, member));
        }

        var camera = SpawnAttachedTo("MoshpitSpaceBlockCamera", CameraPosition(match, member));
        mind.PreventGhosting = true;
        _mind.TransferTo(mindId.Value, camera);
        return camera;
    }

    private EntityCoordinates CameraPosition(SpaceBlockRuleComponent match, SpaceBlockMember? member)
    {
        var home = match.Base(member?.Team ?? SpaceBlockTeam.Red);
        if (member == null)
        {
            foreach (var other in match.Members.Values)
            {
                if (other.Body is { } body)
                    return new EntityCoordinates(body, Vector2.Zero);
            }
        }

        return new EntityCoordinates(home.Grid, home.HubPosition);
    }

    private void UpdateStatus(SpaceBlockRuleComponent match, EntityUid uid, TimeSpan? respawnAt = null)
    {
        var status = EnsureComp<SpaceBlockStatusComponent>(uid);
        if (Comp<SpaceBlockPlayerComponent>(uid).Team is { } team)
            status.HomeIntegrity = match.Base(team).Integrity;
        status.RedLost = match.Red.Lost;
        status.BlueLost = match.Blue.Lost;
        status.Deadline = match.Deadline;
        status.Music = match.Music;
        status.RespawnAt = respawnAt;
        Dirty(uid, status);
    }
}
