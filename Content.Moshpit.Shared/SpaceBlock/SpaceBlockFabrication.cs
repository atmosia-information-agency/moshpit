using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.SpaceBlock;

[Serializable, NetSerializable]
public enum SpaceBlockHubUiKey : byte
{
    Key,
}

[DataDefinition, Serializable, NetSerializable]
public sealed partial class SpaceBlockProduct
{
    [DataField(required: true)] public EntProtoId Item;
    [DataField(required: true)] public int Cost;
    [DataField] public int Count = 1;
    [DataField] public LocId? Name;
}

[Serializable, NetSerializable]
public sealed class SpaceBlockOrder(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

[Serializable, NetSerializable]
public sealed class SpaceBlockStock(int steel, int capacity, double secondsPerSheet, SpaceBlockProduct[] products)
    : BoundUserInterfaceState
{
    public readonly int Steel = steel;
    public readonly int Capacity = capacity;
    public readonly double SecondsPerSheet = secondsPerSheet;
    public readonly SpaceBlockProduct[] Products = products;
}
