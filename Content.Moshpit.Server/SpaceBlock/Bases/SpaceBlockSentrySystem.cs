using Content.Server.NPC;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Interaction;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Power;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent, Access(typeof(SpaceBlockSentrySystem))]
public sealed partial class SpaceBlockSentryComponent : Component
{
    [DataField(required: true)] public float FireRange;
    [DataField(required: true)] public CollisionGroup CollisionMask;

    public EntityUid Hub;
}

/// <summary>Leave acquisition and firing to the energy turret HTN. Check the mount and beam path at shot time.</summary>
public sealed partial class SpaceBlockSentrySystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public void Connect(Entity<SpaceBlockSentryComponent> sentry, SpaceBlockBase home)
    {
        var component = sentry.Comp;
        component.Hub = home.Hub;
        home.Sentries.Add(sentry);
        _factions.AddFaction(sentry.Owner, home.Faction);

        // Match acquisition to the shot check without replacing the turret's inherited blackboard.
        if (TryComp<HTNComponent>(sentry, out var htn))
        {
            htn.Blackboard.SetValue(NPCBlackboard.VisionRadius, component.FireRange);
            htn.Blackboard.SetValue(NPCBlackboard.AggroVisionRadius, component.FireRange);
            htn.Blackboard.SetValue(NPCBlackboard.RangedRange, component.FireRange);
        }

        _appearance.SetData(sentry, PowerDeviceVisuals.Powered, true);
    }

    public void Disable(SpaceBlockBase home)
    {
        foreach (var sentry in home.Sentries)
            Disable(sentry);
    }

    private void Disable(EntityUid sentry)
    {
        if (TerminatingOrDeleted(sentry) || EntityManager.IsQueuedForDeletion(sentry) ||
            !TryComp<HTNComponent>(sentry, out var htn))
            return;

        _htn.SetHTNEnabled((sentry, htn), false);
        _appearance.SetData(sentry, PowerDeviceVisuals.Powered, false);
    }

    [SubscribeLocalEvent]
    private void OnAttemptShoot(Entity<SpaceBlockSentryComponent> sentry, ref AttemptShootEvent args)
    {
        // Energy turret AI checks opaque cover periodically. A teammate can step into the beam between checks.
        if (TerminatingOrDeleted(sentry.Comp.Hub) || EntityManager.IsQueuedForDeletion(sentry.Comp.Hub) ||
            Transform(sentry) is not { Anchored: true, GridUid: { } grid } || grid != Transform(sentry.Comp.Hub).GridUid ||
            !TryComp<NPCRangedCombatComponent>(sentry, out var combat) ||
            !_interaction.InRangeUnobstructed(sentry.Owner, combat.Target, sentry.Comp.FireRange, sentry.Comp.CollisionMask))
            args.Cancelled = true;
    }
}
