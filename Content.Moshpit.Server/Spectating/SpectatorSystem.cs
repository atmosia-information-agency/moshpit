using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Spectating;
using Content.Server.Ghost;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Radio;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Spectating;

/// <summary>Modes can grant locked observers access to specific radio channels.</summary>
[ByRefEvent]
public record struct CanSpectatorHearRadioEvent(ProtoId<RadioChannelPrototype> Channel, bool Allowed = false);

/// <summary>Modes supply the living bodies a dead player may follow each tick.</summary>
public sealed partial class SpectatorSystem : EntitySystem
{
    [Dependency] private GhostSystem _ghosts = default!;
    [Dependency] private SpectatorLockSystem _locks = default!;
    [Dependency] private FollowerSystem _followers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public EntityUid? Watch(Entity<MindComponent> viewer, EntityCoordinates fallback, IReadOnlyList<EntityUid> allowed)
    {
        // A temporary admin visit changes CurrentEntity, not the underlying view.
        EntityUid ghost;
        if (viewer.Comp.OwnedEntity is { } current && TryComp<GhostComponent>(current, out var observer) &&
            !TerminatingOrDeleted(current) && !EntityManager.IsQueuedForDeletion(current))
        {
            if (observer.CanGhostInteract)
                return null;
            _ghosts.SetCanReturnToBody((current, observer), false);
            ghost = current;
        }
        else if (_ghosts.SpawnGhost(viewer.AsNullable(), fallback) is { } spawned)
            ghost = spawned;
        else
            return null;

        _locks.SetTargets(ghost, allowed);
        var following = CompOrNull<FollowerComponent>(ghost)?.Following;
        if (allowed.Count == 0)
        {
            if (following is { } old)
                _followers.StopFollowingEntity(ghost, old);
            if (fallback.IsValid(EntityManager) && !TerminatingOrDeleted(fallback.EntityId) &&
                Transform(ghost).Coordinates != fallback)
                _transform.SetCoordinates(ghost, fallback);
            _physics.SetLinearVelocity(ghost, Vector2.Zero);
            return ghost;
        }

        var target = following is { } selected && _followers.CanFollow(ghost, selected) ? selected : allowed[0];
        if (following != target)
            _followers.StartFollowingEntity(ghost, target);

        // Correct displacement even when the follower relation itself survived a teleport.
        var position = new EntityCoordinates(target, Vector2.Zero);
        if (Transform(ghost).Coordinates != position)
            _transform.SetCoordinates(ghost, position);
        return ghost;
    }

    public void Release(EntityUid ghost)
    {
        if (!RemComp<SpectatorLockComponent>(ghost))
            return;
        if (TryComp<FollowerComponent>(ghost, out var follower))
            _followers.StopFollowingEntity(ghost, follower.Following);
    }

    [SubscribeLocalEvent]
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        // Ghosting out of a temporary visit would replace the owned view instead of returning to it.
        if (!args.Handled && !args.Forced && args.Mind.IsVisitingEntity &&
            HasComp<SpectatorLockComponent>(args.Mind.OwnedEntity))
            args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnRadioReceiveAttempt(Entity<SpectatorLockComponent> ghost, ref RadioReceiveAttemptEvent args)
    {
        // The stock observer's radio bypasses both channel and map checks.
        var ev = new CanSpectatorHearRadioEvent(args.Channel.ID);
        RaiseLocalEvent(ghost, ref ev);
        if (!ev.Allowed || !args.Channel.LongRange && Transform(ghost).MapID != Transform(args.RadioSource).MapID)
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.PostRound)
            return;

        foreach (var spectator in EntityManager.AllEntities<SpectatorLockComponent>())
            Release(spectator.Owner);
    }
}
