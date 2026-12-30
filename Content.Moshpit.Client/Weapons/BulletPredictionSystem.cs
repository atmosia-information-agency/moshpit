using Content.Moshpit.Shared.GameRules;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.Physics;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.Weapons;

/// <summary>
/// Run both the temporary projectile and its server replacement on the shooter's prediction timeline.
/// Remote shots stay on the interpolation timeline with their shooters.
/// </summary>
public sealed partial class BulletPredictionSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CartridgeAmmoComponent, MapInitEvent>(OnCartridgeInit);
        SubscribeLocalEvent<ProjectileComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ProjectileComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<ProjectileComponent, UpdateIsPredictedEvent>(OnPredict);
        SubscribeLocalEvent<ProjectileComponent, StartCollideEvent>(OnContact);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(ev => Refresh(ev.Entity));
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(ev => Refresh(ev.Entity));
    }

    private void OnCartridgeInit(Entity<CartridgeAmmoComponent> cartridge, ref MapInitEvent args)
    {
        // Counted ammo materializes here on each replay. Physical cartridges already carry the server's choice.
        if (IsClientSide(cartridge) && TrySingle<CartridgeProjectilePredictionComponent>(out var prediction) &&
            prediction.Value.Comp.Replacements.TryGetValue(cartridge.Comp.Prototype, out var projectile))
            cartridge.Comp.Prototype = projectile;
    }

    private void Refresh(EntityUid shooter)
    {
        var query = EntityQueryEnumerator<ProjectileComponent>();
        while (query.MoveNext(out var uid, out var projectile))
        {
            if (projectile.PredictFlight && projectile.Shooter == shooter)
                _physics.UpdateIsPredicted(uid);
        }
    }

    private void OnStartup(Entity<ProjectileComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.PredictFlight)
            _physics.UpdateIsPredicted(ent);
    }

    private void OnState(Entity<ProjectileComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        // Also handles changes of shooter on reflection.
        if (ent.Comp.PredictFlight)
            _physics.UpdateIsPredicted(ent);
    }

    private bool IsLocal(ProjectileComponent projectile) =>
        projectile.PredictFlight && projectile.Shooter is { } shooter && shooter == _players.LocalEntity;

    private void OnPredict(Entity<ProjectileComponent> ent, ref UpdateIsPredictedEvent args)
    {
        if (IsLocal(ent.Comp))
            args.IsPredicted = true;
    }

    private void OnContact(Entity<ProjectileComponent> ent, ref StartCollideEvent args)
    {
        // Impact effects, penetration, reflection and damage come from the server. A networked
        // projectile's predicted deletion rolls back if the authoritative shot keeps flying.
        if (args.OurFixtureId == SharedProjectileSystem.ProjectileFixture && args.OtherFixture.Hard &&
            ent.Comp.DeleteOnCollide && IsLocal(ent.Comp))
            QueueDel(ent);
    }
}
