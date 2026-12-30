using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private void EnforceBoundary(SpaceBlockRuleComponent match, SpaceBlockWreckField field)
    {
        // Move the entire grid first, including its passengers. A grid's origin may be far off deck.
        foreach (var grid in _map.GetAllGrids(_ticker.DefaultMap))
        {
            if (!TryComp<PhysicsComponent>(grid.Owner, out var physics) || physics.BodyType == BodyType.Static)
                continue;

            var center = Vector2.Transform(physics.LocalCenter, _transform.GetWorldMatrix(grid.Owner));
            ReturnInside(grid.Owner, physics, center - field.Armory, field.ArenaRadius);
        }

        var warningRadius = field.ArenaRadius - 12;
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || Gone(body))
                continue;

            var location = _transform.GetMapCoordinates(body);
            var delta = location.Position - field.Armory;
            var near = location.MapId == _ticker.DefaultMap && delta.LengthSquared() >= warningRadius * warningRadius;
            if (TryComp<SpaceBlockStatusComponent>(body, out var status) && status.NearBoundary != near)
            {
                status.NearBoundary = near;
                Dirty(body, status);
            }

            if (!near || delta.LengthSquared() < field.ArenaRadius * field.ArenaRadius)
                continue;

            // Move a vehicle, chair or locker with its occupant. Never detach a contained player.
            var carrier = body;
            var xform = Transform(carrier);
            while (xform.ParentUid != xform.GridUid && xform.ParentUid != xform.MapUid && xform.ParentUid.IsValid())
            {
                carrier = xform.ParentUid;
                xform = Transform(carrier);
            }
            if (!xform.Anchored && TryComp<PhysicsComponent>(carrier, out var physics) && physics.BodyType != BodyType.Static)
                ReturnInside(carrier, physics, delta, field.ArenaRadius);
        }
    }

    private void ReturnInside(EntityUid uid, PhysicsComponent physics, Vector2 delta, float radius)
    {
        if (delta.LengthSquared() < radius * radius)
            return;

        // Correct overshoot even under continuous thrust. Preserve tangential motion and faster returns.
        var distance = delta.Length();
        var outward = delta / distance;
        _transform.SetWorldPosition(uid, _transform.GetWorldPosition(uid) - outward * (distance - radius + 0.5f));
        var velocity = _physics.GetMapLinearVelocity(uid, physics);
        var correction = Vector2.Dot(velocity, outward) + 4f;
        if (correction > 0)
            _physics.SetLinearVelocity(uid, physics.LinearVelocity - correction * outward, body: physics);
    }
}
