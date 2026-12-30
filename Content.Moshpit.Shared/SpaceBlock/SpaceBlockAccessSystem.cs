using Content.Shared.Access;
using Content.Shared.Access.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Shared.SpaceBlock;

/// <summary>Airlock access follows the active player through respawns, without a station ID.</summary>
public sealed partial class SpaceBlockAccessSystem : EntitySystem
{
    public static ProtoId<AccessLevelPrototype>? TeamAccess(SpaceBlockPlayerComponent player)
    {
        return player.Watching || player.Team == null ? null : player.Access;
    }

    [SubscribeLocalEvent]
    private void OnGetAccess(Entity<SpaceBlockPlayerComponent> player, ref GetAccessTagsEvent args)
    {
        if (TeamAccess(player.Comp) is { } access)
            args.Tags.Add(access);
    }
}
