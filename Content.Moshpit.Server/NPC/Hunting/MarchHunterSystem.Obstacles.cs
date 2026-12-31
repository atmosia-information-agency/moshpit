using System;
using System.Collections.Generic;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Prying.Components;
using Content.Shared.Prying.Systems;
using Content.Shared.Tools.Systems;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.Moshpit.Server.NPC.Hunting;

public sealed partial class MarchHunterSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedAirlockSystem _airlocks = default!;
    [Dependency] private WeldableSystem _weld = default!;
    [Dependency] private PryingSystem _prying = default!;
    [Dependency] private DamageableSystem _damage = default!;

    private readonly HashSet<EntityUid> _intersections = new();

    // Query the live physics grid, including loose barricades and changes since generation.
    private HashSet<EntityUid> Intersections(Entity<MapGridComponent> grid, Vector2i cell)
    {
        _intersections.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, cell, _intersections,
            flags: LookupFlags.Static | LookupFlags.Dynamic, gridComp: grid.Comp);
        return _intersections;
    }

    private EntityUid? Blocker(Entity<MapGridComponent> grid, Vector2i cell, (int Layer, int Mask) body, bool spawning = false)
    {
        foreach (var other in Intersections(grid, cell))
        {
            if ((spawning && HasComp<MobStateComponent>(other)) || Blocks(other, body))
                return other;
        }
        return null;
    }

    private bool Blocks(EntityUid uid, (int Layer, int Mask) body)
    {
        if (!TryComp<PhysicsComponent>(uid, out var physics) || !physics.CanCollide ||
            ((physics.CollisionLayer & body.Mask) | (physics.CollisionMask & body.Layer)) == 0)
            return false;
        var (layer, mask) = _physics.GetHardCollision(uid);
        return ((layer & body.Mask) | (mask & body.Layer)) != 0;
    }

    // DamageModifyEvent runs after the material's flat reduction, before global damage scaling.
    [SubscribeLocalEvent]
    private void OnBreach(EntityUid uid, DestructibleComponent component, DamageModifyEvent args)
    {
        if (TryComp<MarchHunterComponent>(args.Origin, out var hunter) && hunter.Striking == uid &&
            !HasComp<MobStateComponent>(uid))
            args.Damage = BreachDamage(args.Damage, hunter.MinimumBreachDamage);
    }

    private static DamageSpecifier BreachDamage(DamageSpecifier resisted, DamageSpecifier? minimum) =>
        minimum != null && resisted.GetTotal() < minimum.GetTotal() ? new DamageSpecifier(minimum) : resisted;

    /// <summary>One search slice shares a damage calculation across obstacles of the same material.</summary>
    private sealed class Traversal(MarchHunterSystem system, Entity<MapGridComponent> grid, (int Layer, int Mask) body)
    {
        private readonly Entity<MarchHunterComponent>? _hunter;
        private readonly PryingComponent? _pry;
        private readonly DamageSpecifier? _minimum;
        private DamageSpecifier? _hit;
        private float _rate;
        private bool _bypass;
        private readonly Dictionary<DamageModifierSet, float> _damageByMaterial = new();

        public Traversal(MarchHunterSystem system, Entity<MarchHunterComponent> hunter, Entity<MapGridComponent> grid)
            : this(system, grid, system._physics.GetHardCollision(hunter.Owner))
        {
            _hunter = hunter;
            _minimum = hunter.Comp.MinimumBreachDamage;
        }

        // Dispatch has no entity to query yet. Use the configured click attack; the live
        // hunter will apply its own event modifiers and check the obstacles again.
        public Traversal(MarchHunterSystem system, Entity<MapGridComponent> grid,
            MeleeWeaponComponent claws, PryingComponent? pry, MarchHunterComponent hunter)
            : this(system, grid, WaveBody)
        {
            _minimum = hunter.MinimumBreachDamage;
            _hit = claws.Damage * claws.ClickDamageModifier;
            _rate = claws.AttackRate;
            _bypass = claws.ResistanceBypass;
            _pry = pry;
        }

        public float Crowding(Vector2i cell)
        {
            var others = system._traffic.GetValueOrDefault((grid.Owner, cell));
            return (_hunter?.Comp.RouteCrowding ?? 0) * others * others;
        }

        public HuntCost Cost(Vector2i cell)
        {
            if (_hunter is { } live && live.Comp.Avoid == cell && live.Comp.AvoidUntil > system._timing.CurTime ||
                system._map.GetTileRef(grid, cell).Tile.IsEmpty)
                return new HuntCost(float.PositiveInfinity, 0, null);

            var goal = _hunter?.Comp.Search?.Goal == cell;
            var crowding = goal ? 0 : Crowding(cell);
            if (system.Blocker(grid, cell, body) is not { } obstacle)
                return new HuntCost(0, crowding, null);

            // Every approach pays the same final breach cost. Charging it here would make
            // A* search the whole neighborhood for a cheaper way into a closed locker.
            var cost = ObstacleCost(obstacle, crowding);
            if (goal && float.IsFinite(cost))
                cost = 0;
            return new HuntCost(cost, crowding, obstacle);
        }

        public float ObstacleCost(EntityUid obstacle, float crowding = 0)
        {
            if (system.TryComp<DoorComponent>(obstacle, out var door))
            {
                var time = _hunter is { } hunter
                    ? system.DoorTime(hunter.Owner, (obstacle, door))
                    : system.WaveDoorTime((obstacle, door), _pry);
                if (time != null)
                    return time.Value * (1 + crowding);
            }
            var solo = BreachTime(obstacle);
            if (_hunter is not { } live || !float.IsFinite(solo))
                return solo;

            // Helping divides the work. Overlapping the same path has a separate, increasing cost.
            var helpers = system._breaches.GetValueOrDefault(obstacle);
            return solo * (1 / (1 + live.Comp.BreachHelp * helpers) + crowding);
        }

        private float BreachTime(EntityUid obstacle)
        {
            if (!system.TryComp<DestructibleComponent>(obstacle, out var destructible) ||
                !system.TryComp<DamageableComponent>(obstacle, out var damageable))
                return float.PositiveInfinity;

            // Breakage alone can leave a solid machine behind. Only count actual destruction.
            var threshold = FixedPoint2.MaxValue;
            foreach (var stage in destructible.Thresholds)
            {
                if (stage.Triggered && stage.TriggersOnce || stage.Trigger is not DamageTrigger trigger)
                    continue;
                foreach (var behavior in stage.Behaviors)
                {
                    if (behavior is DoActsBehavior acts && acts.HasAct(ThresholdActs.Destruction))
                        threshold = FixedPoint2.Min(threshold, trigger.Damage);
                }
            }
            if (threshold == FixedPoint2.MaxValue)
                return float.PositiveInfinity;

            if (_hit == null)
            {
                if (_hunter is not { } hunter || !system.TryComp<MeleeWeaponComponent>(hunter, out var claws))
                    return float.PositiveInfinity;
                // Match SharedMeleeWeaponSystem.DoLightAttack, including its click modifier.
                var uid = hunter.Owner;
                _rate = system._melee.GetAttackRate(uid, uid, claws);
                _hit = system._melee.GetDamage(uid, uid, claws) * system._melee.GetHeavyDamageModifier(uid, uid, claws);
                _bypass = system._melee.GetResistanceBypass(uid, uid, claws);
            }
            float perHit;
            if (!_bypass && system._damage.GetDamageModifierSet((obstacle, damageable)) is { } material)
            {
                if (!_damageByMaterial.TryGetValue(material, out perHit))
                {
                    var resisted = DamageSpecifier.ApplyModifierSet(_hit, material);
                    perHit = system._damage.ApplyUniversalAllModifiers(BreachDamage(resisted, _minimum)).GetTotal().Float();
                    _damageByMaterial.Add(material, perHit);
                }
            }
            else
            {
                var hit = new DamageSpecifier(_hit);
                perHit = system._damage.ApplyUniversalAllModifiers(_bypass ? hit : BreachDamage(hit, _minimum)).GetTotal().Float();
            }

            var remaining = (threshold - system.StructuralDamage(obstacle, damageable)).Float();
            return perHit > 0 && _rate > 0 && remaining > 0
                ? MathF.Ceiling(remaining / perHit) / _rate
                : float.PositiveInfinity;
        }
    }

    // DamageTrigger uses this same total. Reading the cached value avoids copying a damage
    // dictionary for every wall examined by a search.
