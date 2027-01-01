using System;
using Robust.Shared.Configuration;
using Robust.Shared.Log;

namespace Content.Moshpit.Server.GameRules;

/// <summary>Read once at rule start. A value of -1 leaves the preset's field untouched.</summary>
internal readonly struct RoundOverrides(IConfigurationManager config, ISawmill log)
{
    public TimeSpan Seconds(CVarDef<int> key, TimeSpan preset, bool allowZero = false)
    {
        return Integer(key, allowZero ? 0 : 1) is { } seconds ? TimeSpan.FromSeconds(seconds) : preset;
    }

    public int? Integer(CVarDef<int> key, int min = 0, int max = int.MaxValue)
    {
        var value = config.GetCVar(key);
        if (value == -1)
            return null;
        if (value >= min && value <= max)
            return value;

        var range = max == int.MaxValue ? $"at least {min}" : $"{min} to {max}";
        log.Warning($"Ignoring {key.Name}={value}. Expected {range} or -1.");
        return null;
    }

    public double Factor(CVarDef<float> key, double preset)
    {
        var value = config.GetCVar(key);
        if (value == -1)
            return preset;
        if (float.IsFinite(value) && value >= 0)
            return value;

        log.Warning($"Ignoring {key.Name}={value}. Expected a finite nonnegative factor or -1.");
        return preset;
    }
}
