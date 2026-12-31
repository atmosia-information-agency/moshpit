using System.Linq;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Audio;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Lathe;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.Generator;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchMachineKitSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private LongMarchFoldingPrototype Settings => ProtoMan.EnumeratePrototypes<LongMarchFoldingPrototype>().Single();

    [SubscribeLocalEvent]
    private void OnInit(Entity<LongMarchMachineKitComponent> kit, ref ComponentInit args)
    {
        kit.Comp.Slot = (ContainerSlot) _containers.GetContainer(kit, "machine");
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<LongMarchMachineKitComponent> kit, ref ComponentShutdown args)
    {
        // A live kit can lose its component while the container still owns a paused machine.
        // Eject it while OnRemoved can still restore ambience and simulation.
        if (!TerminatingOrDeleted(kit) && kit.Comp.Slot.ContainedEntity is { } machine && !TerminatingOrDeleted(machine))
            _containers.Remove(machine, kit.Comp.Slot, force: true, localRotation: kit.Comp.Facing);
    }

    private bool Explorer(EntityUid user) => TryComp<LongMarchStatusComponent>(user, out var status) && !status.Waiting;

    private bool Eligible(EntityUid machine)
    {
        if (TerminatingOrDeleted(machine) || EntityManager.IsQueuedForDeletion(machine) || Paused(machine))
            return false;

        var transform = Transform(machine);
        return transform.ParentUid == transform.GridUid && MetaData(machine).EntityPrototype is { } prototype &&
               Settings.Machines.Contains(prototype);
    }

    [SubscribeLocalEvent]
    private void GetVerbs(GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null ||
            !Explorer(args.User) || !Eligible(args.Target))
            return;

        var reason = BlockedReason(args.Target);
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("long-march-fold-machine"),
            Disabled = reason != null,
            Message = reason ?? Loc.GetString("long-march-fold-hint"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, Settings.Delay,
                new LongMarchFoldMachineEvent(), args.User, args.Target)
            {
                BreakOnDamage = true,
                BreakOnMove = true,
                NeedHand = true,
                CancelDuplicate = false,
            }),
        });
    }

    private string? BlockedReason(EntityUid machine)
    {
        if (TryComp<LatheComponent>(machine, out var lathe) && (lathe.CurrentRecipe != null || lathe.Queue.Count != 0))
            return Loc.GetString("long-march-fold-queue");
        if (TryComp<FuelGeneratorComponent>(machine, out var generator) && generator.On || HasComp<ActiveGeneratorRevvingComponent>(machine))
            return Loc.GetString("long-march-fold-running");
        if (TryComp<PullableComponent>(machine, out var pullable) && pullable.BeingPulled)
            return Loc.GetString("long-march-fold-pulled");
        if (Occupied(machine))
            return Loc.GetString("long-march-fold-occupied");
        return null;
    }

    private bool Occupied(EntityUid uid)
    {
        if (HasComp<MobStateComponent>(uid) || HasComp<ActorComponent>(uid) ||
            TryComp<StrapComponent>(uid, out var strap) && strap.BuckledEntities.Count != 0)
            return true;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (Occupied(child))
                return true;
        }
        return false;
    }

    [SubscribeLocalEvent]
    private void OnFold(Entity<LongMarchStatusComponent> user, ref LongMarchFoldMachineEvent args)
    {
        if (args.Cancelled || args.Handled || user.Comp.Waiting || args.User != user.Owner ||
            args.Target is not { } machine || !Eligible(machine) || !_blocker.CanComplexInteract(user) ||
            !_blocker.CanInteract(user, machine) || !_interaction.InRangeAndAccessible(user.Owner, machine))
            return;

        args.Handled = true;
        if (BlockedReason(machine) is { } reason)
        {
            _popup.PopupEntity(reason, machine, user);
            return;
        }

        var pose = Transform(machine);
        var kit = SpawnAttachedTo(Settings.Kit, pose.Coordinates);
        var packed = Comp<LongMarchMachineKitComponent>(kit);
        packed.Facing = pose.LocalRotation;
        // Insertion unanchors first, disconnecting both cable nodes and extension receivers.
        if (!_containers.Insert(machine, packed.Slot))
        {
            QueueDel(kit);
            return;
        }

        _metadata.SetEntityName(kit, Loc.GetString("long-march-kit-name", ("machine", Name(machine))));
        _hands.TryPickupAnyHand(user, kit);
    }

    [SubscribeLocalEvent]
    private void OnInserted(Entity<LongMarchMachineKitComponent> kit, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container != kit.Comp.Slot)
            return;

        _ui.CloseUis(args.Entity);
        kit.Comp.Ambience = TryComp<AmbientSoundComponent>(args.Entity, out var sound) && sound.Enabled;
        _ambient.SetAmbience(args.Entity, false);
        _metadata.SetEntityPaused(args.Entity, true);
    }

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<LongMarchMachineKitComponent> kit, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container != kit.Comp.Slot || TerminatingOrDeleted(args.Entity))
            return;

        _metadata.SetEntityPaused(args.Entity, false);
        _ambient.SetAmbience(args.Entity, kit.Comp.Ambience);
    }

    [SubscribeLocalEvent]
    private void OnUnfold(Entity<LongMarchMachineKitComponent> kit, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is { } target && !HasComp<CableComponent>(target) ||
            !Explorer(args.User) || _hands.GetActiveItem(args.User) != kit.Owner ||
            !_blocker.CanComplexInteract(args.User) || Paused(kit) || EntityManager.IsQueuedForDeletion(kit) ||
            kit.Comp.Slot.ContainedEntity is not { } machine || TerminatingOrDeleted(machine) || EntityManager.IsQueuedForDeletion(machine))
            return;

        args.Handled = true;
        if (!args.CanReach || !args.ClickLocation.IsValid(EntityManager) || _containers.IsEntityInContainer(args.User) ||
            Transform(args.User).GridUid is not { } gridId || !TryComp<MapGridComponent>(gridId, out var grid) ||
            !_interaction.InRangeUnobstructed(args.User, args.ClickLocation) ||
            !TryDeploy(kit, machine, args.User, (gridId, grid), args.ClickLocation))
        {
            _popup.PopupEntity(Loc.GetString("long-march-unfold-blocked"), args.User, args.User);
        }
    }

    private bool TryDeploy(Entity<LongMarchMachineKitComponent> kit, EntityUid machine, EntityUid user,
        Entity<MapGridComponent> grid, EntityCoordinates click)
    {
        var tile = _map.GetTileRef(grid, click);
        var center = _map.GridTileToLocal(grid, grid.Comp, tile.GridIndices);
        if (_turf.IsSpace(tile) || !_turf.GetContentTileDefinition(tile).Sturdy || !_interaction.InRangeUnobstructed(user, center))
            return false;

        foreach (var other in _lookup.GetLocalEntitiesIntersecting(tile, flags: LookupFlags.Uncontained))
        {
            // Floor cables should connect to the newly anchored equipment, not obstruct it.
            if (HasComp<CableComponent>(other))
                continue;
            if (Transform(other).Anchored || HasComp<MobStateComponent>(other) || HasComp<ActorComponent>(other) ||
                HasComp<ItemComponent>(other) || TryComp<PhysicsComponent>(other, out var body) && body.Hard)
                return false;
        }

        if (!_containers.Remove(machine, kit.Comp.Slot, destination: center, localRotation: kit.Comp.Facing))
            return false;
        if (!_transform.AnchorEntity(machine, tile))
        {
            _containers.Insert(machine, kit.Comp.Slot, force: true);
            return false;
        }

        QueueDel(kit);
        return true;
    }
}
