using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Construction;
using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.Moshpit.Server.Construction.AutoBuildComponent;

namespace Content.Moshpit.Server.Construction;

public sealed partial class AutoBuildSystem
{
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private PartAssemblySystem _assembly = default!;

    private bool InReach(Job job, EntityUid target) =>
        !_containers.IsEntityInContainer(target) && _interaction.InRangeUnobstructed(job.User, target);

    private void Plan(Job job)
    {
        if (job.Target is not { } target)
        {
            var recipe = job.Recipe!;
            if (recipe.Type == ConstructionType.Item)
                job.Location = Transform(job.User).Coordinates;
            if (!_construction.CanPlaceConstruction(job.User, recipe, job.Location, job.Direction))
            {
                // A line may extend beyond the builder. Keep ghosts available to retry by hand.
                if (job.Ghost == null || job.WaitUntil <= _time.CurTime)
                    Stop(job, Loc.GetString("quick-build-location"));
                else
                {
                    if (!job.Announced)
                        Status(job);
                    job.WaitUntil ??= _time.CurTime + TimeSpan.FromSeconds(Math.Max(0, _config.GetCVar(AutoBuildCVars.PlacementWait)));
                    job.NextCheck = _time.CurTime + TimeSpan.FromSeconds(0.1);
                    job.Budget++;
                }
                return;
            }
            job.NextCheck = TimeSpan.Zero;
            if (!_protos.Resolve(recipe.Graph, out var graph) || _construction.GetInitialEdge(recipe, graph) is not { } first ||
                graph.Nodes[first.Target].Entity.GetId(null, job.User, new(EntityManager)) == null)
            {
                StopForManualWork(job);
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
        if (ResumeGoal(target, comp) != job.Goal && comp.DeconstructionNode != job.Goal ||
            _construction.GetNextEdge((target, comp), job.Goal) is not { } edge ||
            comp.StepIndex >= edge.Steps.Count)
        {
            StopForManualWork(job);
            return;
        }

        var work = new Work(edge, comp.StepIndex) { TargetNode = comp.TargetNode };
        foreach (var condition in edge.Conditions)
        {
            if (condition.Condition(target, EntityManager))
                continue;
            var ev = new GetBuildPrerequisiteEvent(condition);
            RaiseLocalEvent(target, ref ev);
            if (ev.Insertion is { } insertion)
            {
                job.Step = work;
                work.Insertion = insertion;
                work.Inputs.Add(insertion.Input);
                ResolveInputs(job, work);
                return;
            }
            if (ev.Quality is not { } quality)
            {
                StopForManualWork(job);
                return;
            }
            work.Prerequisite = condition;
            job.Step = work;
            StartTool(job, work, quality);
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
                    work.Inputs.Add(_inventory.StackInput(material.MaterialPrototypeId, material.Amount, material.Store));
                    break;
                case ArbitraryInsertConstructionGraphStep part:
                    for (var i = 0; i < part.Amount; i++)
                        work.Inputs.Add(new Input(Loc.GetString(part.Name),
                            item => part.EntityValid(item, EntityManager, Factory), part.Store));
                    break;
                case PartAssemblyConstructionGraphStep assembly when job.Target is { } target:
                    Assemble(job, target, assembly);
                    return;
                case ToolConstructionGraphStep tool when job.Target != null:
                    StartTool(job, work, tool.Tool);
                    return;
                default:
                    // Temperature changes still need manual work.
                    StopForManualWork(job);
                    return;
            }
        }
        ResolveInputs(job, work);
    }

    private void Assemble(Job job, EntityUid target, PartAssemblyConstructionGraphStep step)
    {
        if (!TryComp<PartAssemblyComponent>(target, out var assembly) ||
            assembly.CurrentAssembly is { } current && current != step.AssemblyId)
        {
            StopForManualWork(job);
            return;
        }

        // Limbs can go in any order. The normal insertion event advances the graph on the
        // last part, so re-read progress next tick instead of also calling CompleteStep.
        foreach (var item in _inventory.Items(job.User, target))
        {
            if (!_assembly.IsPartValid(target, item, step.AssemblyId, assembly))
                continue;
            if (!_assembly.TryInsertPart(item, target, assembly))
                Stop(job, Loc.GetString("quick-build-interrupted"));
            else
                job.Step = null;
            return;
        }
        Stop(job, Loc.GetString(step.GuideString));
    }

    private void StartTool(Job job, Work step, ProtoId<ToolQualityPrototype> type)
    {
        var lowFuel = false;
        foreach (var item in _inventory.Items(job.User, job.Target, HasComp<ToolComponent>))
        {
            if (!TryComp<ToolComponent>(item, out var tool) || !_tools.HasQuality(item, type, tool))
                continue;
            var ignite = false;
            if (TryComp<WelderComponent>(item, out var welder))
            {
                var fuel = step.Edge.Steps[step.Index] is ToolConstructionGraphStep weld ? weld.Fuel : 0f;
                if (!_tools.HasFuelForWeld((item, welder), fuel, out ignite))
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
                if (step.Prerequisite is { } prerequisite)
                {
                    var ev = new StartBuildPrerequisiteEvent(prerequisite, job.User, item);
                    RaiseLocalEvent(target, ref ev);
                    step.Delay = ev.Delay;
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
        if (Current(ev.User)?.Step is { } step &&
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
        if (step.Prerequisite is { } prerequisite)
        {
            // A prerequisite changes the target, not the graph. Replan only after it actually succeeded.
            if (!prerequisite.Condition(job.Target!.Value, EntityManager))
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
