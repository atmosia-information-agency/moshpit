using System;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>Publish the same match snapshot to a player's current body, camera or ghost.</summary>
public sealed partial class SpaceBlockStatusSystem : EntitySystem
{
    public void Refresh(SpaceBlockRuleComponent match, EntityUid uid, TimeSpan? respawnAt = null)
    {
        var status = EnsureComp<SpaceBlockStatusComponent>(uid);
        if (Comp<SpaceBlockPlayerComponent>(uid).Team is { } team)
            status.HomeIntegrity = match.Base(team).Integrity;
        status.RedLost = match.Red.Lost;
        status.BlueLost = match.Blue.Lost;
        status.Deadline = match.Deadline;
        status.RespawnAt = respawnAt;
        Dirty(uid, status);
    }
}
