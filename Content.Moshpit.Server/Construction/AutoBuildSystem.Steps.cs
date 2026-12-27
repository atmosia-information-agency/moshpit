using System;
using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Construction;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.Construction.Conditions;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.DoAfter;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Construction;

public sealed partial class AutoBuildSystem
{
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private AnchorableSystem _anchors = default!;
    [Dependency] private MachineFrameSystem _frames = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private TagSystem _tags = default!;

    // Snapshot one transition, never a path's worth of future inventory or mutable graph state.
    private sealed class Work(ConstructionGraphEdge edge, int index)
    {
        public readonly ConstructionGraphEdge Edge = edge;
        public readonly int Index = index;
        public readonly List<Input> Inputs = new();
        public EntityUid[]? Options;
        public TimeSpan Expires;
        public DoAfterId? Delay;
        public bool? Anchoring;
        public WirePanel? Panel;
        public EntityUid? Board;
        public EntityUid? Tool;
        public BuildLoan? Loan;
        public bool Ignited;
        public bool MachinePart;
        public bool Completed;
        public bool Committing;
    }

    private bool CanPlace(Job job)
    {
        var loc = job.Location;
        var recipe = job.Recipe!;
        if (!loc.IsValid(EntityManager) || _whitelist.IsWhitelistFail(recipe.EntityWhitelist, job.User))
            return false;
        var mapPos = _transform.ToMapCoordinates(loc);
        return _interaction.InRangeUnobstructed(job.User, mapPos,
                   predicate: _construction.GetPredicate(recipe.CanBuildInImpassable, mapPos)) &&
               recipe.Conditions.All(condition => condition.Condition(job.User, loc, job.Direction));
    }

    private bool InReach(Job job, EntityUid target) =>
        !_containers.IsEntityInContainer(target) && _interaction.InRangeUnobstructed(job.User, target);

    private ConstructionGraphEdge? NextEdge(EntityUid target, ConstructionComponent comp, string goal)
    {
        if (_construction.GetCurrentGraph(target, comp) is not { } graph ||
            !graph.TryPath(comp.Node, goal, out var path) || path.Length == 0)
            return null;
        var edge = graph.Edge(comp.Node, path[0].Name);
        // Removing the board is a self-loop, so shortest-path search never visits it.
        if (goal == comp.DeconstructionNode && HasComp<MachineFrameComponent>(target) &&
            edge?.Conditions.Any(c => c is ContainerEmpty { Container: MachineFrameComponent.BoardContainerName } &&
                                      !c.Condition(target, EntityManager)) == true &&
            graph.Edge(comp.Node, comp.Node) is { } release &&
            release.Conditions.Any(c => c is ContainerNotEmpty { Container: MachineFrameComponent.BoardContainerName }))
            edge = release;

        var started = _construction.GetCurrentEdge(target, comp);
        return started == null || started == edge ? edge : null;
    }

