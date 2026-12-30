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
    // A stack override, including one. Omit to deliver the item as its prototype defines it.
    [DataField] public int? Count;
    [DataField] public LocId? Name;
}

[Serializable, NetSerializable]
public sealed class SpaceBlockOrder(int index) : BoundUserInterfaceMessage
{
    public readonly int Index = index;
}

[Serializable, NetSerializable]
public sealed class SpaceBlockStock(int points, int capacity, double? secondsPerPoint, SpaceBlockProduct[] products,
    EntProtoId? depositExample, int? exampleValue)
    : BoundUserInterfaceState
{
    public readonly int Points = points;
    public readonly int Capacity = capacity;
    public readonly double? SecondsPerPoint = secondsPerPoint;
    public readonly EntProtoId? DepositExample = depositExample;
    public readonly int? ExampleValue = exampleValue;
    public readonly SpaceBlockProduct[] Products = products;
}
