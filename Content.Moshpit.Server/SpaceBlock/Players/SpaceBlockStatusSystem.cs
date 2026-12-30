using System;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>Publish the same match snapshot to a player's current body, camera or ghost.</summary>
public sealed partial class SpaceBlockStatusSystem : EntitySystem
{
    public void ClearPlayers()
    {
        // Surviving bodies still need their team tag for programmed doors. Spectator restrictions end here.
        var players = AllEntityQuery<SpaceBlockStatusComponent>();
        while (players.MoveNext(out var uid, out var status))
        {
            if (TryComp<SpaceBlockPlayerComponent>(uid, out var player) && player.Watching)
                RemComp(uid, player);
            RemCompDeferred(uid, status);
        }
    }

    public void Refresh(SpaceBlockRuleComponent match, EntityUid uid, TimeSpan? respawnAt = null)
    {
        var status = EnsureComp<SpaceBlockStatusComponent>(uid);
        if (Comp<SpaceBlockPlayerComponent>(uid).Team is { } team)
            status.HomeIntegrity = match.Base(team).Integrity;
        status.Guide = match.Guide;
        status.RedLost = match.Red.Lost;
        status.BlueLost = match.Blue.Lost;
        status.Deadline = match.Deadline;
        status.RespawnAt = respawnAt;
        Dirty(uid, status);
    }
}
