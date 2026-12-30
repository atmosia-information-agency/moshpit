using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Radio;

/// <summary>Give an implanted transmitter priority over worn headsets on its channels.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class PrimaryRadioComponent : Component
{
    [DataField(required: true), AutoNetworkedField] public ProtoId<RadioChannelPrototype> Channel;
}

public sealed partial class PrimaryRadioSystem : EntitySystem
{
    [Dependency] private SharedRadioSystem _radio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrimaryRadioComponent, GetDefaultRadioChannelEvent>(OnGetDefault);
        SubscribeLocalEvent<PrimaryRadioComponent, EntitySpokeEvent>(OnSpeak, before: [typeof(SharedHeadsetSystem)]);
        SubscribeLocalEvent<HeadsetComponent, RadioReceiveAttemptEvent>(OnHeadsetReceiveAttempt);
    }

    private void OnGetDefault(EntityUid uid, PrimaryRadioComponent player, GetDefaultRadioChannelEvent args)
    {
        if (HasComp<IntrinsicRadioTransmitterComponent>(uid))
            args.Channel = player.Channel.Id;
    }

    private void OnSpeak(EntityUid uid, PrimaryRadioComponent player, EntitySpokeEvent args)
    {
        // A headset can consume Common before the telecom-exempt transmitter gets a turn.
        if (args.Channel == null || !HasComp<WearingHeadsetComponent>(uid) ||
            !TryComp<IntrinsicRadioTransmitterComponent>(uid, out var radio) || !radio.Channels.Contains(args.Channel.ID))
            return;

        _radio.SendRadioMessage(uid, args.Message, args.Channel, uid);
        args.Channel = null;
    }

    private void OnHeadsetReceiveAttempt(Entity<HeadsetComponent> headset, ref RadioReceiveAttemptEvent args)
    {
        // Do not relay a second copy of channels already delivered directly to the wearer.
        var wearer = Transform(headset).ParentUid;
        if (HasComp<PrimaryRadioComponent>(wearer) && TryComp<ActiveRadioComponent>(wearer, out var radio) &&
            radio.Channels.Contains(args.Channel.ID))
            args.Cancelled = true;
    }
}
