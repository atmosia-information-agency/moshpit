using Content.Shared.Construction;
using Content.Shared.Construction.Conditions;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Prying.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.LongMarch;

[DataDefinition]
public sealed partial class MarchBarricadePlacement : IConstructionCondition
{
    public bool Condition(EntityUid user, EntityCoordinates location, Direction direction)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        return entities.TryGetComponent<LongMarchStatusComponent>(user, out var status) && !status.Waiting &&
               entities.System<MarchDefensePlacementSystem>().IsClear(location);
    }

    public ConstructionGuideEntry GenerateGuideEntry() => new() { Localization = "long-march-barricade-clear" };
}

public sealed partial class MarchDefensePlacementSystem : EntitySystem
{
    [Dependency] private AnchorableSystem _anchor = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    public bool IsClear(EntityCoordinates location, EntityUid? gate = null) => IsClear(location, gate, null);

    public bool IsClearForMachine(EntityCoordinates location, EntityUid machine) => IsClear(location, null, machine);

    // Construction, kit deployment and raising a gate all need the entire cell.
    private bool IsClear(EntityCoordinates location, EntityUid? gate, EntityUid? machine)
    {
        if (!_turf.TryGetTileRef(location, out var tile) || _turf.IsSpace(tile.Value) ||
            !_turf.GetContentTileDefinition(tile.Value).Sturdy ||
            gate == null && _anchor.AnyUnstackablesAnchoredAt(location))
            return false;

        foreach (var other in _lookup.GetLocalEntitiesIntersecting(tile.Value, flags: LookupFlags.Uncontained))
        {
            if (other == gate)
                continue;

            // Include open doors, lowered gates and prone occupants even without hard collision.
            if (HasComp<MarchBarricadeComponent>(other) || HasComp<DoorComponent>(other) ||
                HasComp<MobStateComponent>(other) || machine != null && HasComp<ActorComponent>(other))
                return false;

            if (!TryComp<PhysicsComponent>(other, out var body) || !body.CanCollide)
                continue;

            // The kit disables collision on its contents. Compare hard fixtures as if unpacked.
            if ((_physics.GetHardCollision(other).Layer & (int) CollisionGroup.MobMask) != 0 ||
                machine is { } packed && _physics.IsHardCollidable(packed, other))
                return false;
        }
        return true;
    }

    // Door prying must not start even if a caller bypasses ordinary interaction dispatch.
    [SubscribeLocalEvent]
    private void OnPry(Entity<MarchBarricadeComponent> piece, ref BeforePryEvent args) => args.Cancelled = true;
}
