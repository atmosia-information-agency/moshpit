using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.Players;

[RegisterComponent]
public sealed partial class VacuumSurvivalComponent : Component;

[RegisterComponent]
public sealed partial class ColdSurvivalComponent : Component;

[RegisterComponent]
public sealed partial class NoHungerComponent : Component;

[RegisterComponent]
public sealed partial class SpawnSprintSpeedComponent : Component
{
    [DataField(required: true)] public float Speed;
}

/// <summary>One-time changes for a fresh body. Removing a marker does not rebuild its physiology.</summary>
public sealed partial class ArenaSurvivalSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VacuumSurvivalComponent, MapInitEvent>(OnVacuum);
        SubscribeLocalEvent<ColdSurvivalComponent, MapInitEvent>(OnCold);
        SubscribeLocalEvent<NoHungerComponent, MapInitEvent>(OnHunger);
        SubscribeLocalEvent<SpawnSprintSpeedComponent, MapInitEvent>(OnSpeed);
    }

    private void OnVacuum(Entity<VacuumSurvivalComponent> body, ref MapInitEvent args)
    {
        RemComp<RespiratorComponent>(body);
        RemComp<BarotraumaComponent>(body);
    }

    private void OnCold(Entity<ColdSurvivalComponent> body, ref MapInitEvent args)
    {
        RemComp<TemperatureSpeedComponent>(body);
        if (TryComp<TemperatureDamageComponent>(body, out var temperature))
            temperature.ColdDamageThreshold = 0;
    }

    private void OnHunger(Entity<NoHungerComponent> body, ref MapInitEvent args) => RemComp<SatiationComponent>(body);

    private void OnSpeed(Entity<SpawnSprintSpeedComponent> body, ref MapInitEvent args)
    {
        if (TryComp<MovementSpeedModifierComponent>(body, out var speed))
            _movementSpeed.ChangeBaseSpeed(body, speed.BaseWalkSpeed, body.Comp.Speed, speed.Acceleration, speed);
    }
}
