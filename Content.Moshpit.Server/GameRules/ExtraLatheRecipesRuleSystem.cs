using Content.Server.GameTicking;
using Content.Server.Lathe;
using Content.Shared.GameTicking.Components;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Materials;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.GameRules;

[RegisterComponent]
public sealed partial class ExtraLatheRecipesRuleComponent : Component
{
    [DataField(required: true)] public ProtoId<LatheRecipePackPrototype> RequiredPack;
    [DataField(required: true)] public ProtoId<LatheRecipePackPrototype>[] ExtraPacks = [];
}

[RegisterComponent]
public sealed partial class UnlockLatheRecipesRuleComponent : Component;

public sealed partial class ExtraLatheRecipesRuleSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private LatheSystem _lathes = default!;
    [Dependency] private SharedMaterialStorageSystem _materials = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LatheComponent, LatheGetRecipesEvent>(AddRecipes, before: [typeof(LatheSystem)]);
    }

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

    private void AddRecipes(EntityUid uid, LatheComponent lathe, LatheGetRecipesEvent args)
    {
        // Request each lathe's own research and emag packs before LatheSystem enumerates them.
        if (!args.GetUnavailable && _ticker.IsGameRuleActive<UnlockLatheRecipesRuleComponent>())
            args.GetUnavailable = true;

        var rules = EntityQueryEnumerator<ExtraLatheRecipesRuleComponent, ActiveGameRuleComponent>();
        while (rules.MoveNext(out var rule, out _))
        {
            if (lathe.StaticPacks.Contains(rule.RequiredPack))
                _lathes.AddRecipesFromPacks(args.Recipes, rule.ExtraPacks);
        }
    }
}
