using Content.Shared.Access;
using Content.Shared.Access.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Shared.SpaceBlock;

/// <summary>Airlock access follows the active player through respawns, without a station ID.</summary>
public sealed partial class SpaceBlockAccessSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, GetAccessTagsEvent>(OnGetAccess);
    }

    public static ProtoId<AccessLevelPrototype>? TeamAccess(SpaceBlockPlayerComponent player)
    {
        if (player.Watching || player.Team is not { } team)
            return null;

        return team == SpaceBlockTeam.Red ? "SpaceBlockRed" : "SpaceBlockBlue";
    }

    private void OnGetAccess(Entity<SpaceBlockPlayerComponent> player, ref GetAccessTagsEvent args)
    {
        if (TeamAccess(player.Comp) is { } access)
            args.Tags.Add(access);
    }
}
