using System;
using Content.Shared.DoAfter;
using Content.Shared.Tools;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.LongMarch;

[RegisterComponent, NetworkedComponent]
public sealed partial class MarchBarricadeComponent : Component
{
    /// <summary>Fixed sections have no movable fixture. A gate is raised while its fixture is hard.</summary>
    [DataField] public string? GateFixture;
    [DataField(required: true)] public TimeSpan SalvageTime;
    [DataField(required: true)] public ProtoId<ToolQualityPrototype> SalvageTool;

    public DoAfterId? Salvage;
}

[Serializable, NetSerializable]
public enum MarchGateVisuals : byte
{
    Lowered,
}

[Serializable, NetSerializable]
public sealed partial class MarchSalvageDoAfterEvent : SimpleDoAfterEvent;
