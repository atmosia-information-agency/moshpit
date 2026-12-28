using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockSpectatorsComponent : Component
{
    // Invalid while waiting for a mind, including during reconnects.
    public readonly Dictionary<NetUserId, EntityUid> Cameras = new();
}

public sealed partial class SpaceBlockSpectatorSystem : EntitySystem
{
    [Dependency] private SpectatorCameraSystem _cameras = default!;
    [Dependency] private SpaceBlockStatusSystem _status = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnObserver);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
    }

    public void Begin(EntityUid rule, NetUserId id) =>
        Comp<SpaceBlockSpectatorsComponent>(rule).Cameras.TryAdd(id, EntityUid.Invalid);

    public bool IsWatching(NetUserId id)
    {
        var rules = EntityQueryEnumerator<SpaceBlockSpectatorsComponent, ActiveGameRuleComponent>();
        return rules.MoveNext(out var spectators, out _) && spectators.Cameras.ContainsKey(id);
    }

    private void OnObserver(PlayerAttachedEvent args)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound || !HasComp<GhostComponent>(args.Entity))
            return;

        foreach (var rule in _ticker.GetActiveGameRules<SpaceBlockSpectatorsComponent>())
            Begin(rule.Owner, args.Player.UserId);
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent args)
    {
        // Admin respawn wipes the observer's mind. Let them late join again, preserving team respawns.
        var id = args.PlayerSession.UserId;
        foreach (var rule in _ticker.GetActiveGameRules<SpaceBlockSpectatorsComponent>())
        {
            if (!Comp<SpaceBlockRuleComponent>(rule).Members.ContainsKey(id))
                rule.Comp.Cameras.Remove(id);
        }
    }

    // Resolve only after all deaths and respawns for the tick, so observers never follow a stale body.
    public void Refresh(Entity<SpaceBlockRuleComponent> rule)
    {
        var match = rule.Comp;
        var views = Comp<SpaceBlockSpectatorsComponent>(rule).Cameras;
        foreach (var (id, current) in views)
        {
            match.Members.TryGetValue(id, out var member);
            if (member?.Body != null)
            {
                views.Remove(id);
                continue;
            }

            var free = member != null && match.Base(member.Team).Lost;
            var missing = TerminatingOrDeleted(current) || EntityManager.IsQueuedForDeletion(current);
            if (missing || free && !HasComp<GhostComponent>(current))
            {
                if (CreateView(match, id, member, free) is not { } camera)
                    continue;

                views[id] = camera;
                var player = EnsureComp<SpaceBlockPlayerComponent>(camera);
                player.Team = member?.Team;
                player.Watching = true;
                _status.Refresh(match, camera, member?.RespawnAt);
                continue;
            }

            var status = Comp<SpaceBlockStatusComponent>(current);
            if (status.RedLost != match.Red.Lost || status.BlueLost != match.Blue.Lost || status.RespawnAt != member?.RespawnAt)
                _status.Refresh(match, current, member?.RespawnAt);

            if (member != null)
                continue;

            // A neutral observer waits at the red hub during a wipe, then follows the next player.
            var parent = Transform(current).ParentUid;
            if ((parent == match.Red.Grid || _mobs.IsDead(parent)) && _mind.TryGetMind(id, out var viewer))
                _cameras.Watch(viewer.Value, CameraPosition(match, null));
        }
    }

    private EntityUid? CreateView(SpaceBlockRuleComponent match, NetUserId id, SpaceBlockMember? member, bool free)
    {
        if (!_mind.TryGetMind(id, out var mindId, out var mind))
            return null;

        if (!free)
            return _cameras.Watch((mindId.Value, mind), CameraPosition(match, member));

        // Detached ghosts are deleted. The ticker may have already created a replacement on reconnect.
        if (member?.ReconnectUntil != null)
            return null;
        if (mind.OwnedEntity is { } ghost && HasComp<GhostComponent>(ghost) &&
            !TerminatingOrDeleted(ghost) && !EntityManager.IsQueuedForDeletion(ghost))
            return ghost;

        return _ghosts.SpawnGhost((mindId.Value, mind), CameraPosition(match, member));
    }

    private static EntityCoordinates CameraPosition(SpaceBlockRuleComponent match, SpaceBlockMember? member)
    {
        if (member == null)
        {
            foreach (var other in match.Members.Values)
            {
                if (other.Body is { } body)
                    return new EntityCoordinates(body, Vector2.Zero);
            }
        }

        var home = match.Base(member?.Team ?? SpaceBlockTeam.Red);
        return new EntityCoordinates(home.Grid, home.HubPosition);
    }
}
