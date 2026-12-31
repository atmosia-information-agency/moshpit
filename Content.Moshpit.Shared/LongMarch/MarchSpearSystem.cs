using System.IO;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.LongMarch;

[RegisterComponent, NetworkedComponent]
public sealed partial class MarchSpearComponent : Component, ISerializationHooks
{
    [DataField(required: true)] public float Reach;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Reach is not (> 0 and <= SharedInteractionSystem.MaxRaycastRange))
            throw new InvalidDataException("Invalid Long March spear reach.");
    }
}

public sealed partial class MarchSpearSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnReach(Entity<MarchSpearComponent> spear, ref GetMeleeReachEvent args)
    {
        if (!TryComp<LongMarchStatusComponent>(args.User, out var explorer) || explorer.Waiting ||
            !TryComp<WieldableComponent>(spear, out var grip) || !grip.Wielded)
            return;

        args.CenterRange = spear.Comp.Reach;
        if (args.Light)
            args.LightIgnore = IgnoreOneSection();
    }

    private SharedInteractionSystem.Ignored IgnoreOneSection()
    {
        // The ray may encounter more than one fixture belonging to the same section.
        EntityUid? crossed = null;
        return uid => HasComp<MarchBarricadeComponent>(uid) && (crossed ??= uid) == uid;
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<MarchSpearComponent> spear, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && HasComp<LongMarchStatusComponent>(args.Examiner))
            args.PushText(Loc.GetString("long-march-spear-reach", ("range", spear.Comp.Reach)));
    }
}
