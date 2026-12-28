using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server.Construction.Conditions;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Construction;

/// <summary>One queue per builder. The construction graph on the target owns actual progress.</summary>
[RegisterComponent]
public sealed partial class AutoBuildComponent : Component
{
    internal Job? Current;
    internal readonly List<Job> Pending = new();

    internal sealed class Job(EntityUid user, ICommonSession session, string goal, string label)
    {
        public readonly EntityUid User = user;
        public readonly ICommonSession Session = session;
        public readonly string Goal = goal;
        public readonly string Label = label;
        public ConstructionPrototype? Recipe;
        public int? Ghost;
        public EntityCoordinates Location;
        public Direction Direction;
        public EntityUid? Target;
        public Guid Token = Guid.NewGuid();
        public bool Announced;
        public TimeSpan? WaitUntil;
        public TimeSpan NextCheck;
        public Work? Step;
        public int Budget = 128;
    }

    // A machine board choice may represent several interchangeable copies. Other parts
    // (for example, beakers with different contents) always identify a particular entity.
    internal readonly record struct PartChoice(EntityUid? Item, string? Board = null, string? Name = null, EntProtoId? Machine = null);

    // Snapshot one transition, never a path's worth of future inventory or mutable graph state.
    internal sealed class Work(ConstructionGraphEdge edge, int index)
    {
        public readonly ConstructionGraphEdge Edge = edge;
        public readonly int Index = index;
        public string? TargetNode;
        public readonly List<Input> Inputs = new();
        public readonly Dictionary<ProtoId<StackPrototype>, BuildStacks> Stacks = new();
        public Dictionary<NetEntity, IGrouping<PartChoice, EntityUid>>? Options;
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

    internal sealed class Input(string name, Func<EntityUid, bool> matches, string store = "")
    {
        public readonly string Name = name;
        public readonly Func<EntityUid, bool> Matches = matches;
        public readonly string Store = store;
        public ProtoId<StackPrototype>? Material;
        public int Count;
        public EntityUid? Item;
    }
}
