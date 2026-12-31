using System;
using System.Collections.Generic;
using System.IO;
using Content.Shared.DoAfter;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.LongMarch;

[Serializable, NetSerializable]
public sealed partial class LongMarchFoldMachineEvent : SimpleDoAfterEvent;

/// <summary>Only single-tile equipment with known idle and disconnection behavior can travel.</summary>
[Prototype]
public sealed partial class LongMarchFoldingPrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public EntProtoId<LongMarchMachineKitComponent> Kit;
    [DataField(required: true)] public HashSet<EntProtoId> Machines = new();
    [DataField(required: true)] public TimeSpan Delay;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Delay <= TimeSpan.Zero)
            throw new InvalidDataException($"{ID} must have a positive machine folding delay.");
    }
}

[RegisterComponent]
public sealed partial class LongMarchMachineKitComponent : Component
{
    public ContainerSlot Slot = default!;
    [DataField] public Angle Facing;
    [DataField] public bool Ambience;
}