#pragma warning disable CS0618
    private FixedPoint2 StructuralDamage(EntityUid uid, DamageableComponent damageable) =>
        _damage.GetTotalDamage((uid, damageable));
#pragma warning restore CS0618

    private float? DoorTime(EntityUid user, Entity<DoorComponent> door)
    {
        if (_weld.IsWelded(door.Owner))
            return null;
        var time = (float) door.Comp.OpenTimeOne.TotalSeconds;
        if (door.Comp.State == DoorState.Opening ||
            (!TryComp<AirlockComponent>(door, out var airlock) || _airlocks.CanChangeState((door.Owner, airlock))) &&
            _doors.HasAccess(door.Owner, user, door.Comp))
            return time;
        if (!TryComp<PryingComponent>(user, out var tool) || !tool.Enabled || tool.SpeedModifier <= 0)
            return null;
        var check = new BeforePryEvent(user, tool.PryPowered, tool.Force, true);
        RaiseLocalEvent(door.Owner, ref check);
        if (check.Cancelled)
            return null;
        var pry = new GetPryTimeModifierEvent(user, false);
        RaiseLocalEvent(door.Owner, ref pry);
        return time + (float) pry.BaseTime.TotalSeconds * pry.PryTimeModifier / tool.SpeedModifier;
    }

    private bool IsClosed(EntityUid uid) => TryComp<DoorComponent>(uid, out var door) && door.State == DoorState.Closed;

    private bool ResolveObstacle(Entity<MarchHunterComponent> hunter, Entity<MapGridComponent> grid, HuntStep step)
    {
        var cell = step.Cell;
        if (_map.GetTileRef(grid, cell).Tile.IsEmpty)
        {
            ResetRoute(hunter.Comp);
            return true;
        }
        if (Blocker(grid, cell, _physics.GetHardCollision(hunter.Owner)) is not { } obstacle)
            return false;

        // A newly built barricade may have made another route faster.
        if (step.Obstacle != obstacle)
        {
            ResetRoute(hunter.Comp);
            return true;
        }
        if (TryComp<DoorComponent>(obstacle, out var door))
        {
            if (door.State != DoorState.Closed)
                return true;
            if (!_interaction.InRangeUnobstructed(hunter.Owner, obstacle))
                return false;
            if (_doors.TryOpen(obstacle, door, hunter.Owner, quiet: true))
                return true;
            if (_prying.TryPry(obstacle, hunter.Owner, out var id, hunter.Owner) && id != null)
            {
                hunter.Comp.Pry = id;
                hunter.Comp.PryDoor = obstacle;
                return true;
            }
        }
        if (!TryComp<MeleeWeaponComponent>(hunter, out var claws) || !HasComp<DestructibleComponent>(obstacle) ||
            !TryComp<DamageableComponent>(obstacle, out var damageable))
        {
            Avoid(hunter.Comp, cell);
            return true;
        }
        if (!_interaction.InRangeUnobstructed(hunter.Owner, obstacle, claws.Range))
            return false;
        if (claws.NextAttack > _timing.CurTime)
            return true;
        var before = StructuralDamage(obstacle, damageable);
        if (Strike(hunter, obstacle, claws) && !TerminatingOrDeleted(obstacle) &&
            !EntityManager.IsQueuedForDeletion(obstacle) && StructuralDamage(obstacle, damageable) <= before)
            Avoid(hunter.Comp, cell);
        return true;
    }

    private bool Strike(Entity<MarchHunterComponent> hunter, EntityUid target, MeleeWeaponComponent claws)
    {
        var uid = hunter.Owner;
        if (claws.NextAttack > _timing.CurTime || !TryComp<CombatModeComponent>(uid, out var mode))
            return false;
        var previous = mode.IsInCombatMode;
        _combat.SetInCombatMode(uid, true, mode);
        hunter.Comp.Striking = target;
        try
        {
            return _melee.AttemptLightAttack(uid, uid, claws, target);
        }
        finally
        {
            hunter.Comp.Striking = null;
            if (!previous)
                _combat.SetInCombatMode(uid, false, mode);
        }
    }
}
