using System.Numerics;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    protected readonly record struct Shot(EntityCoordinates Origin, Vector2 Velocity, Angle Aim, Angle RecoilAngle, Vector2 Direction);

    protected bool CanPredictVolley(List<(EntityUid? Entity, IShootable Shootable)> ammo)
    {
        foreach (var (_, shootable) in ammo)
        {
            if (shootable is not CartridgeAmmoComponent { Spent: false } cartridge)
                return false;

            var proto = ProtoMan.Index(cartridge.Prototype);
            if (!PredictsFlight(proto) ||
                proto.TryComp<ProjectileSpreadComponent>(out var fan, Factory) && !PredictsFlight(ProtoMan.Index(fan.Proto)))
                return false;
        }

        return ammo.Count > 0;
    }

    private bool PredictsFlight(EntityPrototype proto) =>
        proto.TryComp<ProjectileComponent>(out var projectile, Factory) && projectile.PredictFlight;

    protected Shot PrepareShot(Entity<GunComponent> gun, EntityCoordinates from, EntityCoordinates to, bool predict)
    {
        var start = TransformSystem.ToMapCoordinates(from);
        var delta = TransformSystem.ToMapCoordinates(to).Position - start.Position;
        var aim = delta.ToAngle();
        var origin = Maps.TryFindGridAt(start, out var grid, out _)
            ? TransformSystem.WithEntityId(from, grid)
            : new EntityCoordinates(Maps.GetMapOrInvalid(start.MapId), start.Position);
        if (!origin.EntityId.Valid)
            return default;

        // Advance once per volley. The server alone handles exotic ammo and keeps its usual random draw.
        var comp = gun.Comp;
        var elapsed = (Timing.CurTime - comp.LastFire).TotalSeconds;
        comp.CurrentAngle = new Angle(MathHelper.Clamp(
            comp.CurrentAngle.Theta + comp.AngleIncreaseModified.Theta - comp.AngleDecayModified.Theta * elapsed,
            comp.MinAngleModified.Theta, comp.MaxAngleModified.Theta));
        comp.LastFire = comp.NextFire;
        DirtyFields(gun.AsNullable(), null, nameof(GunComponent.CurrentAngle), nameof(GunComponent.LastFire));
        var offset = predict ? NextRecoil(gun) : Random.NextFloat(-0.5f, 0.5f);
        var angle = aim + comp.CurrentAngle * offset;
        return new Shot(origin, Physics.GetMapLinearVelocity(origin), aim, angle, angle.ToVec() * delta.Length());
    }

    private float NextRecoil(Entity<GunComponent> gun)
    {
        // Xorshift32. A gun's network ID is stable across peers even if input arrives a tick late.
        var state = gun.Comp.RecoilState;
        if (state == 0)
            state = unchecked((uint) GetNetEntity(gun).Id * 0x9E3779B9u);
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        gun.Comp.RecoilState = state;
        DirtyField(gun.AsNullable(), nameof(GunComponent.RecoilState));
        return (state >> 8) * (1f / 16777216f) - 0.5f;
    }

    protected void LaunchProjectiles(EntityUid first, in Shot shot, Entity<GunComponent> gun, EntityUid? user,
        List<EntityUid>? fired = null)
    {
        if (!TryComp<ProjectileSpreadComponent>(first, out var fan) || fan.Count <= 1)
        {
            ShootOrThrow(first, shot.Direction, shot.Velocity, gun, user);
            fired?.Add(first);
            return;
        }

        // Fans are centered on the original aim. Compute the inclusive endpoints without an angle array.
        var ev = new GunGetAmmoSpreadEvent(fan.Spread);
        RaiseLocalEvent(gun, ref ev);
        var start = shot.Aim - ev.Spread / 2;
        for (var i = 0; i < fan.Count; i++)
        {
            var uid = i == 0 ? first : PredictedSpawnAttachedTo(fan.Proto, shot.Origin);
            var direction = start + ev.Spread * i / (fan.Count - 1);
            ShootOrThrow(uid, direction.ToVec(), shot.Velocity, gun, user);
            fired?.Add(uid);
        }
    }

    protected void ShootOrThrow(EntityUid uid, Vector2 mapDirection, Vector2 gunVelocity, Entity<GunComponent> gun, EntityUid? user)
    {
        if (gun.Comp.Target is { } target && !TerminatingOrDeleted(target))
        {
            var targeted = EnsureComp<TargetedProjectileComponent>(uid);
            targeted.Target = target;
            Dirty(uid, targeted);
        }

        // Do a throw
        if (!HasComp<ProjectileComponent>(uid))
        {
            RemoveShootable(uid);
            // TODO: Someone can probably yeet this a billion miles so need to pre-validate input somewhere up the call stack.
            ThrowingSystem.TryThrow(uid, mapDirection, gun.Comp.ProjectileSpeedModified, user);
            return;
        }

        ShootProjectile(uid, mapDirection, gunVelocity, gun, user, gun.Comp.ProjectileSpeedModified);
    }
}
