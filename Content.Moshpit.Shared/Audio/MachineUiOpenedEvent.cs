using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Audio;

/// <summary>Sent only to the actor whose machine interface just opened on the server.</summary>
[Serializable, NetSerializable]
public sealed class MachineUiOpenedEvent : EntityEventArgs;
