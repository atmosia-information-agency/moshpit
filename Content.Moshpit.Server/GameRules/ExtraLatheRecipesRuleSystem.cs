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

public sealed partial class ExtraLatheRecipesRuleSystem : EntitySystem
{
    [Dependency] private LatheSystem _lathes = default!;
    [Dependency] private SharedMaterialStorageSystem _materials = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LatheComponent, LatheGetRecipesEvent>(AddRecipes);
    }

    [SubscribeLocalEvent]
    private void OnStarted(Entity<ExtraLatheRecipesRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        RefreshLathes(rule.Comp.RequiredPack);
    }

    [SubscribeLocalEvent]
    private void OnEnded(Entity<ExtraLatheRecipesRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        if (!EntityManager.ShuttingDown)
            RefreshLathes(rule.Comp.RequiredPack);
    }

    private void RefreshLathes(ProtoId<LatheRecipePackPrototype> requiredPack)
    {
        // Preloaded maps can be paused. Rebuild from every remaining rule, including overlapping packs.
        var lathes = AllEntityQuery<LatheComponent>();
        while (lathes.MoveNext(out var uid, out var lathe))
        {
            if (!lathe.StaticPacks.Contains(requiredPack) || TerminatingOrDeleted(uid))
                continue;

            _materials.UpdateMaterialWhitelist(uid);
            if (_ui.IsUiOpen(uid, LatheUiKey.Key))
                _lathes.UpdateUserInterfaceState(uid, lathe);
        }
    }

    // Include player-built machines without unlocking research or emag recipes on them.
    private void AddRecipes(EntityUid uid, LatheComponent lathe, LatheGetRecipesEvent args)
    {
        var rules = EntityQueryEnumerator<ExtraLatheRecipesRuleComponent, ActiveGameRuleComponent>();
        while (rules.MoveNext(out var rule, out _))
        {
            if (lathe.StaticPacks.Contains(rule.RequiredPack))
                _lathes.AddRecipesFromPacks(args.Recipes, rule.ExtraPacks);
        }
    }
}
