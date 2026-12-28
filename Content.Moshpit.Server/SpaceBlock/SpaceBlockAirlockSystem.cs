using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Construction;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.RCD;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockAirlockSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AirlockComponent, AfterConstructionChangeEntityEvent>(OnBuilt);
        SubscribeLocalEvent<AirlockComponent, RCDObjectBuiltEvent>(OnRcdBuilt);
    }

    private void OnBuilt(Entity<AirlockComponent> door, ref AfterConstructionChangeEntityEvent args)
    {
        // Only finishing a frame assigns access. Removing security plating must not capture a door.
        if ((args.Graph, args.PreviousNode) is ("Airlock", "electronics" or "glassElectronics")
            or ("AirlockShuttle", "skeletonSilver" or "skeletonGlass"))
            Configure(door, args.User);
    }

    private void OnRcdBuilt(Entity<AirlockComponent> door, ref RCDObjectBuiltEvent args)
    {
        Configure(door, args.User);
    }

    private void Configure(EntityUid door, EntityUid? user)
    {
        if (!TryComp<SpaceBlockPlayerComponent>(user, out var player) ||
            SpaceBlockAccessSystem.TeamAccess(player) is not { } access ||
            !_access.GetMainAccessReader(door, out var reader))
            return;

        // Program the installed electronics once, including boards salvaged from an enemy door.
        _access.SetInitialAccesses(reader.Value, [[access]]);
        _power.SetLoad((door, null), 0);
        _power.SetNeedsPower(door, false);
    }
}
