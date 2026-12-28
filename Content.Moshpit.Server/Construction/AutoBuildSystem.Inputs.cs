using System;
using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Construction;
using Content.Server.Administration.Logs;
using Content.Server.Construction.Components;
using Content.Server.Stack;
using Content.Shared.Construction;
using Content.Shared.Construction.Components;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Construction;

public sealed partial class AutoBuildSystem
{
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private IAdminLogManager _log = default!;

    private sealed class Input(string name, Func<EntityUid, bool> matches, string store = "")
    {
        public readonly string Name = name;
        public readonly Func<EntityUid, bool> Matches = matches;
        public readonly string Store = store;
        public ProtoId<StackPrototype>? Material;
        public int Count;
        public EntityUid? Item;
    }

    private Input StackInput(ProtoId<StackPrototype> type, int count, string store)
    {
        var name = Loc.GetString(_protos.Index(type).Name, ("amount", count));
        return new Input($"{count} × {name}", uid => TryComp<StackComponent>(uid, out var stack) &&
            stack.StackTypeId == type && stack.Count >= count, store) { Material = type, Count = count };
    }

    // Circuit boards can turn an otherwise identical frame into entirely different machines.
    private bool RequiresConfirmation(EntityUid item) => HasComp<CircuitboardComponent>(item);

    private void ResolveInputs(Job job, Work work)
    {
        var carried = _inventory.Items(job.User);
        foreach (var input in work.Inputs)
        {
            if (input.Item != null)
                continue;
            if (input.Material is { } type)
            {
                var needed = work.Inputs.Where(i => i.Material == type).Sum(i => i.Count);
                if (!_inventory.Consolidate(job.User, type, needed, out var stack))
                {
                    Stop(job, Loc.GetString("quick-build-missing", ("item", input.Name)));
                    return;
                }
                foreach (var same in work.Inputs.Where(i => i.Material == type))
                    same.Item = stack;
                continue;
            }
            var options = carried.Where(item => item != job.Target && work.Inputs.All(i => i.Item != item) &&
                input.Matches(item)).ToArray();
            if (options.Length == 0)
            {
                Stop(job, Loc.GetString("quick-build-missing", ("item", input.Name)));
                return;
            }
            if (options.Length == 1 && !RequiresConfirmation(options[0]))
            {
                input.Item = options[0];
                continue;
            }
            work.Options = options;
            work.Expires = _time.CurTime + TimeSpan.FromSeconds(60);
            job.Token = ++_token;
            Status(job);
            RaiseNetworkEvent(new BuildChoiceEvent(job.Token, options.Select(item => GetNetEntity(item)).ToArray(),
                options.Select(item => Name(item)).ToArray(),
                options.Select(item => MetaData(item).EntityPrototype?.ID ?? string.Empty).ToArray()), job.Session.Channel);
            return;
        }
        var seconds = work.MachinePart ? 0f : job.Target == null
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
        if (args.SenderSession.AttachedEntity is not { } user || !_jobs.TryGetValue(user, out var job) ||
            job.Token != ev.Token || job.Step is not { Options: { } options } work)
            return;
        if (ev.Item == null)
        {
            Stop(job);
            return;
        }
        var input = work.Inputs.First(i => i.Item == null);
        if (!TryGetEntity(ev.Item, out var item) || !options.Contains(item.Value) ||
            !_inventory.Items(user).Contains(item.Value) || !input.Matches(item.Value))
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        work.Options = null;
        input.Item = item;
        ResolveInputs(job, work);
    }

    private void Commit(Job job, Work work)
    {
        // Recheck the real inventory and the exact edge after the delay or picker. Another player
        // may have completed the work, or the builder may have moved a selected part elsewhere.
        var carried = _inventory.Items(job.User);
        foreach (var input in work.Inputs)
        {
            if (input.Item is not { } item || !carried.Contains(item) || !input.Matches(item) ||
                input.Material != null && _stacks.GetCount(item) < work.Inputs.Where(i => i.Item == item).Sum(i => i.Count))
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
            comp.TargetNode != job.Goal || NextEdge(target, comp, job.Goal) != work.Edge)
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        if (work.MachinePart)
        {
            var item = work.Inputs[0].Item!.Value;
            if (!TryComp<MachineFrameComponent>(target, out var frame) || !Transform(target).Anchored ||
                frame.HasBoard != work.Board.HasValue || frame.HasBoard && frame.BoardContainer.ContainedEntities[0] != work.Board ||
                !_frames.TryInsertPart((target, frame), job.User, item))
                Stop(job, Loc.GetString("quick-build-interrupted"));
            else
                job.Step = null;
            return;
        }
        if (!_construction.CheckConditions(target, work.Edge.Conditions) || !Consume(job, work, (target, comp)))
        {
            Stop(job, Loc.GetString("quick-build-interrupted"));
            return;
        }
        ReleaseTool(job, work);
        _construction.CompleteStep((target, comp), job.User, work.Edge, dropSalvage: job.Goal == comp.DeconstructionNode);
        job.Step = null;
        if (work.Edge.Target == job.Goal && work.Index == work.Edge.Steps.Count - 1)
            Finish(job, job.Target.Value);
    }

    private void Create(Job job, Work work)
    {
        var recipe = job.Recipe!;
        var graph = _protos.Index(recipe.Graph);
        if (!CanPlace(job) || graph.Edge(recipe.StartNode, work.Edge.Target) != work.Edge ||
            graph.Nodes[work.Edge.Target].Entity.GetId(null, job.User, new(EntityManager)) is not { } prototype)
        {
            Stop(job, Loc.GetString("quick-build-location"));
            return;
        }
        var uid = SpawnAttachedTo(prototype, job.Location, rotation: job.Direction.ToAngle());
        if (!TryComp<ConstructionComponent>(uid, out var comp) ||
            !_construction.SetPathfindingTarget(uid, job.Goal, comp) || !Consume(job, work, (uid, comp)))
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
        Stop(job, success: true);
    }
}
