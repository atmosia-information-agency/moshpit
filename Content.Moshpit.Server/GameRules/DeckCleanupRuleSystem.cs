using System;
using System.Collections.Generic;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.GameRules;

/// <summary>Only direct children of marked grids participate in deck cleanup.</summary>
[RegisterComponent, Access(typeof(DeckCleanupRuleSystem))]
public sealed partial class CleanupDeckComponent : Component
{
    public EntityUid? Rule;
}

[RegisterComponent]
public sealed partial class DeckCleanupRuleComponent : Component
{
    [DataField(required: true)] public TimeSpan CasingLifetime;
    [DataField(required: true)] public FixedPoint2 EvaporationPerSecond;
    [DataField] public HashSet<ProtoId<ReagentPrototype>> Evaporate = new();
    [DataField] public HashSet<ProtoId<ReagentPrototype>> EvaporateWithDna = new();
    public TimeSpan NextCleanup;
}

[RegisterComponent]
public sealed partial class DiscardedCasingComponent : Component
{
    public EntityUid Rule;
    public TimeSpan? ExpiresAt;
}

[ByRefEvent]
public readonly record struct DeckCleanupEvent(Entity<DeckCleanupRuleComponent> Rule);

public sealed partial class DeckCleanupRuleSystem : GameRuleSystem<DeckCleanupRuleComponent>
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DiscardedCasingComponent, EntParentChangedMessage>(OnCasingMoved);
        SubscribeLocalEvent<CartridgeAmmoComponent, DeckCleanupEvent>(OnCartridge);
        SubscribeLocalEvent<PuddleComponent, DeckCleanupEvent>(OnPuddle);
    }

    private void OnCasingMoved(Entity<DiscardedCasingComponent> casing, ref EntParentChangedMessage args)
    {
        // Picking up and dropping a casing between cleanup passes starts a fresh minute.
        casing.Comp.ExpiresAt = null;
    }

    protected override void ActiveTick(EntityUid uid, DeckCleanupRuleComponent cleanup, GameRuleComponent rule, float frameTime)
    {
        var now = Timing.CurTime;
        if (GameTicker.RunLevel != GameRunLevel.InRound || now < cleanup.NextCleanup)
            return;

        cleanup.NextCleanup = now + CleanupInterval;
        var ev = new DeckCleanupEvent((uid, cleanup));
        var decks = EntityQueryEnumerator<CleanupDeckComponent, TransformComponent>();
        while (decks.MoveNext(out var deck, out var transform))
        {
            // Keep the first cleanup owner until it ends. Other rules must neither reset
            // casing deadlines nor spend a second evaporation budget on the same deck.
            if (deck.Rule is { } owner && owner != uid &&
                HasComp<ActiveGameRuleComponent>(owner) && RuleQuery.HasComp(owner))
                continue;

            deck.Rule = uid;

            // Hands, guns and storage share GridUid with loose items. Only walk direct children.
            var children = transform.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (TerminatingOrDeleted(child) || EntityManager.IsQueuedForDeletion(child))
                    continue;

                RaiseLocalEvent(child, ref ev);
            }
        }
    }

    private void OnCartridge(Entity<CartridgeAmmoComponent> cartridge, ref DeckCleanupEvent args)
    {
        if (!cartridge.Comp.Spent)
            return;

        var casing = EnsureComp<DiscardedCasingComponent>(cartridge);
        if (casing.ExpiresAt == null || casing.Rule != args.Rule.Owner)
        {
            casing.Rule = args.Rule.Owner;
            casing.ExpiresAt = Timing.CurTime + args.Rule.Comp.CasingLifetime;
        }
        if (casing.ExpiresAt <= Timing.CurTime)
            QueueDel(cartridge);
    }

    private void OnPuddle(Entity<PuddleComponent> puddle, ref DeckCleanupEvent args)
    {
        if (!_solutions.TryGetSolution(puddle.Owner, puddle.Comp.SolutionName, out var entity, out var solution))
            return;

        var cleanup = args.Rule.Comp;
        // Share the evaporation budget across all donors. Removal can swap in the last entry.
        var remaining = cleanup.EvaporationPerSecond * FixedPoint2.New(CleanupInterval.TotalSeconds);
        var volume = solution.Volume;
        for (var i = solution.Contents.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var (reagent, quantity) = solution.Contents[i];
            if (cleanup.Evaporate.Contains(reagent.Prototype) ||
                cleanup.EvaporateWithDna.Contains(reagent.Prototype) && reagent.Data?.Exists(data => data is DnaData) == true)
                remaining -= solution.RemoveReagent(reagent, FixedPoint2.Min(quantity, remaining));
        }

        // PuddleSystem handles slip, appearance and deletion of empty puddles.
        if (solution.Volume != volume)
            _solutions.UpdateChemicals(entity.Value, needsReactionsProcessing: false);
    }
}
