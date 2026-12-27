using Robust.Shared.Configuration;

namespace Content.Moshpit.Server.SpaceBlock;

[CVarDefs]
public sealed class SpaceBlockCVars
{
    /// <summary>Anchor both starting grids at round start. Wrecks and player-built grids remain mobile.</summary>
    public static readonly CVarDef<bool> FixedBases =
        CVarDef.Create("spaceblock.fixed_bases", false, CVar.SERVERONLY);
}
