using Content.Shared.Access.Components;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Shared.SpaceBlock;

/// <summary>Airlock access follows the active player through respawns, without a station ID.</summary>
public sealed partial class SpaceBlockAccessSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, GetAccessTagsEvent>(OnGetAccess);
    }

    private void OnGetAccess(Entity<SpaceBlockPlayerComponent> player, ref GetAccessTagsEvent args)
    {
        if (!player.Comp.Watching && player.Comp.Team is { } team)
            args.Tags.Add(team == SpaceBlockTeam.Red ? "SpaceBlockRed" : "SpaceBlockBlue");
    }
}
