using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.NPC.HTN;
using Content.Server.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class MarchSentrySystem : EntitySystem
{
    [Dependency] private MarchSentryPlacementSystem _placement = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly HashSet<Entity<MarchHunterComponent>> _hunters = new();

    [SubscribeLocalEvent]
    private void OnDeploy(Entity<MarchSentryKitComponent> kit, ref AfterInteractEvent args)
    {
        if (args.Handled || EntityManager.IsQueuedForDeletion(kit) || _hands.GetActiveItem(args.User) != kit.Owner)
            return;

        args.Handled = true;
        if (!args.CanReach || !args.ClickLocation.IsValid(EntityManager) ||
            !_placement.TryGetPlacement(args.User, _transform.ToMapCoordinates(args.ClickLocation), out var center, out var facing))
        {
            _popup.PopupEntity(Loc.GetString("march-sentry-blocked"), args.User, args.User);
            return;
        }

        SpawnAttachedTo(kit.Comp.Sentry, center, rotation: facing);
        QueueDel(kit);
    }

    [SubscribeLocalEvent(after: [typeof(HTNSystem)])]
    private void OnMapInit(Entity<MarchSentryComponent> ent, ref MapInitEvent args)
    {
        // Keep uninitialized maps savable, then retire the stock controller before its first update.
        // The inherited pet interaction would also consume a hand click before the switch.
        RemComp<HTNComponent>(ent);
        RemComp<InteractionPopupComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnArm(Entity<MarchSentryComponent> ent, ref ItemToggleActivateAttemptEvent args)
    {
        if (!Transform(ent).Anchored || EntityManager.IsQueuedForDeletion(ent))
            args.Cancelled = true;
        else if (_guns.GetAmmoCount(ent) == 0)
        {
            args.Cancelled = true;
            args.Popup = Loc.GetString("march-sentry-empty");
        }
    }

    [SubscribeLocalEvent]
    private void OnEject(Entity<MarchSentryComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != SharedGunSystem.MagazineSlot || TerminatingOrDeleted(ent))
            return;

        _toggle.TryDeactivate(ent.Owner);
        // MagazineAmmoProvider only refreshes HasAmmo when a magazine is present.
        _appearance.SetData(ent, AmmoVisuals.HasAmmo, false);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var sentries = EntityQueryEnumerator<MarchSentryComponent, ItemToggleComponent, GunComponent, TransformComponent>();
        while (sentries.MoveNext(out var uid, out var sentry, out var toggle, out var gun, out var mount))
        {
            if (!toggle.Activated || EntityManager.IsQueuedForDeletion(uid))
                continue;
            if (!mount.Anchored)
            {
                _toggle.TryDeactivate((uid, toggle));
                continue;
            }
            if (now < sentry.NextScan || !_guns.CanShoot(gun))
                continue;

            sentry.NextScan = now + sentry.ScanInterval;
            if (_guns.GetAmmoCount(uid) == 0)
            {
                _toggle.TryDeactivate((uid, toggle));
                continue;
            }
            if (FindTarget((uid, sentry), mount) is not { } target)
                continue;

            _guns.AttemptShoot(uid, (uid, gun), target.Comp.Coordinates, target.Owner);
            if (_guns.GetAmmoCount(uid) == 0)
                _toggle.TryDeactivate((uid, toggle));
        }
    }

    private Entity<TransformComponent>? FindTarget(Entity<MarchSentryComponent> ent, TransformComponent mount)
    {
        _hunters.Clear();
        _lookup.GetEntitiesInRange(mount.Coordinates, ent.Comp.Range, _hunters, LookupFlags.Dynamic | LookupFlags.Approximate);
        Entity<TransformComponent>? nearest = null;
        var best = ent.Comp.Range * ent.Comp.Range;
        foreach (var (uid, _) in _hunters)
        {
            var xform = Transform(uid);
            if (xform.ParentUid != mount.ParentUid || EntityManager.IsQueuedForDeletion(uid) || !_mobs.IsAlive(uid))
                continue;

            var delta = xform.LocalPosition - mount.LocalPosition;
            if (delta == Vector2.Zero || delta.LengthSquared() > best ||
                Math.Abs(Angle.ShortestDistance(mount.LocalRotation, delta.ToWorldAngle()).Theta) > ent.Comp.Arc.Theta / 2 ||
                // Low cover blocks interaction but not sight or shots. Bodies can intercept the actual projectile.
                !_interaction.InRangeUnobstructed(ent.Owner, uid, ent.Comp.Range,
                    CollisionGroup.Opaque | CollisionGroup.BulletImpassable, e => HasComp<MobStateComponent>(e)))
                continue;

            nearest = (uid, xform);
            best = delta.LengthSquared();
        }
        return nearest;
    }
}
