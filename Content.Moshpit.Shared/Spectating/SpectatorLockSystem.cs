using System.Collections.Generic;
using Content.Shared.ActionBlocker;
using Content.Shared.Follower;
using Content.Shared.Movement.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.IoC;

namespace Content.Moshpit.Shared.Spectating;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(SpectatorLockSystem))]
public sealed partial class SpectatorLockComponent : Component
{
    public override bool SendOnlyToOwner => true;

    // Keep remote targets as network IDs. They need not be in the viewer's PVS.
    [AutoNetworkedField] public NetEntity[] Targets = [];
}

public sealed partial class SpectatorLockSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public void SetTargets(EntityUid ghost, IReadOnlyList<EntityUid> allowed)
    {
        var spectator = EnsureComp<SpectatorLockComponent>(ghost);
        var targets = spectator.Targets;
        if (targets.Length == allowed.Count)
        {
            var i = 0;
            while (i < targets.Length && targets[i] == GetNetEntity(allowed[i]))
                i++;
            if (i == targets.Length)
                return;
        }

        targets = new NetEntity[allowed.Count];
        for (var i = 0; i < targets.Length; i++)
            targets[i] = GetNetEntity(allowed[i]);
        spectator.Targets = targets;
        Dirty(ghost, spectator);
    }

    [SubscribeLocalEvent]
    private void OnGetTargets(Entity<SpectatorLockComponent> ghost, ref GetFollowTargetsEvent args) =>
        args.Targets = ghost.Comp.Targets;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SpectatorLockComponent> ghost, ref ComponentStartup args) =>
        _blocker.UpdateCanMove(ghost);

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<SpectatorLockComponent> ghost, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ghost))
            _blocker.UpdateCanMove(ghost);
    }

    [SubscribeLocalEvent]
    private void OnCanMove(Entity<SpectatorLockComponent> ghost, ref UpdateCanMoveEvent args)
    {
        if (ghost.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }
}
