using System;
using System.Numerics;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Robust.Server.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.Weapons;

/// <summary>
/// Clip fast bullets at the first blocker. Normal contacts on the next substep still own damage,
/// reflection and deletion. This adapter is only built with Monolith's server physics.
/// </summary>
public sealed partial class BulletSweepSystem : EntitySystem
{
    [Dependency] private RequireProjectileTargetSystem _targets = default!;
    [Dependency] private IGameTiming _timing = default!;

    private Sweep _sweep = default!;

    public override void Initialize()
    {
        base.Initialize();
        _sweep = new Sweep(EntityManager, _timing, _targets);
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(BeforeSolve);
        SubscribeLocalEvent<PhysicsUpdateAfterSolveEvent>(AfterSolve);
    }

    private void BeforeSolve(ref PhysicsUpdateBeforeSolveEvent args) => _sweep.BeforeSolve(args.DeltaTime);
    private void AfterSolve(ref PhysicsUpdateAfterSolveEvent args) => _sweep.AfterSolve(args.DeltaTime);

    private sealed class Sweep(IEntityManager entities, IGameTiming timing, RequireProjectileTargetSystem targets)
        : SweptCollision<ProjectileComponent>(entities, SharedProjectileSystem.ProjectileFixture)
    {
        private readonly EntityQuery<RequireProjectileTargetComponent> _targetQuery = entities.GetEntityQuery<RequireProjectileTargetComponent>();

        protected override bool TryStart(Entity<ProjectileComponent> body, out Vector2 launchOffset)
        {
            launchOffset = Vector2.Zero;
            return IsActive(body);
        }

        protected override bool IsActive(Entity<ProjectileComponent> body) =>
            body.Comp is { PredictFlight: true, ProjectileSpent: false, Shooter: not null };

        protected override bool ShouldSweep(float distance, float stepTime, Box2 bounds) =>
            distance >= MathF.Min(bounds.Width, bounds.Height);

        protected override bool CanHit(Entity<ProjectileComponent> body, EntityUid other) =>
            !body.Comp.Ignores(other, timing.CurTime);

        protected override bool ShouldPassThrough(Entity<ProjectileComponent> body, EntityUid other) =>
            _targetQuery.TryGetComponent(other, out var target) && targets.ShouldPassThrough(body, (other, target));
    }
}
