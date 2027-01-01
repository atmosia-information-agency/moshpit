using Robust.Shared.Configuration;

namespace Content.Moshpit.Server.SpaceBlock;

[CVarDefs]
public sealed class SpaceBlockCVars
{
    /// <summary>Anchor both starting grids at round start. Wrecks and player-built grids remain mobile.</summary>
    public static readonly CVarDef<bool> FixedBases =
        CVarDef.Create("spaceblock.fixed_bases", true, CVar.SERVERONLY);

    public static readonly CVarDef<int> RespawnDelay =
        CVarDef.Create("spaceblock.respawn_delay_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> ReconnectGrace =
        CVarDef.Create("spaceblock.reconnect_grace_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> LastStand =
        CVarDef.Create("spaceblock.last_stand_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> SuddenDeath =
        CVarDef.Create("spaceblock.sudden_death_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<float> RosterGapCompensation =
        CVarDef.Create("spaceblock.roster_gap_compensation", -1f, CVar.SERVERONLY);

    public static readonly CVarDef<float> MaxRosterBonus =
        CVarDef.Create("spaceblock.max_roster_bonus", -1f, CVar.SERVERONLY);
}
