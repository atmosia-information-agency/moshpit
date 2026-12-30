using Content.Server.Construction.Conditions;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Tools;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Construction;

internal sealed record BuildInsertion(IGraphCondition Condition, AutoBuildComponent.Input Input, EntityUid? Installed);

/// <summary>Ask the target for one tool action or part insertion. Do not start work here.</summary>
[ByRefEvent]
internal record struct GetBuildPrerequisiteEvent(IGraphCondition Condition)
{
    public ProtoId<ToolQualityPrototype>? Quality;
    public BuildInsertion? Insertion;
}

[ByRefEvent]
internal record struct InsertBuildPartEvent(BuildInsertion Plan, EntityUid User, BuildStacks? Stacks, bool Inserted = false);

[ByRefEvent]
internal record struct GetBuildPartChoiceEvent(AutoBuildComponent.PartChoice Choice, bool Confirm = false);

/// <summary>Start the ordinary interaction with the equipped tool and return its cancellable action ID.</summary>
[ByRefEvent]
internal record struct StartBuildPrerequisiteEvent(IGraphCondition Condition, EntityUid User, EntityUid Tool, DoAfterId? Delay = null);

public sealed partial class AutoBuildPrerequisiteSystem : EntitySystem
{
    [Dependency] private AnchorableSystem _anchors = default!;
    [Dependency] private SharedWiresSystem _wires = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AnchorableComponent, GetBuildPrerequisiteEvent>(OnGetAnchorTool);
        SubscribeLocalEvent<AnchorableComponent, StartBuildPrerequisiteEvent>(OnStartAnchor);
        SubscribeLocalEvent<WiresPanelComponent, GetBuildPrerequisiteEvent>(OnGetPanelTool);
        SubscribeLocalEvent<WiresPanelComponent, StartBuildPrerequisiteEvent>(OnStartPanel);
    }

    private void OnGetAnchorTool(Entity<AnchorableComponent> target, ref GetBuildPrerequisiteEvent args)
    {
        if (args.Condition is EntityAnchored)
            args.Quality = target.Comp.Tool;
    }

    private void OnStartAnchor(Entity<AnchorableComponent> target, ref StartBuildPrerequisiteEvent args)
    {
        if (args.Condition is EntityAnchored)
            args.Delay = _anchors.TryToggleAnchor(target, args.User, args.Tool, target.Comp);
    }

    private void OnGetPanelTool(Entity<WiresPanelComponent> target, ref GetBuildPrerequisiteEvent args)
    {
        if (args.Condition is WirePanel)
            args.Quality = target.Comp.OpeningTool;
    }

    private void OnStartPanel(Entity<WiresPanelComponent> target, ref StartBuildPrerequisiteEvent args)
    {
        if (args.Condition is WirePanel && _wires.TryStartPanelToggle(target, args.User, args.Tool, out var delay))
            args.Delay = delay;
    }
}
