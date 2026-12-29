using Content.Server.Construction.Components;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockStarterMachineComponent : Component;

[RegisterComponent]
public sealed partial class SpaceBlockLatheComponent : Component
{
    [DataField] public ProtoId<LatheRecipePackPrototype>[] ExtraPacks = [];
}

public sealed partial class SpaceBlockLatheSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedLatheSystem _lathes = default!;

    private static readonly ProtoId<LatheRecipePackPrototype> AutolatheTools = "ToolsStatic";
    private static readonly ProtoId<LatheRecipePackPrototype> AutolathePack = "SpaceBlockAutolathe";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockStarterMachineComponent, MapInitEvent>(SecureStarterMachine);
        SubscribeLocalEvent<SpaceBlockLatheComponent, LatheGetRecipesEvent>(UnlockRecipes);
        SubscribeLocalEvent<LatheComponent, LatheGetRecipesEvent>(AddAutolatheRecipes);
    }

    private void SecureStarterMachine(Entity<SpaceBlockStarterMachineComponent> machine, ref MapInitEvent args)
    {
        // Both manual work and Quickbuild use the inherited construction graph. Keeping the
        // machine and its internal parts intact also preserves the map's original silo links.
        RemCompDeferred<ConstructionComponent>(machine);
        RemCompDeferred<AnchorableComponent>(machine);
        RemCompDeferred<WiresPanelComponent>(machine);
        // Self-powered starter machines otherwise draw their inherited idle and working loads from nearby LV cables.
        RemCompDeferred<ExtensionCableReceiverComponent>(machine);
    }

    // Let the upstream lathe check materials and run the queue. Unlock the same packs for
    // both the UI and the server's recipe validation, including research and emag recipes.
    private void UnlockRecipes(EntityUid uid, SpaceBlockLatheComponent machine, LatheGetRecipesEvent args)
    {
        _lathes.AddRecipesFromPacks(args.Recipes, args.Comp.DynamicPacks);
        _lathes.AddRecipesFromPacks(args.Recipes, machine.ExtraPacks);
        if (TryComp<EmagLatheRecipesComponent>(uid, out var emag))
        {
            _lathes.AddRecipesFromPacks(args.Recipes, emag.EmagStaticPacks);
            _lathes.AddRecipesFromPacks(args.Recipes, emag.EmagDynamicPacks);
        }
    }

    // Include player-built autolathes without giving them the starter machine's research unlocks.
    private void AddAutolatheRecipes(EntityUid uid, LatheComponent lathe, LatheGetRecipesEvent args)
    {
        if (lathe.StaticPacks.Contains(AutolatheTools) && _ticker.IsGameRuleActive<SpaceBlockRuleComponent>())
            args.Recipes.UnionWith(ProtoMan.Index(AutolathePack).Recipes);
    }
}
