using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Suicide;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockExposureSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SuicideSystem _lethalDamage = default!;
    private static readonly ProtoId<DamageTypePrototype> Exposure = "Cold";
    private const float LethalDistance = 18;

    // Resolve before the rule tests death, respawns and win conditions for this life.
    public void Apply(EntityUid body)
    {
        var player = Comp<SpaceBlockExposureComponent>(body);
        var position = _transform.GetMapCoordinates(body);
        // Test the actual tile, including lattice. A moving grid can have holes inside its bounds.
        if (_map.TryFindGridAt(position, out _, out _))
        {
            if (player.OpenOrigin == null)
                return;

            player.OpenOrigin = null;
            player.FurthestDisplacement = 0;
            player.OpenMeters = 0;
            Dirty(body, player);
            return;
        }

        player.OpenOrigin ??= position.Position;
        var distance = Vector2.Distance(player.OpenOrigin.Value, position.Position);
        var metres = (int) distance;
        if (metres != player.OpenMeters)
        {
            player.OpenMeters = metres;
            Dirty(body, player);
        }

        // Only charge for new displacement. Returning or circling within the same radius is safe.
        var previous = player.FurthestDisplacement;
        player.FurthestDisplacement = Math.Max(distance, previous);
        var damage = ExposureDamage(player.FurthestDisplacement) - ExposureDamage(previous);
        if (damage > 0)
            _damage.TryChangeDamage(body, new DamageSpecifier(ProtoMan.Index(Exposure), damage), ignoreResistances: true);

        // A drifting body must never provide a camera through crit. The normal death handler
        // transfers the mind off the body this tick, including after a hit from another player.
        if (_mobs.IsCritical(body) || distance >= LethalDistance && !_mobs.IsDead(body))
            _lethalDamage.ApplyLethalDamage((body, Comp<DamageableComponent>(body)), Exposure);
    }

    private static FixedPoint2 ExposureDamage(float distance)
    {
        const float safe = SpaceBlockExposureComponent.SafeDistance;
        var fraction = Math.Clamp((distance - safe) / (LethalDistance - safe), 0, 1);
        return FixedPoint2.New(100 * fraction * fraction);
    }
}
