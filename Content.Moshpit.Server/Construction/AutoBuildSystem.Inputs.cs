using System;
using System.Linq;
using Content.Moshpit.Shared.Construction;
using Content.Server.Administration.Logs;
using Content.Server.Construction.Components;
using Content.Server.Stack;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.Moshpit.Server.Construction.AutoBuildComponent;

namespace Content.Moshpit.Server.Construction;

public sealed partial class AutoBuildSystem
{
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private IAdminLogManager _log = default!;

    private GetBuildPartChoiceEvent ChoiceFor(EntityUid item)
    {
        var ev = new GetBuildPartChoiceEvent(new PartChoice(item));
        RaiseLocalEvent(item, ref ev);
        return ev;
    }

    private void ResolveInputs(Job job, Work work)
    {
        foreach (var input in work.Inputs)
        {
            if (input.Item != null)
                continue;
            if (input.Material is { } type)
            {
                var needed = work.Inputs.Where(i => i.Material == type).Sum(i => i.Count);
                if (_inventory.FindStacks(job.User, type, needed, job.Target) is not { } stacks)
                {
                    Stop(job, Loc.GetString("quick-build-missing", ("item", input.Name)));
                    return;
                }
                work.Stacks.Add(type, stacks);
                foreach (var same in work.Inputs.Where(i => i.Material == type))
                    same.Item = stacks.Target;
                continue;
            }
            var options = _inventory.Items(job.User, job.Target, input.Matches)
                .Where(item => work.Inputs.All(i => i.Item != item) && work.Stacks.Values.All(s => !s.Items.Contains(item)))
                .ToArray();
            if (options.Length == 0)
            {
                Stop(job, Loc.GetString("quick-build-missing", ("item", input.Name)));
                return;
            }
            if (options.Length == 1 && !ChoiceFor(options[0]).Confirm)
            {
                input.Item = options[0];
                continue;
            }
            // The first copy supplies the icon. Keep the original group so a moved board can
            // be replaced by another offered copy without accepting a new item from the client.
            work.Options = options.GroupBy(item => ChoiceFor(item).Choice).ToDictionary(group => GetNetEntity(group.First()));
            var displayed = work.Options.Values.Select(group => group.First()).ToArray();
            work.Expires = _time.CurTime + TimeSpan.FromSeconds(Math.Max(0, _config.GetCVar(AutoBuildCVars.ChoiceTimeout)));
            job.Token = Guid.NewGuid();
            Status(job);
            RaiseNetworkEvent(new BuildChoiceEvent(job.Token, displayed.Select(item => GetNetEntity(item)).ToArray(),
                displayed.Select(item => Name(item)).ToArray(),
                displayed.Select(item => MetaData(item).EntityPrototype?.ID ?? string.Empty).ToArray()), job.Session.Channel);
            return;
        }
        var seconds = work.Insertion != null ? 0f : job.Target == null
            ? work.Edge.Steps.Sum(step => step.DoAfter) : work.Edge.Steps[work.Index].DoAfter;
        if (seconds == 0)
        {
            work.Completed = true;
            return;
        }
        var args = new DoAfterArgs(EntityManager, job.User, seconds, new BuildStepEvent(), null, job.Target)
        {
            Broadcast = true, BreakOnDamage = true, BreakOnMove = true, NeedHand = false,
        };
        if (!_delays.TryStartDoAfter(args, out work.Delay))
            Stop(job, Loc.GetString("quick-build-interrupted"));
    }

