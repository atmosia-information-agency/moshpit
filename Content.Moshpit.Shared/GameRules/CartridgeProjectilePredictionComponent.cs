using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Shared.GameRules;

/// <summary>Public, priority-resolved replacements for cartridges the client creates during prediction.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CartridgeProjectilePredictionComponent : Component
{
    [AutoNetworkedField] public Dictionary<EntProtoId, EntProtoId> Replacements = new();
}
