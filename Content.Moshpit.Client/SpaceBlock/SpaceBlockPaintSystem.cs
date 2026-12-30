using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed partial class SpaceBlockPaintSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPaintSprayerComponent, BeforeRangedInteractEvent>(OnSpray);
    }

    // The server applies the paint. Don't predict inserting the sprayer into the target.
    private void OnSpray(EntityUid uid, SpaceBlockPaintSprayerComponent sprayer, BeforeRangedInteractEvent args)
    {
        if (args.CanReach && args.Target != null && HasComp<SpaceBlockStatusComponent>(args.User) &&
            TryComp<SpaceBlockPlayerComponent>(args.User, out var player) && !player.Watching)
            args.Handled = true;
    }
}
