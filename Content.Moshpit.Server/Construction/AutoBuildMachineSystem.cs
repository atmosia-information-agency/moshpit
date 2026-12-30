using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Server.Construction.Conditions;
using Content.Shared.Construction.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using static Content.Moshpit.Server.Construction.AutoBuildComponent;

namespace Content.Moshpit.Server.Construction;

public sealed partial class AutoBuildMachineSystem : EntitySystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private MachineFrameSystem _frames = default!;
    [Dependency] private BuildInventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CircuitboardComponent, GetBuildPartChoiceEvent>(OnCircuitboard);
        SubscribeLocalEvent<MachineBoardComponent, GetBuildPartChoiceEvent>(OnMachineBoard);
        SubscribeLocalEvent<MachineFrameComponent, GetBuildPrerequisiteEvent>(OnPlan);
        SubscribeLocalEvent<MachineFrameComponent, InsertBuildPartEvent>(OnInsert);
    }

    private void OnCircuitboard(Entity<CircuitboardComponent> board, ref GetBuildPartChoiceEvent args)
    {
        // A single board can still change what the frame becomes.
        args.Confirm = true;
    }

    private void OnMachineBoard(Entity<MachineBoardComponent> board, ref GetBuildPartChoiceEvent args)
    {
        if (MetaData(board).EntityPrototype is { } prototype)
            args.Choice = new PartChoice(null, prototype.ID, Name(board), board.Comp.Prototype);
    }

    private void OnPlan(Entity<MachineFrameComponent> frame, ref GetBuildPrerequisiteEvent args)
    {
        if (args.Condition is not MachineFrameComplete)
            return;

        if (!frame.Comp.HasBoard)
        {
            var input = new Input(Loc.GetString("quick-build-board"), HasComp<MachineBoardComponent>);
            args.Insertion = new BuildInsertion(args.Condition, input, null);
            return;
        }

        // Plan one insertion. Re-read the requirements after each successful transfer.
        var board = frame.Comp.BoardContainer.ContainedEntities[0];
        foreach (var part in _frames.MissingParts(frame.Comp))
        {
            var input = part.Material is { } type
                ? _inventory.StackInput(type, part.Amount, string.Empty)
                : new Input(_construction.GetExamineName(part.Info), item => _frames.MatchesPart(part, item));
            args.Insertion = new BuildInsertion(args.Condition, input, board);
            return;
        }
    }

    private void OnInsert(Entity<MachineFrameComponent> frame, ref InsertBuildPartEvent args)
    {
        // Never merge loose stacks for a frame whose board changed during the picker.
        if (args.Plan.Condition is not MachineFrameComplete || !Transform(frame).Anchored ||
            frame.Comp.HasBoard != args.Plan.Installed.HasValue ||
            frame.Comp.HasBoard && frame.Comp.BoardContainer.ContainedEntities[0] != args.Plan.Installed ||
            args.Stacks is { } stacks && !_inventory.Consolidate(args.User, stacks))
            return;

        args.Inserted = _frames.TryInsertPart(frame, args.Plan.Input.Item!.Value);
    }
}
