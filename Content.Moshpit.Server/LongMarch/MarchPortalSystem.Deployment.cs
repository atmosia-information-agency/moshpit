using Content.Moshpit.Shared.LongMarch;
using Content.Server.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class MarchPortalSystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MarchDefensePlacementSystem _placement = default!;
    [Dependency] private PopupSystem _popup = default!;

    private bool Available(EntityUid uid) => !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) && !Paused(uid);

    public bool IsDeployed(EntityUid beacon, EntityUid grid) =>
        TryComp<MarchPortalComponent>(beacon, out var portal) && portal.Running && Available(beacon) &&
        Transform(beacon) is { Anchored: true } transform && transform.ParentUid == grid &&
        HasComp<MapGridComponent>(grid) && Available(grid);

    private bool CanOperate(EntityUid user, EntityUid beacon) =>
        Available(user) && HasComp<ActorComponent>(user) &&
        TryComp<LongMarchStatusComponent>(user, out var status) && !status.Waiting && _mobs.IsAlive(user) &&
        _blocker.CanComplexInteract(user) && _blocker.CanInteract(user, beacon);

    private bool CanUseDeployed(EntityUid user, EntityUid beacon) =>
        CanOperate(user, beacon) && IsDeployed(beacon, Transform(user).ParentUid) &&
        _interaction.InRangeAndAccessible(user, beacon);

    [SubscribeLocalEvent]
    private void OnActivate(Entity<MarchPortalComponent> beacon, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || !CanUseDeployed(args.User, beacon))
            return;

        args.Handled = true;
        var ev = new MarchPortalUseEvent(args.User);
        RaiseLocalEvent(beacon, ref ev);
    }

    [SubscribeLocalEvent]
    private void OnInsert(Entity<MarchPortalComponent> beacon, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (Transform(beacon).Anchored)
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnPlacement(Entity<MarchPortalComponent> beacon, ref AfterInteractEvent args)
    {
        if (args.Handled || _hands.GetActiveItem(args.User) != beacon.Owner || !CanOperate(args.User, beacon))
            return;

        args.Handled = true;
        var grid = Transform(args.User).ParentUid;
        if (!args.CanReach || !args.ClickLocation.IsValid(EntityManager) || !TryComp<MapGridComponent>(grid, out var mapGrid))
        {
            Blocked(args.User);
            return;
        }

        var tile = _map.GetTileRef((grid, mapGrid), args.ClickLocation);
        var center = _map.GridTileToLocal(grid, mapGrid, tile.GridIndices);
        if (!CanDeploy(beacon, args.User, center))
        {
            Blocked(args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, beacon.Comp.DeployTime,
            new DeployMarchPortalEvent(GetNetCoordinates(center)), beacon, used: beacon)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            CancelDuplicate = false,
        });
    }

    private bool CanDeploy(EntityUid beacon, EntityUid user, EntityCoordinates center) =>
        Available(beacon) && !Transform(beacon).Anchored && _hands.GetActiveItem(user) == beacon &&
        center.EntityId == Transform(user).ParentUid && HasComp<MapGridComponent>(center.EntityId) &&
        Available(center.EntityId) && _interaction.InRangeUnobstructed(user, center) && _placement.IsClear(center);

    private void Blocked(EntityUid user) => _popup.PopupEntity(Loc.GetString("march-portal-blocked"), user, user);

    [SubscribeLocalEvent]
    private void OnDeploy(Entity<MarchPortalComponent> beacon, ref DeployMarchPortalEvent args)
    {
        if (args.Handled || args.Cancelled || !CanOperate(args.User, beacon))
            return;

        args.Handled = true;
        var center = GetCoordinates(args.Center);
        if (!CanDeploy(beacon, args.User, center) || !_hands.TryDrop(args.User, beacon.Owner, center) ||
            !_transform.AnchorEntity(beacon.Owner, center))
            Blocked(args.User);
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<MarchPortalComponent> beacon, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null ||
            !CanUseDeployed(args.User, beacon))
            return;

        var user = args.User;
        var busy = beacon.Comp.Partner != null;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("long-march-fold-machine"),
            Disabled = busy,
            Message = busy ? Loc.GetString("march-portal-busy") : null,
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, beacon.Comp.FoldTime,
                new FoldMarchPortalEvent(), beacon, beacon)
            {
                BreakOnDamage = true,
                BreakOnMove = true,
                NeedHand = true,
                CancelDuplicate = false,
            }),
        });
    }

    [SubscribeLocalEvent]
    private void OnFold(Entity<MarchPortalComponent> beacon, ref FoldMarchPortalEvent args)
    {
        if (args.Cancelled || args.Handled || beacon.Comp.Partner != null || !CanUseDeployed(args.User, beacon) ||
            _transform.Unanchor(beacon))
            return;

        args.Handled = true;
        _hands.TryPickupAnyHand(args.User, beacon);
    }
}
