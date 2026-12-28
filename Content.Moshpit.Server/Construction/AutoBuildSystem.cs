using System;
using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Construction;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.Construction;

/// <summary>Only a project left unfinished by Quickbuild gets the Alt-click shortcut.</summary>
[RegisterComponent]
public sealed partial class InterruptedBuildComponent : Component
{
    public string Goal = string.Empty;
}

/// <summary>One serial queue per builder. Only a ghost's recipe and placement come from the client.</summary>
public sealed partial class AutoBuildSystem : EntitySystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private BuildInventorySystem _inventory = default!;
    [Dependency] private SharedDoAfterSystem _delays = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private IGameTiming _time = default!;

    private sealed class Job(EntityUid user, ICommonSession session, string goal, string label)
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
        public int Token;
        public bool Announced;
        public Queue<Job> Queue = new();
        public TimeSpan? WaitUntil;
        public TimeSpan NextCheck;
        public Work? Step;
        public int Budget = 128;
    }

    private readonly Dictionary<EntityUid, Job> _jobs = new();
    private int _token;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<QuickBuildRequest>(OnRequest);
        SubscribeNetworkEvent<BuildSelectionEvent>(OnSelection);
        SubscribeNetworkEvent<BuildCancelEvent>(OnCancel);
        SubscribeNetworkEvent<WithdrawGhost>(OnWithdraw);
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(GetVerbs);
        SubscribeLocalEvent<InterruptedBuildComponent, AltInteractFallbackEvent>(OnAltResume);
        SubscribeLocalEvent<ConstructionChangeEntityEvent>(OnReplacement);
        SubscribeLocalEvent<BuildStepEvent>(OnStep);
        SubscribeLocalEvent<ConstructionComponent, BuildStepEvent>((_, _, ev) => OnStep(ev));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _jobs.Clear());
    }

    private void OnRequest(QuickBuildRequest request, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.AttachedEntity is not { } user ||
            !_protos.TryIndex<ConstructionPrototype>(request.Recipe, out var recipe) || recipe.Hide ||
            (recipe.Type == ConstructionType.Structure) != request.Ghost.HasValue ||
            _whitelist.IsWhitelistFail(recipe.EntityWhitelist, user) || !_protos.Resolve(recipe.Graph, out var graph) ||
            !graph.Nodes.TryGetValue(recipe.TargetNode, out var target))
            return;

        var location = Transform(user).Coordinates;
        if (request.Ghost != null)
        {
            if (!TryGetEntity(request.Location.NetEntity, out var parent) ||
                !HasComp<MapGridComponent>(parent) && !HasComp<MapComponent>(parent) ||
                !Enum.IsDefined(request.Direction) || request.Direction == Direction.Invalid)
                return;
            location = GetCoordinates(request.Location);
            if (!location.IsValid(EntityManager) || !location.TryDistance(EntityManager, Transform(user).Coordinates, out var distance) ||
                !float.IsFinite(distance) || distance > 20f)
                return;
        }

        var name = recipe.SetName is { } key ? Loc.GetString(key) :
            target.Entity.GetId(null, user, new(EntityManager)) is { } id && _protos.TryIndex<EntityPrototype>(id, out var proto)
                ? proto.Name : recipe.ID;
        var job = new Job(user, session, target.Name, name)
        {
            Recipe = recipe, Location = location, Ghost = request.Ghost,
            Direction = recipe.CanRotate ? request.Direction : Direction.South,
        };
        if (!_jobs.TryGetValue(user, out var current))
            Start(job);
        else if (current.Queue.Count < 63 && (job.Ghost == null ||
                 current.Ghost != job.Ghost && current.Queue.All(other => other.Ghost != job.Ghost)))
        {
            current.Queue.Enqueue(job);
            Status(current);
        }
    }

    private bool CanResume(EntityUid uid, ConstructionComponent comp, string goal) =>
        comp.TargetNode == goal && comp.DeconstructionNode != goal && comp.Node != goal &&
        _construction.GetCurrentGraph(uid, comp)?.Path(comp.Node, goal) is { Length: > 0 };

    private void OnAltResume(Entity<InterruptedBuildComponent> project, ref AltInteractFallbackEvent args)
    {
        var user = args.User;
        if (args.Handled || _jobs.ContainsKey(user) || !HasComp<HandsComponent>(user) ||
            !_players.TryGetSessionByEntity(user, out var session) || !_actions.CanInteract(user, project) ||
            !_interaction.InRangeAndAccessible(user, project.Owner) || !TryComp<ConstructionComponent>(project, out var comp) ||
            !CanResume(project, comp, project.Comp.Goal))
            return;

        Start(new Job(user, session, project.Comp.Goal, Name(project)) { Target = project });
        args.Handled = true;
    }

    private void GetVerbs(GetVerbsEvent<Verb> args)
    {
        var uid = args.Target;
        if (!TryComp<ConstructionComponent>(uid, out var comp) || !args.CanAccess || !args.CanInteract || args.Hands == null || !_players.TryGetSessionByEntity(args.User, out var session))
            return;

        void Offer(string goal, LocId text)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString(text),
                Act = () =>
                {
                    if (session.AttachedEntity == args.User && !_jobs.ContainsKey(args.User) &&
                        !TerminatingOrDeleted(uid) && (comp.TargetNode == goal || comp.DeconstructionNode == goal))
                        Start(new Job(args.User, session, goal, Name(uid)) { Target = uid });
                },
            });
        }

        if (comp.TargetNode is { } goal && CanResume(uid, comp, goal))
            Offer(goal, "quick-build-resume");
        if (comp.DeconstructionNode is { } end && end != comp.Node &&
            _construction.GetCurrentGraph(uid, comp)?.Path(comp.Node, end) is { Length: > 0 })
            Offer(end, "quick-build-dismantle");
    }

    private void OnReplacement(ConstructionChangeEntityEvent ev)
    {
        // A node transition can swap the entire entity, including its network ID.
        foreach (var job in _jobs.Values)
        {
            if (job.Target == ev.Old && job.Step is { Committing: true })
                job.Target = ev.New;
        }
    }

    private void Start(Job job)
    {
        _jobs.Add(job.User, job);
        if (job.Target is { } target)
            RemComp<InterruptedBuildComponent>(target);
        job.Token = ++_token;
    }

    // A single instant craft never needs a panel. Only announce actual waits, choices and queues.
    private void Status(Job job)
    {
        job.Announced = true;
        RaiseNetworkEvent(new BuildStatusEvent(job.Token, job.Label, job.Queue.Count + 1), job.Session.Channel);
    }

    private void OnCancel(BuildCancelEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user && _jobs.TryGetValue(user, out var job) && job.Token == ev.Token)
            Stop(job);
    }

    private void OnWithdraw(WithdrawGhost ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user || !_jobs.TryGetValue(user, out var job))
            return;
        if (job.Ghost != null && (ev.Ghost == null || job.Ghost == ev.Ghost))
        {
            Stop(job);
            return;
        }
        for (var i = job.Queue.Count; i > 0; i--)
        {
            var next = job.Queue.Dequeue();
            if (next.Ghost == null || ev.Ghost != null && ev.Ghost != next.Ghost)
                job.Queue.Enqueue(next);
        }
        if (job.Announced)
            Status(job);
    }

    private void StopForManualWork(Job job) => Stop(job, Loc.GetString("quick-build-manual"), manual: true);

    private void Stop(Job job, string? error = null, bool success = false, bool manual = false)
    {
        if (!_jobs.Remove(job.User))
            return;
        if (job.Step is { } step)
        {
            if (_delays.IsRunning(step.Delay))
                _delays.Cancel(step.Delay);
            ReleaseTool(job, step);
        }
        if (!success && !manual && job.Target is { } target && !TerminatingOrDeleted(target) &&
            !EntityManager.IsQueuedForDeletion(target) && TryComp<ConstructionComponent>(target, out var comp) &&
            CanResume(target, comp, job.Goal))
        {
            EnsureComp<InterruptedBuildComponent>(target).Goal = job.Goal;
            if (error != null)
                error = Loc.GetString("quick-build-resume-hint", ("reason", error));
        }
        if (job.Session.Status != SessionStatus.InGame)
            return;
        if (error != null && Exists(job.User))
            _popup.PopupEntity(error, job.User, job.User);
        if (success && job.Recipe?.Type == ConstructionType.Item)
            RaiseNetworkEvent(new RecipeBuiltEvent(job.Recipe.ID), job.Session.Channel);
        if (success && job.Queue.TryDequeue(out var next))
        {
            next.Queue = job.Queue;
            Start(next);
            Status(next);
            return;
        }
        if (job.Announced)
            RaiseNetworkEvent(new BuildStatusEvent(job.Token, string.Empty, 0), job.Session.Channel);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_jobs.Count == 0)
            return;
        foreach (var job in _jobs.Values.ToArray())
        {
            var user = job.User;
            if (job.Session.AttachedEntity != user || job.Session.Status != SessionStatus.InGame ||
                TerminatingOrDeleted(user) || !HasComp<HandsComponent>(user) || _containers.IsEntityInContainer(user) ||
                job.Target is { } target && (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target)) ||
                !_actions.CanInteract(user, job.Target))
            {
                Stop(job);
                continue;
            }
            if (job.Step is { } step)
                UpdateStep(job, step);
            else if (job.NextCheck > _time.CurTime)
                continue;
            else if (--job.Budget < 0)
                StopForManualWork(job);
            else
                Plan(job);
        }
    }
}
