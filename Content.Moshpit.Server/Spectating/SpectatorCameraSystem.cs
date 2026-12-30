using Content.Server.Mind;
using Content.Shared.Ghost.Systems;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Spectating;

[RegisterComponent]
public sealed partial class SpectatorCameraComponent : Component;

/// <summary>A locked viewpoint. The calling mode chooses the target and when the viewer may leave.</summary>
public sealed partial class SpectatorCameraSystem : EntitySystem
{
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpectatorCameraComponent, GhostAttemptEvent>(OnGhostAttempt);
        SubscribeLocalEvent<SpectatorCameraComponent, MindRemovedMessage>(OnMindRemoved);
    }

    /// <summary>Attach to a moving target or a fixed position on a grid. Retarget without detaching the viewer.</summary>
    public EntityUid Watch(
        Entity<MindComponent> viewer,
        EntityCoordinates position,
        EntProtoId<SpectatorCameraComponent> prototype)
    {
        if (viewer.Comp.OwnedEntity is { } current && HasComp<SpectatorCameraComponent>(current) &&
            !TerminatingOrDeleted(current) && !EntityManager.IsQueuedForDeletion(current))
        {
            if (Transform(current).Coordinates != position)
                _transform.SetCoordinates(current, position);
            return current;
        }

        var camera = SpawnAttachedTo(prototype, position);
        _minds.TransferTo(viewer.Owner, camera, mind: viewer.Comp);
        return camera;
    }

    // Keep the lock local to the camera. The viewer's next body retains its own ghosting policy.
    private void OnGhostAttempt(Entity<SpectatorCameraComponent> camera, ref GhostAttemptEvent args) => args.Cancelled = true;

    private void OnMindRemoved(EntityUid camera, SpectatorCameraComponent component, MindRemovedMessage args)
    {
        if (!TerminatingOrDeleted(camera))
            QueueDel(camera);
    }
}