    private void OnSelection(BuildSelectionEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || Current(user) is not { } job ||
            job.Token != ev.Token || job.Step is not { Options: { } options } work)
            return;
        if (ev.Item == null)
        {
            Stop(job);
            return;
        }
        var input = work.Inputs.First(i => i.Item == null);
        if (options.TryGetValue(ev.Item.Value, out var group))
        {
            foreach (var item in group)
            {
                if (!_inventory.CanSource(user, item) || !input.Matches(item) || ChoiceFor(item).Choice != group.Key)
                    continue;
                work.Options = null;
                input.Item = item;
                ResolveInputs(job, work);
                return;
            }
        }
        Stop(job, Loc.GetString("quick-build-interrupted"));
    }

    private void Commit(Job job, Work work)
    {
        // Recheck every source after the delay or picker, before moving any loose stock.
        foreach (var input in work.Inputs)
        {
            if (input.Material is { } type
                ? !_inventory.Available(job.User, work.Stacks[type])
                : input.Item is not { } item || !_inventory.CanSource(job.User, item) || !input.Matches(item))
            {
                Stop(job, Loc.GetString("quick-build-missing", ("item", input.Name)));
                return;
            }
        }

        work.Committing = true;
        if (job.Target is not { } target)
        {
            Create(job, work);
            return;
        }
        if (!TryComp<ConstructionComponent>(target, out var comp) || comp.StepIndex != work.Index ||
            comp.TargetNode != work.TargetNode || _construction.GetNextEdge((target, comp), job.Goal) != work.Edge)
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        if (work.Insertion is { } insertion)
        {
            var stacks = insertion.Input.Material is { } material ? work.Stacks[material] : null;
            var ev = new InsertBuildPartEvent(insertion, job.User, stacks);
            RaiseLocalEvent(target, ref ev);
            if (!ev.Inserted)
                Stop(job, Loc.GetString("quick-build-interrupted"));
            else
                job.Step = null;
            return;
        }
        // Planning a dismantle must not erase the existing resume goal if we lack a tool or cancel.
        if (!_construction.CheckConditions(target, work.Edge.Conditions) ||
            comp.TargetNode != job.Goal && !_construction.SetPathfindingTarget(target, job.Goal, comp) ||
            !Consume(job, work, (target, comp)))
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        RemComp<InterruptedBuildComponent>(target);
        ReleaseTool(job, work);
        _construction.CompleteStep((target, comp), job.User, work.Edge, dropSalvage: job.Goal == comp.DeconstructionNode);
        job.Step = null;
        if (work.Edge.Target == job.Goal && work.Index == work.Edge.Steps.Count - 1)
            Finish(job, job.Target.Value);
    }

    private void Create(Job job, Work work)
    {
        var recipe = job.Recipe!;
        if (!_construction.CanPlaceConstruction(job.User, recipe, job.Location, job.Direction) ||
            !_protos.Resolve(recipe.Graph, out var graph) || _construction.GetInitialEdge(recipe, graph) != work.Edge ||
            graph.Nodes[work.Edge.Target].Entity.GetId(null, job.User, new(EntityManager)) is not { } prototype ||
            !_protos.HasIndex<EntityPrototype>(prototype))
        {
            Stop(job, Loc.GetString("quick-build-location"));
            return;
        }
        var uid = SpawnAttachedTo(prototype, job.Location, rotation: job.Direction.ToAngle());
        if (!TryComp<ConstructionComponent>(uid, out var comp) ||
            work.Edge.Target != job.Goal && !_construction.SetPathfindingTarget(uid, job.Goal, comp) ||
            !Consume(job, work, (uid, comp)))
        {
            QueueDel(uid);
            StopForManualWork(job);
            return;
        }
        job.Target = uid;
        if (job.Ghost is { } ghost)
        {
            RaiseNetworkEvent(new AckStructureConstructionMessage(ghost, GetNetEntity(uid)), job.Session.Channel);
            // The structure now exists even if a later step needs more tools or materials.
            RaiseNetworkEvent(new RecipeBuiltEvent(recipe.ID), job.Session.Channel);
            job.Ghost = null;
        }
        foreach (var step in work.Edge.Steps)
            _construction.PerformActions(uid, job.User, step.Completed);
        _construction.PerformActions(uid, job.User, work.Edge.Completed);
        _log.Add(LogType.Construction, LogImpact.Low,
            $"{ToPrettyString(job.User):player} started {recipe.ID} as {ToPrettyString(uid)} at {job.Location}");
        job.Step = null;
        if (work.Edge.Target == job.Goal)
            Finish(job, uid);
    }

    private bool Consolidate(Job job, Work work) => work.Stacks.Values.All(stacks => _inventory.Consolidate(job.User, stacks));

    private bool Consume(Job job, Work work, Entity<ConstructionComponent> target)
    {
        foreach (var input in work.Inputs)
        {
            if (input.Store.Length == 0)
                continue;
            var container = _containers.EnsureContainer<Container>(target.Owner, input.Store);
            if (!_containers.CanInsert(input.Item!.Value, container))
                return false;
        }
        if (!Consolidate(job, work))
            return false;
        foreach (var input in work.Inputs)
        {
            var item = input.Item!.Value;
            if (input.Store.Length != 0)
            {
                if (input.Material != null)
                {
                    if (_stacks.Split(item, input.Count, Transform(job.User).Coordinates) is not { } split)
                        return false;
                    item = split;
                }
                _construction.AddContainer(target.Owner, input.Store, target.Comp);
                if (!_containers.Insert(item, _containers.GetContainer(target.Owner, input.Store)))
                    return false;
            }
            else if (input.Material != null)
            {
                if (!_stacks.TryUse(item, input.Count))
                    return false;
            }
            else
                Del(item);
        }
        return true;
    }

    private void Finish(Job job, EntityUid result)
    {
        if (job.Recipe?.Type == ConstructionType.Item && !TerminatingOrDeleted(result) && !EntityManager.IsQueuedForDeletion(result))
            _stacks.TryMergeToHands(result, job.User);
        Stop(job, result: JobResult.Completed);
    }
}
