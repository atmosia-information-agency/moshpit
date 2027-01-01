using Robust.Shared.Configuration;

namespace Content.Moshpit.Server.LongMarch;

[CVarDefs]
public sealed class LongMarchCVars
{
    /// <summary>Set a nonzero seed to replay the same building and extraction direction.</summary>
    public static readonly CVarDef<int> Seed = CVarDef.Create("longmarch.seed", 0, CVar.SERVERONLY);

    public static readonly CVarDef<int> Day =
        CVarDef.Create("longmarch.day_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> Night =
        CVarDef.Create("longmarch.night_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> ChargeTime =
        CVarDef.Create("longmarch.charge_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> Distance =
        CVarDef.Create("longmarch.extraction_distance", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> ReconnectGrace =
        CVarDef.Create("longmarch.reconnect_grace_seconds", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> SafeSections =
        CVarDef.Create("longmarch.safe_sections", -1, CVar.SERVERONLY);

    public static readonly CVarDef<int> RampDistance =
        CVarDef.Create("longmarch.ramp_distance", -1, CVar.SERVERONLY);

    public static readonly CVarDef<float> ExtractionMultiplier =
        CVarDef.Create("longmarch.encounter_multiplier_at_extraction", -1f, CVar.SERVERONLY);
}
