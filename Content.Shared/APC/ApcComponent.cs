using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared.APC;

/// <summary>
/// A wall-mounted battery bank and breaker for stepping down MV to LV power.
/// The APC's battery discharges into the LV net through the entity's ApcPowerProvider.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class ApcComponent : Component
{
    [DataField]
    public SoundSpecifier OnReceiveMessageSound = new SoundPathSpecifier("/Audio/Machines/machine_switch.ogg");

    public ApcChargeState LastChargeState;
    public TimeSpan? LastChargeStateTime;

    public ApcExternalPowerState LastExternalState;

    public ApcChannelState LastChannelState;

    /// <summary>
    /// Time the ui was last updated automatically.
    /// Done after every <see cref="VisualsChangeDelay"/> to show the latest load.
    /// If charge state changes it will be instantly updated.
    /// </summary>
    public TimeSpan LastUiUpdate;

    /// <summary>
    /// If true, the breaker is active, and the APC can deliver power.
    /// </summary>
    [DataField("enabled"), AutoNetworkedField]
    public bool MainBreakerEnabled = true;

    /// <summary>
    /// APC state needs to always be updated after first processing tick.
    /// </summary>
    public bool NeedStateUpdate;

    public const float HighPowerThreshold = 0.9f;
    public static readonly TimeSpan VisualsChangeDelay = TimeSpan.FromSeconds(1);
}
