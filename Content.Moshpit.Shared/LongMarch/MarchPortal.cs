using System;
using Content.Shared.DoAfter;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.LongMarch;

[Serializable, NetSerializable]
public enum MarchPortalVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum MarchPortalState : byte
{
    Packed,
    Ready,
    Active,
    Cooling,
}

[Serializable, NetSerializable]
public sealed partial class DeployMarchPortalEvent : DoAfterEvent
{
    public NetCoordinates Center;

    public DeployMarchPortalEvent(NetCoordinates center) => Center = center;

    public override DoAfterEvent Clone() => new DeployMarchPortalEvent(Center);
}

[Serializable, NetSerializable]
public sealed partial class FoldMarchPortalEvent : SimpleDoAfterEvent;
