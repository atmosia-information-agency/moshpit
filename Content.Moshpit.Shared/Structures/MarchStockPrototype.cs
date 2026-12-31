using System.Collections.Generic;
using System.IO;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Item;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Structures;

[Prototype]
public sealed partial class MarchStockPrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public MarchWardrobe? Wardrobe;
    [DataField] public int CommonRolls;
    [DataField] public double CommonChance;
    [DataField(required: true)] public int Rolls;
    [DataField(required: true)] public double BaseChance;
    [DataField(required: true)] public double IsolatedChance;
    [DataField(required: true)] public int SmallRoomArea;
    [DataField(required: true)] public int IsolationRadius;
    [DataField(required: true)] public double IsolationWeight;
    [DataField(required: true)] public ProtoId<ItemSizePrototype> MaxItemSize;
    [DataField(required: true)] public int MaxStack;
    [DataField] public HashSet<EntProtoId<StackComponent>> PreserveStacks = new();
    [DataField(required: true)] public Dictionary<EntProtoId, MarchStockPool> Fixtures = new();

    void ISerializationHooks.AfterDeserialization()
    {
        if (CommonRolls < 0 || CommonChance is not (>= 0 and <= 1) ||
            Rolls <= 0 || SmallRoomArea <= 0 || MaxStack <= 0 || IsolationRadius <= 0 ||
            IsolationWeight is not (>= 0 and <= 1) || BaseChance is not (>= 0 and <= 1) ||
            IsolatedChance is not (>= 0 and <= 1) || IsolatedChance < BaseChance)
            throw new InvalidDataException($"Invalid stock quantities or chances on {ID}.");
        foreach (var (fixture, pool) in Fixtures)
        {
            var catalogue = pool.Filled != null || pool.Extras.Length != 0 || pool.Common.Length != 0;
            if (!double.IsFinite(pool.ExtraChanceMultiplier) || pool.ExtraChanceMultiplier < 1 ||
                pool.ExtraChanceMultiplier > 1 && pool.Extras.Length == 0)
                throw new InvalidDataException($"Invalid extra chance multiplier for {fixture} on {ID}.");
            if (pool.Cache is { } cache && (cache.Chance is not (>= 0 and <= 1) || cache.Stacks.Length == 0))
                throw new InvalidDataException($"Invalid material cache for {fixture} on {ID}.");
            if (pool.ClothingChance is not (>= 0 and <= 1) || pool.ClothingChance > 0 && Wardrobe == null)
                throw new InvalidDataException($"Invalid clothing draw for {fixture} on {ID}.");
            var room = catalogue || pool.Cache != null || pool.Bonus != null || pool.ClothingChance > 0;
            if (room == (pool.Contents != null))
                throw new InvalidDataException($"Choose fixed contents or a room catalogue for {fixture} on {ID}.");
        }
    }
}

[DataDefinition]
public sealed partial class MarchStockPool
{
    [DataField] public EntityTableSelector? Contents;
    [DataField] public EntityTableSelector? Bonus;
    /// <summary>Optional last draw after either fixed contents or the room catalogue.</summary>
    [DataField] public EntityTableSelector? Supplement;
    [DataField] public double ClothingChance;
    [DataField] public MarchMaterialCache? Cache;
    [DataField] public EntProtoId<EntityTableContainerFillComponent>? Filled;
    [DataField] public EntProtoId<ItemComponent>[] Extras = [];
    /// <summary>Boost each extra's chance of appearing once without replacing the main finds.</summary>
    [DataField] public double ExtraChanceMultiplier = 1;
    [DataField] public EntProtoId<ItemComponent>[] Common = [];
}

[DataDefinition]
public sealed partial class MarchMaterialCache
{
    [DataField(required: true)] public double Chance;
    [DataField(required: true)] public EntProtoId<StackComponent>[] Stacks = [];
}

[DataDefinition]
public sealed partial class MarchWardrobe : ISerializationHooks
{
    [DataField(required: true)] public EntProtoId<LatheComponent> Printer;
    [DataField(required: true)] public ProtoId<MaterialPrototype> PremiumMaterial;
    [DataField(required: true)] public double PremiumWeight;
    [DataField] public EntProtoId<ClothingComponent>[] Extras = [];

    void ISerializationHooks.AfterDeserialization()
    {
        if (PremiumWeight is not (> 0 and <= 1))
            throw new InvalidDataException("Invalid premium clothing weight.");
    }
}
