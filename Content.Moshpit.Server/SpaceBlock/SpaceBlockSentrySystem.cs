using Content.Server.NPC.Components;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockSentryComponent : Component
{
    public EntityUid Hub;
}

/// <summary>Leave acquisition and firing to the energy turret HTN. Check the mount and beam path at shot time.</summary>
public sealed partial class SpaceBlockSentrySystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockSentryComponent, AttemptShootEvent>(OnAttemptShoot);
    }

    private void OnAttemptShoot(Entity<SpaceBlockSentryComponent> sentry, ref AttemptShootEvent args)
    {
        // Energy turret AI checks opaque cover periodically. A teammate can step into the beam between checks.
        if (TerminatingOrDeleted(sentry.Comp.Hub) || EntityManager.IsQueuedForDeletion(sentry.Comp.Hub) ||
            Transform(sentry) is not { Anchored: true, GridUid: { } grid } || grid != Transform(sentry.Comp.Hub).GridUid ||
            !TryComp<NPCRangedCombatComponent>(sentry, out var combat) ||
            !_interaction.InRangeUnobstructed(sentry.Owner, combat.Target, 10f, CollisionGroup.Opaque | CollisionGroup.BulletImpassable))
            args.Cancelled = true;
    }
}
