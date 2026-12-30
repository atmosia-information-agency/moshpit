using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.GameRules;
using Content.Server.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Server.GameStates;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.GameRules;

[RegisterComponent]
public sealed partial class CartridgeProjectilesRuleComponent : Component
{
    [DataField(required: true), ViewVariables(VVAccess.ReadOnly)]
    public Dictionary<EntProtoId, EntProtoId> Replacements = new();

    /// <summary>Higher priority wins for each source. Equal priorities prefer the lower rule network ID.</summary>
    [DataField, ViewVariables(VVAccess.ReadOnly)] public int Priority;
}

public sealed partial class CartridgeProjectilesRuleSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;

    [SubscribeLocalEvent]
    private void OnStarted(Entity<CartridgeProjectilesRuleComponent> rule, ref GameRuleStartedEvent args) =>
        RefreshPrediction();

    [SubscribeLocalEvent]
    private void OnEnded(Entity<CartridgeProjectilesRuleComponent> rule, ref GameRuleEndedEvent args) =>
        RefreshPrediction(rule);

    [SubscribeLocalEvent]
    private void OnRuleInit(Entity<CartridgeProjectilesRuleComponent> rule, ref MapInitEvent args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshPrediction();
    }

    [SubscribeLocalEvent]
    private void OnRuleShutdown(Entity<CartridgeProjectilesRuleComponent> rule, ref ComponentShutdown args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshPrediction(rule);
    }

    private void RefreshPrediction(EntityUid? stopping = null)
    {
        // Publish only the effective mapping, not the rule entities. Reuse it until round cleanup.
        if (!TrySingle<CartridgeProjectilePredictionComponent>(out var prediction))
        {
            if (stopping != null)
                return;

            var owner = Spawn();
            prediction = (owner, AddComp<CartridgeProjectilePredictionComponent>(owner));
            _pvs.AddGlobalOverride(owner);
        }

        // Resolve once on rule changes. Both hosts apply this same table without chaining replacements.
        var replacements = new Dictionary<EntProtoId, EntProtoId>();
        var rules = _ticker.GetActiveGameRules<CartridgeProjectilesRuleComponent>()
            .Where(rule => rule.Owner != stopping)
            .OrderByDescending(rule => rule.Comp.Priority)
            .ThenBy(rule => GetNetEntity(rule.Owner).Id);
        foreach (var rule in rules)
        foreach (var (original, projectile) in rule.Comp.Replacements)
            replacements.TryAdd(original, projectile);

        prediction.Value.Comp.Replacements = replacements;
        Dirty(prediction.Value);
    }

    [SubscribeLocalEvent]
    private void OnCartridgeInit(Entity<CartridgeAmmoComponent> cartridge, ref MapInitEvent args)
    {
        if (!TrySingle<CartridgeProjectilePredictionComponent>(out var prediction) ||
            !prediction.Value.Comp.Replacements.TryGetValue(cartridge.Comp.Prototype, out var projectile))
            return;

        cartridge.Comp.Prototype = projectile;
        DirtyField(cartridge.AsNullable(), nameof(CartridgeAmmoComponent.Prototype));
    }
}
