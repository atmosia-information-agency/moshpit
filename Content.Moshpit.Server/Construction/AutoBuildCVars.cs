using Robust.Shared.Configuration;

namespace Content.Moshpit.Server.Construction;

[CVarDefs]
public sealed class AutoBuildCVars
{
    /// <summary>Maximum jobs per builder, including the active job. Nonpositive limits block new jobs.</summary>
    public static readonly CVarDef<int> QueueLimit =
        CVarDef.Create("quickbuild.queue_limit", 64, CVar.SERVERONLY);

    public static readonly CVarDef<int> PlacementWait =
        CVarDef.Create("quickbuild.placement_wait_seconds", 6, CVar.SERVERONLY);

    public static readonly CVarDef<int> ChoiceTimeout =
        CVarDef.Create("quickbuild.choice_timeout_seconds", 60, CVar.SERVERONLY);
}
