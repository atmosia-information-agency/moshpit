using Content.Moshpit.Shared.Audio;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Client.Audio;

public sealed partial class MachineUiSoundSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MachineUiOpenedEvent>(_ => _ui.ClickSound());
    }
}
