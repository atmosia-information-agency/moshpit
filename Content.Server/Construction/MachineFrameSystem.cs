using System.Linq;
using Content.Server.Construction.Components;
using Content.Server.Construction.Conditions;
using Content.Server.Stack;
using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.Construction;

public sealed partial class MachineFrameSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MachineFrameComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<MachineFrameComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MachineFrameComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<MachineFrameComponent, ExaminedEvent>(OnMachineFrameExamined);
        SubscribeLocalEvent<MachineFrameComponent, GetNextConstructionEdgeEvent>(OnGetNextConstructionEdge);
    }

    private void OnGetNextConstructionEdge(Entity<MachineFrameComponent> frame, ref GetNextConstructionEdgeEvent args)
    {
        // Removing the board returns to the same node, so a shortest path skips this prerequisite.
        if (args.Deconstructing &&
            args.Edge.Conditions.Any(c => c is ContainerEmpty { Container: MachineFrameComponent.BoardContainerName } &&
                                          !c.Condition(frame.Owner, EntityManager)) &&
            args.Node.GetEdge(args.Node.Name) is { } release &&
            release.Conditions.Any(c => c is ContainerNotEmpty { Container: MachineFrameComponent.BoardContainerName }))
            args.Edge = release;
    }

    private void OnInit(EntityUid uid, MachineFrameComponent component, ComponentInit args)
    {
        component.BoardContainer = _container.EnsureContainer<Container>(uid, MachineFrameComponent.BoardContainerName);
        component.PartContainer = _container.EnsureContainer<Container>(uid, MachineFrameComponent.PartContainerName);
    }

    private void OnStartup(EntityUid uid, MachineFrameComponent component, ComponentStartup args)
    {
        RegenerateProgress(component);

        if (TryComp<ConstructionComponent>(uid, out var construction) && construction.TargetNode == null)
        {
            // Attempt to set pathfinding to the machine node...
            _construction.SetPathfindingTarget(uid, "machine", construction);
        }
    }

    private void OnInteractUsing(EntityUid uid, MachineFrameComponent component, InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = TryInsertPart((uid, component), args.Used);
    }

    /// <summary>Insert a board or part and report whether it advanced the frame.</summary>
    public bool TryInsertPart(Entity<MachineFrameComponent> frame, EntityUid item)
    {
        var (uid, component) = frame;
        if (!component.HasBoard)
            return TryInsertBoard(uid, item, component);

        if (TryComp<StackComponent>(item, out var stack))
        {
            if (!TryInsertStack(uid, item, component, stack))
                return false;
        }
        else if (!TryInsertComponent(component, item))
            return false;

        if (IsComplete(component))
            _popupSystem.PopupEntity(Loc.GetString("machine-frame-component-on-complete"), uid);
        return true;
    }

    private bool TryInsertComponent(MachineFrameComponent component, EntityUid item)
    {
        // As in RegenerateProgress, one item can satisfy several component and tag requirements.
        // Insert once. ContainerSystem checks the destination before removing from the source.
        var inserted = false;
        foreach (var part in MissingParts(component))
        {
            if (!MatchesPart(part, item))
                continue;

            if (!inserted && !_container.Insert(item, component.PartContainer))
                return false;

            inserted = true;
            if (part.Component is { } name)
                component.ComponentProgress[name]++;
            else if (part.Tag is { } tag)
                component.TagProgress[tag]++;
        }
        return inserted;
    }

    private bool TryInsertBoard(EntityUid uid, EntityUid used, MachineFrameComponent component)
    {
        if (!TryComp<MachineBoardComponent>(used, out var machineBoard) ||
            !_container.Insert(used, component.BoardContainer))
            return false;

        ResetProgressAndRequirements(component, machineBoard);

        // Reset edge so that prying the components off works correctly.
        if (TryComp(uid, out ConstructionComponent? construction))
            _construction.ResetEdge(uid, construction);

        return true;
    }

    private bool TryInsertStack(EntityUid uid, EntityUid used, MachineFrameComponent component, StackComponent stack)
    {
        var type = stack.StackTypeId;
        if (!component.MaterialRequirements.TryGetValue(type, out var requirement))
            return false;

        var needed = requirement - component.MaterialProgress[type];
        if (needed <= 0)
            return false;

        if (!stack.Unlimited && stack.Count <= needed)
        {
            if (!_container.Insert(used, component.PartContainer))
                return false;

            component.MaterialProgress[type] += stack.Count;
            return true;
        }

        // A split creates a fresh entity. Check restrictions on the original before spending it.
        if (!_container.CanInsert(used, component.PartContainer) ||
            _stack.Split((used, stack), needed, Transform(uid).Coordinates) is not { } split)
            return false;

        if (!_container.Insert(split, component.PartContainer))
        {
            if (stack.Unlimited)
                QueueDel(split);
            else
                _stack.TryMergeStacks(split, (used, stack), out _);
            return false;
        }

        component.MaterialProgress[type] += needed;
        return true;
    }

    public bool IsComplete(MachineFrameComponent component) => component.HasBoard && !MissingParts(component).Any();

    public readonly record struct MissingPart(int Amount, ProtoId<StackPrototype>? Material = null,
        GenericPartInfo Info = default, string? Component = null, ProtoId<TagPrototype>? Tag = null);

    /// <summary>Outstanding requirements of the installed board, in construction order.</summary>
    public IEnumerable<MissingPart> MissingParts(MachineFrameComponent frame)
    {
        if (!frame.HasBoard)
            yield break;

        foreach (var (type, count) in frame.MaterialRequirements)
        {
            var remaining = count - frame.MaterialProgress[type];
            if (remaining > 0)
                yield return new MissingPart(remaining, Material: type);
        }
        foreach (var (name, info) in frame.ComponentRequirements)
        {
            var remaining = info.Amount - frame.ComponentProgress[name];
            if (remaining > 0)
                yield return new MissingPart(remaining, Info: info, Component: name);
        }
        foreach (var (tag, info) in frame.TagRequirements)
        {
            var remaining = info.Amount - frame.TagProgress[tag];
            if (remaining > 0)
                yield return new MissingPart(remaining, Info: info, Tag: tag);
        }
    }

    public bool MatchesPart(MissingPart part, EntityUid item)
    {
        if (TryComp<StackComponent>(item, out var stack))
            return part.Material == stack.StackTypeId;

        return part.Component is { } name && HasComp(item, Factory.GetRegistration(name).Type) ||
               part.Tag is { } tag && _tag.HasTag(item, tag);
    }

    public void ResetProgressAndRequirements(MachineFrameComponent component, MachineBoardComponent machineBoard)
    {
        component.MaterialRequirements = new Dictionary<ProtoId<StackPrototype>, int>(machineBoard.StackRequirements);
        component.ComponentRequirements = new Dictionary<string, GenericPartInfo>(machineBoard.ComponentRequirements);
        component.TagRequirements = new Dictionary<ProtoId<TagPrototype>, GenericPartInfo>(machineBoard.TagRequirements);

        component.MaterialProgress.Clear();
        component.ComponentProgress.Clear();
        component.TagProgress.Clear();

        foreach (var (stackType, _) in component.MaterialRequirements)
        {
            component.MaterialProgress[stackType] = 0;
        }

        foreach (var (compName, _) in component.ComponentRequirements)
        {
            component.ComponentProgress[compName] = 0;
        }

        foreach (var (compName, _) in component.TagRequirements)
        {
            component.TagProgress[compName] = 0;
        }
    }

    public void RegenerateProgress(MachineFrameComponent component)
    {
        if (!component.HasBoard)
        {
            component.MaterialRequirements.Clear();
            component.ComponentRequirements.Clear();
            component.TagRequirements.Clear();
            component.MaterialProgress.Clear();
            component.ComponentProgress.Clear();
            component.TagProgress.Clear();

            return;
        }

        var board = component.BoardContainer.ContainedEntities[0];

        if (!TryComp<MachineBoardComponent>(board, out var machineBoard))
            return;

        ResetProgressAndRequirements(component, machineBoard);

        // If the following code is updated, you need to make sure that it matches the logic in TryInsertPart()

        foreach (var part in component.PartContainer.ContainedEntities)
        {
            if (TryComp<StackComponent>(part, out var stack))
            {
                var type = stack.StackTypeId;

                if (!component.MaterialRequirements.ContainsKey(type))
                    continue;

                if (!component.MaterialProgress.ContainsKey(type))
                    component.MaterialProgress[type] = stack.Count;
                else
                    component.MaterialProgress[type] += stack.Count;

                continue;
            }

            // I have many regrets.
            foreach (var (compName, _) in component.ComponentRequirements)
            {
                var registration = Factory.GetRegistration(compName);

                if (!HasComp(part, registration.Type))
                    continue;

                if (!component.ComponentProgress.TryAdd(compName, 1))
                    component.ComponentProgress[compName]++;
            }

            if (!TryComp<TagComponent>(part, out var tagComp))
                continue;

            // I have MANY regrets.
            foreach (var tagName in component.TagRequirements.Keys)
            {
                if (!_tag.HasTag(tagComp, tagName))
                    continue;

                if (!component.TagProgress.TryAdd(tagName, 1))
                    component.TagProgress[tagName]++;
            }
        }
    }
    private void OnMachineFrameExamined(EntityUid uid, MachineFrameComponent component, ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !component.HasBoard)
            return;

        var board = component.BoardContainer.ContainedEntities[0];
        args.PushMarkup(Loc.GetString("machine-frame-component-on-examine-label", ("board", Name(board))));
    }
}
