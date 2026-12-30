using System;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockCasingComponent : Component
{
    public TimeSpan? ExpiresAt;
}

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CasingLifetime = TimeSpan.FromMinutes(1);

    private void OnCasingMoved(Entity<SpaceBlockCasingComponent> casing, ref EntParentChangedMessage args)
    {
        // Picking up and dropping a casing between cleanup passes starts a fresh minute.
        casing.Comp.ExpiresAt = null;
    }

    private void CleanDecks(SpaceBlockRuleComponent match)
    {
        var now = Timing.CurTime;
        if (now < match.NextCleanup)
            return;

        match.NextCleanup = now + CleanupInterval;
        // GridUid also includes items inside hands, guns and storage. Require a direct child.
        bool OnDeck(TransformComponent pose) => pose.ParentUid == match.Red.Grid || pose.ParentUid == match.Blue.Grid;

        var cartridges = EntityQueryEnumerator<CartridgeAmmoComponent, TransformComponent>();
        while (cartridges.MoveNext(out var uid, out var cartridge, out var pose))
        {
            if (!cartridge.Spent || !OnDeck(pose) || Gone(uid))
                continue;

            var casing = EnsureComp<SpaceBlockCasingComponent>(uid);
            casing.ExpiresAt ??= now + CasingLifetime;
            if (casing.ExpiresAt <= now)
                QueueDel(uid);
        }

        var puddles = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (puddles.MoveNext(out var uid, out var puddle, out var pose))
        {
            if (!OnDeck(pose) || Gone(uid) ||
                !_solutions.TryGetSolution(uid, puddle.SolutionName, out var entity, out var solution))
                continue;

            // Evaporate one unit per second across all donors. Removal can swap in the last entry.
            var remaining = FixedPoint2.New(CleanupInterval.TotalSeconds);
            var volume = solution.Volume;
            for (var i = solution.Contents.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var (reagent, quantity) = solution.Contents[i];
                if (IsBlood(reagent))
                    remaining -= solution.RemoveReagent(reagent, FixedPoint2.Min(quantity, remaining));
            }

            // PuddleSystem handles slip, appearance and deletion of empty puddles.
            if (solution.Volume != volume)
                _solutions.UpdateChemicals(entity.Value, needsReactionsProcessing: false);
        }
    }

    private static bool IsBlood(ReagentId reagent) => reagent.Prototype.Id switch
    {
        "Blood" or "CopperBlood" or "InsectBlood" or "AmmoniaBlood" or "SulfurBlood" or "ZombieBlood" => true,
        "Slime" or "Sap" => true,
        // Gingerbread bleeds ordinary ingredients. BloodstreamSystem tags them with donor DNA.
        "Sugar" or "Butter" => reagent.Data?.Exists(data => data is DnaData) == true,
        _ => false,
    };
}