    private void Plan(Job job)
    {
        if (job.Target is not { } target)
        {
            var recipe = job.Recipe!;
            if (recipe.Type == ConstructionType.Item)
                job.Location = Transform(job.User).Coordinates;
            if (!CanPlace(job))
            {
                // A line may extend beyond the builder. Keep ghosts available to retry by hand.
                if (job.Ghost == null || job.WaitUntil <= _time.CurTime)
                    Stop(job, Loc.GetString("quick-build-location"));
                else
                {
                    if (!job.Announced)
                        Status(job);
                    job.WaitUntil ??= _time.CurTime + TimeSpan.FromSeconds(6);
                    job.NextCheck = _time.CurTime + TimeSpan.FromSeconds(0.1);
                    job.Budget++;
                }
                return;
            }
            job.NextCheck = TimeSpan.Zero;
            var graph = _protos.Index(recipe.Graph);
            if (!graph.TryPath(recipe.StartNode, job.Goal, out var path) || path.Length == 0 ||
                graph.Edge(recipe.StartNode, path[0].Name) is not { } first || first.Steps.Count == 0 ||
                first.Conditions.Count != 0 || path[0].Entity.GetId(null, job.User, new(EntityManager)) == null)
            {
                Stop(job, Loc.GetString("quick-build-manual"));
                return;
            }
            Prepare(job, new Work(first, 0), first.Steps);
            return;
        }

        if (!InReach(job, target) || !TryComp<ConstructionComponent>(target, out var comp))
        {
            Stop(job, Loc.GetString("quick-build-location"));
            return;
        }
        if (comp.Node == job.Goal)
        {
            Finish(job, target);
            return;
        }
        if (comp.TargetNode != job.Goal && !_construction.SetPathfindingTarget(target, job.Goal, comp) ||
            NextEdge(target, comp, job.Goal) is not { } edge ||
            comp.StepIndex >= edge.Steps.Count)
        {
            Stop(job, Loc.GetString("quick-build-manual"));
            return;
        }

        var work = new Work(edge, comp.StepIndex);
        foreach (var condition in edge.Conditions)
        {
            if (condition.Condition(target, EntityManager))
                continue;
            if (condition is EntityAnchored anchor && TryComp<AnchorableComponent>(target, out var anchorable))
            {
                work.Anchoring = anchor.Anchored;
                job.Step = work;
                StartTool(job, work, anchorable.Tool);
            }
            else if (condition is WirePanel panel && TryComp<WiresPanelComponent>(target, out var wires))
            {
                work.Panel = panel;
                job.Step = work;
                StartTool(job, work, wires.OpeningTool);
            }
            else if (condition is MachineFrameComplete && TryComp<MachineFrameComponent>(target, out var frame))
                PrepareMachinePart(job, work, frame);
            else
                Stop(job, Loc.GetString("quick-build-manual"));
            return;
        }
        Prepare(job, work, [edge.Steps[work.Index]]);
    }

    private void Prepare(Job job, Work work, IReadOnlyList<ConstructionGraphStep> steps)
    {
        job.Step = work;
        foreach (var step in steps)
        {
            switch (step)
            {
                case MaterialConstructionGraphStep material:
                    work.Inputs.Add(StackInput(material.MaterialPrototypeId, material.Amount, material.Store));
                    break;
                case ArbitraryInsertConstructionGraphStep part:
                    for (var i = 0; i < part.Amount; i++)
                        work.Inputs.Add(new Input(Loc.GetString(part.Name),
                            item => part.EntityValid(item, EntityManager, Factory), part.Store));
                    break;
                case ToolConstructionGraphStep tool when job.Target != null:
                    StartTool(job, work, tool.Tool);
                    return;
                default:
                    // Temperature, part assembly, etc. must still be driven by their own systems.
                    Stop(job, Loc.GetString("quick-build-manual"));
                    return;
            }
        }
        ResolveInputs(job, work);
    }

    private void PrepareMachinePart(Job job, Work work, MachineFrameComponent frame)
    {
        job.Step = work;
        work.MachinePart = true;
        if (!frame.HasBoard)
            work.Inputs.Add(new Input(Loc.GetString("quick-build-board"), HasComp<MachineBoardComponent>));
        else
        {
            work.Board = frame.BoardContainer.ContainedEntities[0];
            foreach (var (type, count) in frame.MaterialRequirements)
            {
                if (frame.MaterialProgress[type] < count)
                {
                    work.Inputs.Add(StackInput(type, count - frame.MaterialProgress[type], string.Empty));
                    break;
                }
            }
            foreach (var (type, info) in frame.ComponentRequirements)
            {
                if (work.Inputs.Count == 0 && frame.ComponentProgress[type] < info.Amount)
                {
                    var component = Factory.GetRegistration(type).Type;
                    work.Inputs.Add(new Input(_construction.GetExamineName(info), item => HasComp(item, component)));
                }
            }
            foreach (var (tag, info) in frame.TagRequirements)
            {
                if (work.Inputs.Count == 0 && frame.TagProgress[tag] < info.Amount)
                    work.Inputs.Add(new Input(_construction.GetExamineName(info), item => _tags.HasTag(item, tag)));
            }
        }
        if (work.Inputs.Count == 0)
            Stop(job, Loc.GetString("quick-build-manual"));
        else
            ResolveInputs(job, work);
    }

