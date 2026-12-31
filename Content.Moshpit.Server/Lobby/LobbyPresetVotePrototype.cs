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
        if (Presets.Length < 2 || Presets.Distinct().Count() != Presets.Length)
            throw new InvalidDataException($"Lobby vote {ID} needs at least two distinct presets.");
    }
}
