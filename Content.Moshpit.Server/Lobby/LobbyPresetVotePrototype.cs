using System.IO;
using System.Linq;
using Content.Shared.GameTicking.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.Lobby;

[Prototype]
public sealed partial class LobbyPresetVotePrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public ProtoId<GamePresetPrototype>[] Presets = [];

    void ISerializationHooks.AfterDeserialization()
    {
        // MsgVoteData encodes the option count in one byte.
        if (Presets.Length is < 2 or > byte.MaxValue || Presets.Distinct().Count() != Presets.Length)
            throw new InvalidDataException($"Lobby vote {ID} needs 2 to {byte.MaxValue} distinct presets.");
    }
}
