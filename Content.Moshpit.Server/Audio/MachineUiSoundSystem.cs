using Content.Moshpit.Shared.Audio;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Lathe;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.Audio;

public sealed partial class MachineUiSoundSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<UserInterfaceComponent, BoundUIOpenedEvent>(OnOpen);
    }

    private void OnOpen(Entity<UserInterfaceComponent> machine, ref BoundUIOpenedEvent args)
    {
        // Client window creation can repeat while reconciling a predicted close.
        if (args.UiKey is LatheUiKey.Key or SpaceBlockHubUiKey.Key && TryComp<ActorComponent>(args.Actor, out var actor))
            RaiseNetworkEvent(new MachineUiOpenedEvent(), actor.PlayerSession.Channel);
    }
}
