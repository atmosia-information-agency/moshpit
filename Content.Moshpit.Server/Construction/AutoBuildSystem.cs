using System;
using System.Linq;
using Content.Moshpit.Shared.Construction;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.Moshpit.Server.Construction.AutoBuildComponent;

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
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private BuildInventorySystem _inventory = default!;
    [Dependency] private SharedDoAfterSystem _delays = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private IGameTiming _time = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<QuickBuildRequest>(OnRequest);
        SubscribeNetworkEvent<BuildSelectionEvent>(OnSelection);
        SubscribeNetworkEvent<BuildCancelEvent>(OnCancel);
        SubscribeNetworkEvent<WithdrawGhost>(OnWithdraw);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(GetVerbs);
        SubscribeLocalEvent<InterruptedBuildComponent, AltInteractFallbackEvent>(OnAltResume);
        SubscribeLocalEvent<ConstructionChangeEntityEvent>(OnReplacement);
        SubscribeLocalEvent<BuildStepEvent>(OnStep);
        SubscribeLocalEvent<ConstructionComponent, BuildStepEvent>((_, _, ev) => OnStep(ev));
        SubscribeLocalEvent<AutoBuildComponent, ComponentShutdown>(OnShutdown);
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
            if (!TryGetEntity(request.Location.NetEntity, out _) ||
                !Enum.IsDefined(request.Direction) || request.Direction == Direction.Invalid)
                return;
            location = GetCoordinates(request.Location);
            if (!_construction.IsValidPlacement(user, location))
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
        if (!TryComp<AutoBuildComponent>(user, out var build) || build.Current is not { } current)
            TryStart(job);
        else if (build.Pending.Count + 1 < QueueLimit && (job.Ghost == null ||
                 current.Ghost != job.Ghost && build.Pending.All(other => other.Ghost != job.Ghost)))
        {
            build.Pending.Add(job);
            Status(current);
        }
    }

    // Manual work can already be partway through an edge without a recipe goal. Finish only
    // that transition, leaving any subsequent branch up to the builder.
    private string? ResumeGoal(EntityUid uid, ConstructionComponent comp) =>
        comp.TargetNode ?? (comp.StepIndex > 0 ? _construction.GetCurrentEdge(uid, comp)?.Target : null);

    private bool CanResume(EntityUid uid, ConstructionComponent comp, string goal) =>
        ResumeGoal(uid, comp) == goal && comp.DeconstructionNode != goal && comp.Node != goal &&
        _construction.GetNextEdge((uid, comp), goal) != null;

    private void OnAltResume(Entity<InterruptedBuildComponent> project, ref AltInteractFallbackEvent args)
    {
        var user = args.User;
        if (args.Handled || HasComp<AutoBuildComponent>(user) || !HasComp<HandsComponent>(user) ||
            !_players.TryGetSessionByEntity(user, out var session) || !_actions.CanInteract(user, project) ||
            !_interaction.InRangeAndAccessible(user, project.Owner) || !TryComp<ConstructionComponent>(project, out var comp) ||
            !CanResume(project, comp, project.Comp.Goal))
            return;

        args.Handled = TryStart(new Job(user, session, project.Comp.Goal, Name(project)) { Target = project });
    }

    private void GetVerbs(GetVerbsEvent<Verb> args)
    {
        var uid = args.Target;
        if (!TryComp<ConstructionComponent>(uid, out var comp) || QueueLimit <= 0 || !args.CanAccess ||
            !args.CanInteract || args.Hands == null || !_players.TryGetSessionByEntity(args.User, out var session))
            return;

        void Offer(string goal, LocId text)
        {
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString(text),
                Act = () =>
                {
                    if (session.AttachedEntity == args.User && !HasComp<AutoBuildComponent>(args.User) &&
                        !TerminatingOrDeleted(uid) && (CanResume(uid, comp, goal) || comp.DeconstructionNode == goal))
                        TryStart(new Job(args.User, session, goal, Name(uid)) { Target = uid });
                },
            });
        }

        if (ResumeGoal(uid, comp) is { } goal && CanResume(uid, comp, goal))
            Offer(goal, "quick-build-resume");
        if (comp.DeconstructionNode is { } end && end != comp.Node &&
            _construction.GetCurrentGraph(uid, comp)?.Path(comp.Node, end) is { Length: > 0 })
            Offer(end, "quick-build-dismantle");
    }

    private void OnReplacement(ConstructionChangeEntityEvent ev)
    {
        // A node transition can swap the entire entity, including its network ID.
        var builds = EntityQueryEnumerator<AutoBuildComponent>();
        while (builds.MoveNext(out var build))
        {
            if (build.Current is { Step.Committing: true } job && job.Target == ev.Old)
                job.Target = ev.New;
        }
    }

    private int QueueLimit => _config.GetCVar(AutoBuildCVars.QueueLimit);

    private bool TryStart(Job job)
    {
        if (QueueLimit <= 0)
            return false;

        EnsureComp<AutoBuildComponent>(job.User).Current = job;
        return true;
    }

    private Job? Current(EntityUid user) => TryComp<AutoBuildComponent>(user, out var build) ? build.Current : null;

    // A single instant craft never needs a panel. Only announce actual waits, choices and queues.
    private void Status(Job job)
    {
        job.Announced = true;
        RaiseNetworkEvent(new BuildStatusEvent(job.Token, job.Label, Comp<AutoBuildComponent>(job.User).Pending.Count + 1), job.Session.Channel);
    }

    private void OnCancel(BuildCancelEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user && Current(user) is { } job && job.Token == ev.Token)
            Stop(job);
    }

    private void OnWithdraw(WithdrawGhost ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user && TryComp<AutoBuildComponent>(user, out var build))
            Withdraw(build, entry => entry.Ghost != null && (ev.Ghost == null || ev.Ghost == entry.Ghost));
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.TryGetModified<ConstructionPrototype>(out var recipes))
            return;

        // Once the first stage exists, the physical project's graph owns its progress.
        bool Obsolete(Job job) => job.Target == null && job.Recipe is { } recipe && recipes.Contains(recipe.ID);
        foreach (var (_, build) in EntityManager.AllEntities<AutoBuildComponent>())
            Withdraw(build, Obsolete);
    }

    private void Withdraw(AutoBuildComponent build, Predicate<Job> matches)
    {
        if (build.Current is not { } job)
            return;

        var removed = build.Pending.RemoveAll(matches);
        if (matches(job))
            Stop(job, result: JobResult.Withdrawn);
        else if (removed > 0)
            Status(job);
    }

    private void OnShutdown(Entity<AutoBuildComponent> build, ref ComponentShutdown args)
    {
        if (build.Comp.Current is { } job)
            Stop(job);
    }

    private enum JobResult { Interrupted, Manual, Completed, Withdrawn }

    private void StopForManualWork(Job job) => Stop(job, Loc.GetString("quick-build-manual"), JobResult.Manual);

    private void Stop(Job job, string? error = null, JobResult result = JobResult.Interrupted)
    {
        if (!TryComp<AutoBuildComponent>(job.User, out var build) || build.Current != job)
            return;

        build.Current = null;
        var advance = result is JobResult.Completed or JobResult.Withdrawn &&
                      build.Pending.Count > 0 && job.Session.Status == SessionStatus.InGame;
        if (!advance && build.LifeStage == ComponentLifeStage.Running)
            RemComp<AutoBuildComponent>(job.User);
        if (job.Step is { } step)
        {
            if (_delays.IsRunning(step.Delay))
                _delays.Cancel(step.Delay);
            ReleaseTool(job, step);
        }
        if (result == JobResult.Interrupted && job.Target is { } target && !TerminatingOrDeleted(target) &&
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
        if (result == JobResult.Completed && job.Recipe?.Type == ConstructionType.Item)
            RaiseNetworkEvent(new RecipeBuiltEvent(job.Recipe.ID), job.Session.Channel);
        if (advance)
        {
            var next = build.Pending[0];
            build.Pending.RemoveAt(0);
            build.Current = next;
            Status(next);
            return;
        }
        if (job.Announced)
            RaiseNetworkEvent(new BuildStatusEvent(job.Token, string.Empty, 0), job.Session.Channel);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var builds = EntityQueryEnumerator<AutoBuildComponent>();
        while (builds.MoveNext(out var user, out var build))
        {
            if (build.Current is not { } job)
                continue;
            if (job.Session.AttachedEntity != user || job.Session.Status != SessionStatus.InGame ||
                TerminatingOrDeleted(user) || EntityManager.IsQueuedForDeletion(user) ||
                !HasComp<HandsComponent>(user) || _containers.IsEntityInContainer(user) ||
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
