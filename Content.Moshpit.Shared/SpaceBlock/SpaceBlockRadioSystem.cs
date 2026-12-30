using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Shared.SpaceBlock;

/// <summary>Keep the team implant primary even when a player puts on a headset.</summary>
public sealed partial class SpaceBlockRadioSystem : EntitySystem
{
    [Dependency] private SharedRadioSystem _radio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, GetDefaultRadioChannelEvent>(OnGetDefault);
        SubscribeLocalEvent<SpaceBlockPlayerComponent, EntitySpokeEvent>(OnSpeak, before: [typeof(SharedHeadsetSystem)]);
        SubscribeLocalEvent<HeadsetComponent, RadioReceiveAttemptEvent>(OnHeadsetReceiveAttempt);
    }

    private void OnGetDefault(EntityUid uid, SpaceBlockPlayerComponent player, GetDefaultRadioChannelEvent args)
    {
        if (!player.Watching && player.Team is { } team && HasComp<IntrinsicRadioTransmitterComponent>(uid))
            args.Channel = team == SpaceBlockTeam.Red ? "SpaceBlockRedTeam" : "SpaceBlockBlueTeam";
    }

    private void OnSpeak(EntityUid uid, SpaceBlockPlayerComponent player, EntitySpokeEvent args)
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
        if (HasComp<SpaceBlockPlayerComponent>(wearer) && TryComp<ActiveRadioComponent>(wearer, out var radio) &&
            radio.Channels.Contains(args.Channel.ID))
            args.Cancelled = true;
    }
}
