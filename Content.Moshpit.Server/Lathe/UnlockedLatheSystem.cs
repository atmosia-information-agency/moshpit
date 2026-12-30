using Content.Server.Construction.Components;
using Content.Server.Lathe;
using Content.Server.Power.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.Lathe;

[RegisterComponent]
public sealed partial class FixedStarterMachineComponent : Component;

[RegisterComponent]
public sealed partial class UnlockedLatheComponent : Component
{
    [DataField] public ProtoId<LatheRecipePackPrototype>[] ExtraPacks = [];
}

public sealed partial class UnlockedLatheSystem : EntitySystem
{
    [Dependency] private SharedLatheSystem _lathes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FixedStarterMachineComponent, MapInitEvent>(SecureStarterMachine);
        SubscribeLocalEvent<UnlockedLatheComponent, LatheGetRecipesEvent>(UnlockRecipes, before: [typeof(LatheSystem)]);
    }

    private void SecureStarterMachine(Entity<FixedStarterMachineComponent> machine, ref MapInitEvent args)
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
    private void UnlockRecipes(EntityUid uid, UnlockedLatheComponent machine, LatheGetRecipesEvent args)
    {
        args.GetUnavailable = true;
        _lathes.AddRecipesFromPacks(args.Recipes, machine.ExtraPacks);
    }
}
