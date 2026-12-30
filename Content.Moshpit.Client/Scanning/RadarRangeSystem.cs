using Content.Client.Power.Components;
using Content.Client.Shuttles.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.PowerCell.Components;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Client.Scanning;

public sealed partial class RadarRangeSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GhostComponent, GetRadarRangeEvent>(OnGhost);
        SubscribeLocalEvent<ApcPowerReceiverComponent, GetRadarRangeEvent>(OnConsole);
        SubscribeLocalEvent<PowerCellDrawComponent, GetRadarRangeEvent>(OnHandheld);
    }

    private void OnGhost(Entity<GhostComponent> viewer, ref GetRadarRangeEvent args)
    {
        if (args.IsViewer)
            args.Radius = null;
    }

    private void OnConsole(Entity<ApcPowerReceiverComponent> scanner, ref GetRadarRangeEvent args)
    {
        if (!args.IsViewer && args.Limit.UnlimitedPoweredConsoles && scanner.Comp.Powered && Transform(scanner).Anchored)
            args.Radius = null;
    }

    private void OnHandheld(Entity<PowerCellDrawComponent> scanner, ref GetRadarRangeEvent args)
    {
        if (!args.IsViewer && args.Radius != null && args.Limit.HandheldRange is { } range)
            args.Radius = range;
    }
}