    private void StartTool(Job job, Work step, ProtoId<ToolQualityPrototype> type)
    {
        var lowFuel = false;
        foreach (var item in _inventory.Items(job.User))
        {
            if (!TryComp<ToolComponent>(item, out var tool) || !_tools.HasQuality(item, type, tool))
                continue;
            var ignite = false;
            if (TryComp<WelderComponent>(item, out var welder))
            {
                ignite = !_toggle.IsActivated(item);
                var fuel = _tools.GetWelderFuelAndCapacity(item, welder).fuel;
                if (ignite)
                    fuel -= welder.FuelLitCost;
                if (fuel <= 0 || step.Edge.Steps[step.Index] is ToolConstructionGraphStep weld && fuel < weld.Fuel)
                {
                    lowFuel = true;
                    continue;
                }
            }
            if (!_inventory.TryEquip(job.User, item, out step.Loan))
            {
                Stop(job, Loc.GetString("quick-build-hands"));
                return;
            }
            step.Tool = item;
            var target = job.Target!.Value;
            if (_actions.CanUseHeldEntity(job.User, item))
            {
                if (ignite)
                {
                    if (!_toggle.TryActivate(item, job.User, predicted: false))
                    {
                        Stop(job, Loc.GetString("quick-build-tool-failed", ("tool", Name(item))));
                        return;
                    }
                    step.Ignited = true;
                }
                if (step.Anchoring != null)
                    step.Delay = _anchors.TryToggleAnchor(target, job.User, item);
                else if (step.Panel != null && TryComp<WiresPanelComponent>(target, out var wires))
                {
                    if (!_wires.TryStartPanelToggle((target, wires), job.User, item, out step.Delay))
                        step.Delay = null;
                }
                else if (step.Edge.Steps[step.Index] is ToolConstructionGraphStep action)
                {
                    if (!_tools.UseTool(item, job.User, target, TimeSpan.FromSeconds(action.DoAfter),
                            [action.Tool], new BuildStepEvent(), out step.Delay, action.Fuel, tool))
                        step.Delay = null;
                }
            }
            if (step.Delay == null)
                Stop(job, Loc.GetString("quick-build-tool-failed", ("tool", Name(item))));
            return;
        }
        Stop(job, lowFuel ? Loc.GetString("quick-build-welder-fuel") :
            Loc.GetString("quick-build-missing", ("item", Loc.GetString(_protos.Index(type).ToolName))));
    }

    private void ReleaseTool(Job job, Work step)
    {
        // Only undo our own ignition. Never stow a lit welder or toggle another player's tool.
        if (step.Ignited && step.Tool is { } tool && !TerminatingOrDeleted(tool) &&
            (_hands.IsHolding(job.User, tool) || !_containers.IsEntityInContainer(tool)))
        {
            step.Ignited = false;
            if (!_toggle.TryDeactivate(tool, null, predicted: false))
                return;
        }
        _inventory.Return(step.Loan);
        step.Loan = null;
    }

    private void OnStep(BuildStepEvent ev)
    {
        if (_jobs.TryGetValue(ev.User, out var job) && job.Step is { } step &&
            (step.Delay == null || ev.DoAfter.Index == step.Delay.Value.Index))
            step.Completed = !ev.Cancelled;
    }

    private void UpdateStep(Job job, Work step)
    {
        if (step.Tool is { } tool && !_hands.IsHolding(job.User, tool) ||
            job.Target is { } target && !InReach(job, target))
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        if (step.Options != null)
        {
            if (step.Expires <= _time.CurTime)
                Stop(job);
            return;
        }
        if (_delays.IsRunning(step.Delay))
        {
            if (!job.Announced)
                Status(job);
            return;
        }
        if (step.Anchoring != null || step.Panel != null)
        {
            var uid = job.Target!.Value;
            if (step.Panel != null ? !step.Panel.Condition(uid, EntityManager) : Transform(uid).Anchored != step.Anchoring)
                Stop(job, Loc.GetString("quick-build-interrupted"));
            else
            {
                ReleaseTool(job, step);
                job.Step = null;
            }
            return;
        }
        if (!step.Completed)
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        Commit(job, step);
    }
}
