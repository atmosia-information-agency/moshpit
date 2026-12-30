using System;
using Content.Moshpit.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.Audio;

[RegisterComponent]
public sealed partial class MachineUiSoundComponent : Component
{
    [DataField(required: true)] public Enum Key = default!;
}

public sealed partial class MachineUiSoundSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MachineUiSoundComponent, BoundUIOpenedEvent>(OnOpen);
    }

    private void OnOpen(Entity<MachineUiSoundComponent> machine, ref BoundUIOpenedEvent args)
    {
        // Client window creation can repeat while reconciling a predicted close.
        if (args.UiKey.Equals(machine.Comp.Key) && TryComp<ActorComponent>(args.Actor, out var actor))
            RaiseNetworkEvent(new MachineUiOpenedEvent(), actor.PlayerSession.Channel);
    }
}
