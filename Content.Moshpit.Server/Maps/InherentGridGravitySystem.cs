using Content.Shared.Gravity;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Server.Maps;

/// <summary>Give every grid created on this map gravity while leaving open space weightless.</summary>
[RegisterComponent]
public sealed partial class InherentGridGravityComponent : Component;

public sealed partial class InherentGridGravitySystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        // SharedGravitySystem adds Gravity at grid initialization. Startup still precedes occupant transfer on split.
        SubscribeLocalEvent<GravityComponent, GridStartupEvent>(OnGridStartup);
    }

    private void OnGridStartup(EntityUid uid, GravityComponent gravity, GridStartupEvent args)
    {
        if (Transform(uid).MapUid is not { } map || map == uid || !HasComp<InherentGridGravityComponent>(map))
            return;

        gravity.Inherent = true;
        gravity.Enabled = true;
        Dirty(uid, gravity);
    }
}
