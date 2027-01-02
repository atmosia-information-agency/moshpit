using Content.Moshpit.Shared.Emoting;
using Content.Shared.Chat;
using Content.Shared.Emoting;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.Emoting;

public sealed partial class EmoteAnimationSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnEmote(Entity<EmotingComponent> speaker, ref EmoteEvent args)
    {
        if (args.Emote.Animation != null)
            RaiseNetworkEvent(new AnimateEmoteEvent(args.Source, args.Emote.ID), Filter.Pvs(speaker.Owner));
    }
}
