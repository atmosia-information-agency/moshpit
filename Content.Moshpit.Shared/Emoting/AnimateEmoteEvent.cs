using System;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Emoting;

/// <summary>One accepted emote. Don't replay it when someone later enters view.</summary>
[Serializable, NetSerializable]
public sealed class AnimateEmoteEvent(NetEntity source, ProtoId<EmotePrototype> emote) : EntityEventArgs
{
    public readonly NetEntity Source = source;
    public readonly ProtoId<EmotePrototype> Emote = emote;
}
