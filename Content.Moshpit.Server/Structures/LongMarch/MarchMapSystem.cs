using Content.Moshpit.Shared.Structures;
using Content.Shared.Pinpointer;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Content.Moshpit.Server.Structures.LongMarch;

[RegisterComponent, UnsavedComponent, Access(typeof(MarchMapSystem))]
public sealed partial class MarchDrawingComponent : Component
{
    public MarchSurvey? Survey;
}

/// <summary>Draw charts only for readers. A carried map always uses its original grid and tile.</summary>
public sealed partial class MarchMapSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    [SubscribeLocalEvent]
    private void OnOpen(Entity<MarchMapComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(StationMapUiKey.Key) || _ui.TryGetUiState<MarchMapState>(ent.Owner, args.UiKey, out _))
            return;
        EnsureComp<MarchDrawingComponent>(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<MarchMapComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // The drawing keeps the original building alive and drops out of the update query
        // with its map component. Neither it nor a finished chart can outlive that origin.
        RemCompDeferred<MarchDrawingComponent>(ent);
        _ui.CloseUi(ent.Owner, StationMapUiKey.Key);
        _ui.SetUiState(ent.Owner, StationMapUiKey.Key, null);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var start = Stopwatch.GetTimestamp();
        var active = AllEntityQuery<MarchDrawingComponent, MarchMapComponent>();
        while (active.MoveNext(out var uid, out var drawing, out var map))
        {
            if (!_ui.IsUiOpen(uid, StationMapUiKey.Key) ||
                !TryComp(map.Grid, out InfiniteBuildingComponent? building) || building.March?.Maps is not { } settings)
            {
                RemCompDeferred<MarchDrawingComponent>(uid);
                continue;
            }

            drawing.Survey ??= building.March.Survey(map.Origin);
            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 3)
            {
                if (drawing.Survey.Advance(256) is not { } cells)
                    continue;
                _ui.SetUiState(uid, StationMapUiKey.Key, new MarchMapState(GetNetEntity(map.Grid), map.Origin,
                    settings.Radius, settings.SurveyRadius, cells));
                RemCompDeferred<MarchDrawingComponent>(uid);
                break;
            }
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 3)
                return;
        }
    }
}
