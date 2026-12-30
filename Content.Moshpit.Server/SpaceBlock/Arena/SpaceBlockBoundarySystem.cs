using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockBoundaryComponent : Component
{
    [DataField(required: true)] public TimeSpan CheckInterval;
    [DataField(required: true)] public float WarningDistance;
    [DataField(required: true)] public float ReturnInset;
    [DataField(required: true)] public float ReturnSpeed;

    public Vector2 Center;
    public float Radius;
    public TimeSpan NextCheck;
}

public sealed partial class SpaceBlockBoundarySystem : GameRuleSystem<SpaceBlockBoundaryComponent>
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(SpaceBlockRuleSystem));
        SubscribeLocalEvent<SpaceBlockBoundaryComponent, SpaceBlockArenaReadyEvent>(OnArenaReady);
    }

    private void OnArenaReady(Entity<SpaceBlockBoundaryComponent> boundary, ref SpaceBlockArenaReadyEvent args)
    {
        boundary.Comp.Center = args.Center;
        boundary.Comp.Radius = args.Radius;
    }

    protected override void ActiveTick(EntityUid uid, SpaceBlockBoundaryComponent boundary, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || Timing.CurTime < boundary.NextCheck)
            return;

        var match = Comp<SpaceBlockRuleComponent>(uid);
        if (match.Result != null)
            return;

        boundary.NextCheck = Timing.CurTime + boundary.CheckInterval;
        // Move the entire grid first, including its passengers. A grid's origin may be far off deck.
        foreach (var grid in _map.GetAllGrids(_ticker.DefaultMap))
        {
            if (!TryComp<PhysicsComponent>(grid.Owner, out var physics) || physics.BodyType == BodyType.Static)
                continue;

            var center = Vector2.Transform(physics.LocalCenter, _transform.GetWorldMatrix(grid.Owner));
            ReturnInside(grid.Owner, physics, center - boundary.Center, boundary);
        }

        var warningRadius = Math.Max(0, boundary.Radius - boundary.WarningDistance);
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || TerminatingOrDeleted(body) || EntityManager.IsQueuedForDeletion(body))
                continue;

            var location = _transform.GetMapCoordinates(body);
            var delta = location.Position - boundary.Center;
            var near = location.MapId == _ticker.DefaultMap && delta.LengthSquared() >= warningRadius * warningRadius;
            if (TryComp<SpaceBlockStatusComponent>(body, out var status) && status.NearBoundary != near)
            {
                status.NearBoundary = near;
                Dirty(body, status);
            }

            if (!near || delta.LengthSquared() < boundary.Radius * boundary.Radius)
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
                ReturnInside(carrier, physics, delta, boundary);
        }
    }

    private void ReturnInside(EntityUid uid, PhysicsComponent physics, Vector2 delta, SpaceBlockBoundaryComponent boundary)
    {
        if (delta.LengthSquared() < boundary.Radius * boundary.Radius)
            return;

        // Correct overshoot even under continuous thrust. Preserve tangential motion and faster returns.
        var distance = delta.Length();
        var outward = delta / distance;
        var overshoot = distance - boundary.Radius + boundary.ReturnInset;
        _transform.SetWorldPosition(uid, _transform.GetWorldPosition(uid) - outward * overshoot);
        var velocity = _physics.GetMapLinearVelocity(uid, physics);
        var correction = Vector2.Dot(velocity, outward) + boundary.ReturnSpeed;
        if (correction > 0)
            _physics.SetLinearVelocity(uid, physics.LinearVelocity - correction * outward, body: physics);
    }
}
