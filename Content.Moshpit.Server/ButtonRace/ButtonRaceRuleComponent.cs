using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.ButtonRace;

[RegisterComponent]
public sealed partial class ButtonRaceRuleComponent : Component
{
    [DataField]
    public TimeSpan TimeLimit = TimeSpan.FromSeconds(60);

    public string? Winner;
    public bool TimedOut;
}

[RegisterComponent]
public sealed partial class ButtonRaceGoalComponent : Component;
