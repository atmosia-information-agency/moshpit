using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;

namespace Content.Moshpit.Shared.ButtonRace;

/// <summary>Marks a player body entered in the current race.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ButtonRaceRunnerComponent : Component;
