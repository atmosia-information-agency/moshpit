using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Construction.Prototypes;
using Content.Server.Construction;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.RCD;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>Program finished doors with the builder's access. Later upgrades preserve the board.</summary>
[RegisterComponent]
public sealed partial class ProgramBuiltAirlocksComponent : Component
{
    [DataField(required: true)] public Dictionary<ProtoId<ConstructionGraphPrototype>, HashSet<string>> FinishingNodes = new();
    [DataField] public bool SelfPowered;
}

public sealed partial class SpaceBlockAirlockSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    [SubscribeLocalEvent]
    private void OnInit(Entity<ProgramBuiltAirlocksComponent> builder, ref ComponentInit args)
    {
        foreach (var (graph, nodes) in builder.Comp.FinishingNodes)
        {
            var definition = ProtoMan.Index(graph);
            foreach (var node in nodes)
            {
                if (!definition.Nodes.ContainsKey(node))
                    throw new InvalidOperationException($"{ToPrettyString(builder)} programs airlocks from missing node {graph}.{node}.");
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnBuilt(Entity<AirlockComponent> door, ref AfterConstructionChangeEntityEvent args)
    {
        // Only finishing a frame assigns access. Removing security plating must not capture a door.
        if (args.PreviousNode != null && TryComp<ProgramBuiltAirlocksComponent>(args.User, out var builder) &&
            builder.FinishingNodes.TryGetValue(args.Graph, out var nodes) && nodes.Contains(args.PreviousNode))
            Configure(door, args.User, builder);
    }

    [SubscribeLocalEvent]
    private void OnRcdBuilt(Entity<AirlockComponent> door, ref RCDObjectBuiltEvent args)
    {
        if (TryComp<ProgramBuiltAirlocksComponent>(args.User, out var builder))
            Configure(door, args.User, builder);
    }

    private void Configure(EntityUid door, EntityUid? user, ProgramBuiltAirlocksComponent builder)
    {
        if (builder.SelfPowered)
        {
            _power.SetLoad((door, null), 0);
            _power.SetNeedsPower(door, false);
        }

        if (!TryComp<SpaceBlockPlayerComponent>(user, out var player) ||
            SpaceBlockAccessSystem.TeamAccess(player) is not { } access ||
            !_access.GetMainAccessReader(door, out var reader))
            return;

        // Program the installed electronics once, including boards salvaged from an enemy door.
        _access.SetInitialAccesses(reader.Value, [[access]]);
    }
}
