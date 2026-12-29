using Content.Shared.Damage.Components;
using Content.Shared.Projectiles;
using Content.Shared.Standing;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Events;

namespace Content.Shared.Damage.Systems;

public sealed partial class RequireProjectileTargetSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RequireProjectileTargetComponent, PreventCollideEvent>(PreventCollide);
        SubscribeLocalEvent<RequireProjectileTargetComponent, StoodEvent>(StandingBulletHit);
        SubscribeLocalEvent<RequireProjectileTargetComponent, DownedEvent>(LayingBulletPass);
    }

    private void PreventCollide(Entity<RequireProjectileTargetComponent> ent, ref PreventCollideEvent args)
    {
        if (!args.Cancelled && ent.Comp.Active && TryComp(args.OtherEntity, out ProjectileComponent? projectile))
            args.Cancelled = ShouldPassThrough((args.OtherEntity, projectile), ent);
    }

    /// <summary>Shared by discrete contacts and server projectile sweeps.</summary>
    public bool ShouldPassThrough(Entity<ProjectileComponent> projectile, Entity<RequireProjectileTargetComponent> target)
    {
        // A contained shooter still has to hit the crate. Grenades can already have been deleted.
        return target.Comp.Active && CompOrNull<TargetedProjectileComponent>(projectile)?.Target != target.Owner &&
               projectile.Comp.Shooter is { } shooter && !TerminatingOrDeleted(shooter) &&
               !_container.IsEntityOrParentInContainer(shooter);
    }

    private void SetActive(Entity<RequireProjectileTargetComponent> ent, bool value)
    {
        if (ent.Comp.Active == value)
            return;

        ent.Comp.Active = value;
        Dirty(ent);
    }

    private void StandingBulletHit(Entity<RequireProjectileTargetComponent> ent, ref StoodEvent args)
    {
        SetActive(ent, false);
    }

    private void LayingBulletPass(Entity<RequireProjectileTargetComponent> ent, ref DownedEvent args)
    {
        SetActive(ent, true);
    }
}
