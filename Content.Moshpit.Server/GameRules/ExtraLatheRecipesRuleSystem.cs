using Content.Server.Lathe;
using Content.Shared.GameTicking.Components;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Materials;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.GameRules;

[RegisterComponent]
public sealed partial class ExtraLatheRecipesRuleComponent : Component
{
    [DataField(required: true), ViewVariables(VVAccess.ReadOnly)]
    public ProtoId<LatheRecipePackPrototype> RequiredPack;

    [DataField(required: true), ViewVariables(VVAccess.ReadOnly)]
    public ProtoId<LatheRecipePackPrototype>[] ExtraPacks = [];
}

[RegisterComponent]
public sealed partial class UnlockLatheRecipesRuleComponent : Component;

public sealed partial class ExtraLatheRecipesRuleSystem : EntitySystem
{
    [Dependency] private LatheSystem _lathes = default!;
    [Dependency] private SharedMaterialStorageSystem _materials = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    [SubscribeLocalEvent]
    private void OnStarted(Entity<ExtraLatheRecipesRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        RefreshLathes(rule.Comp.RequiredPack);
    }

    [SubscribeLocalEvent]
    private void OnEnded(Entity<ExtraLatheRecipesRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        RefreshLathes(rule.Comp.RequiredPack);
    }

    [SubscribeLocalEvent]
    private void OnUnlockStarted(Entity<UnlockLatheRecipesRuleComponent> rule, ref GameRuleStartedEvent args) =>
        RefreshLathes();

    [SubscribeLocalEvent]
    private void OnUnlockEnded(Entity<UnlockLatheRecipesRuleComponent> rule, ref GameRuleEndedEvent args) =>
        RefreshLathes();

    // Adding or removing a modifier on a live rule doesn't restart the rule.
    [SubscribeLocalEvent]
    private void OnStartup(Entity<ExtraLatheRecipesRuleComponent> rule, ref ComponentStartup args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshLathes(rule.Comp.RequiredPack);
    }

    [SubscribeLocalEvent]
    private void OnUnlockStartup(Entity<UnlockLatheRecipesRuleComponent> rule, ref ComponentStartup args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshLathes();
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<ExtraLatheRecipesRuleComponent> rule, ref ComponentShutdown args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshLathes(rule.Comp.RequiredPack);
    }

    [SubscribeLocalEvent]
    private void OnUnlockShutdown(Entity<UnlockLatheRecipesRuleComponent> rule, ref ComponentShutdown args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshLathes();
    }

    private void RefreshLathes(ProtoId<LatheRecipePackPrototype>? requiredPack = null)
    {
        if (EntityManager.ShuttingDown)
            return;

        // Preloaded maps can be paused. Rebuild from every remaining rule, including overlapping packs.
        var lathes = AllEntityQuery<LatheComponent>();
        while (lathes.MoveNext(out var uid, out var lathe))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            // The material whitelist already includes locked recipes. Only extra packs change it.
            if (requiredPack is { } pack)
            {
                if (!lathe.StaticPacks.Contains(pack))
                    continue;

                _materials.UpdateMaterialWhitelist(uid);
            }

            if (_ui.IsUiOpen(uid, LatheUiKey.Key))
                _lathes.UpdateUserInterfaceState(uid, lathe);
        }
    }

    [SubscribeLocalEvent(before: [typeof(LatheSystem)])]
    private void AddRecipes(Entity<LatheComponent> lathe, ref LatheGetRecipesEvent args)
    {
        // Request each lathe's own research and emag packs before LatheSystem enumerates them.
        if (!args.GetUnavailable)
        {
            var unlocks = EntityQueryEnumerator<UnlockLatheRecipesRuleComponent, ActiveGameRuleComponent>();
            while (unlocks.MoveNext(out var unlock, out _))
            {
                // ComponentShutdown runs while the provider is still in the query.
                if (unlock.LifeStage >= ComponentLifeStage.Stopping)
                    continue;

                args.GetUnavailable = true;
                break;
            }
        }

        var rules = EntityQueryEnumerator<ExtraLatheRecipesRuleComponent, ActiveGameRuleComponent>();
        while (rules.MoveNext(out var rule, out _))
        {
            if (rule.LifeStage < ComponentLifeStage.Stopping && lathe.Comp.StaticPacks.Contains(rule.RequiredPack))
                _lathes.AddRecipesFromPacks(args.Recipes, rule.ExtraPacks);
        }
    }
}
