using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.Conditions;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[DataDefinition]
public sealed partial class WreckProfile
{
    [DataField(required: true)] public string Name = string.Empty;
    [DataField(required: true)] public Compartment Room = default!;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Stripe;
    [DataField(required: true)] public WreckCargo[] Cargo = [];
    [DataField(required: true)] public EntityTableSelector Extras = default!;
    [DataField(required: true)] public EntProtoId[] Supplies = [];
    [DataField(required: true)] public EntProtoId[] Rare = [];
    [DataField] public int Guards = 1;

    public int GuardCount(WreckSize size) => Guards + (size switch
    {
        WreckSize.Flagship => 5,
        WreckSize.Large => 2,
        _ => 0,
    });
}

[DataDefinition]
public sealed partial class WreckCargo
{
    [DataField(required: true)] public EntProtoId Item;
    [DataField] public int Min = 1;
    [DataField] public int Max = 1;
}

[DataDefinition]
public sealed partial class WreckLoot
{
    [DataField(required: true)] public EntProtoId[] Common = [];
    [DataField(required: true)] public EntProtoId[] Jackpots = [];
    [DataField(required: true)] public EntProtoId[] Canisters = [];

    public (EntProtoId? Bonus, EntProtoId? Canister) Roll(WreckProfile profile, int seed)
    {
        var random = new Random(seed);
        var tier = random.Next(100);
        EntProtoId? canister = random.Next(2) == 0 ? Canisters[random.Next(Canisters.Length)] : (EntProtoId?) null;
        EntProtoId? bonus = tier switch
        {
            < 3 => Jackpots[random.Next(Jackpots.Length)],
            < 28 => profile.Rare[random.Next(profile.Rare.Length)],
            _ => (EntProtoId?) null,
        };
        return (bonus, canister);
    }

    // Deal site-specific supplies first. Top up from the shared pool without repeating cargo or bundles.
    public EntProtoId[] RollSupplies(WreckProfile profile, int seed, int count, HashSet<EntProtoId> used)
    {
        if (count == 0)
            return [];
        var random = new Random(seed);
        var items = new EntProtoId[count];
        var next = 0;
        void Draw(EntProtoId[] pool, int limit)
        {
            var deck = (EntProtoId[]) pool.Clone();
            random.Shuffle(deck);
            foreach (var item in deck)
            {
                if (!used.Add(item))
                    continue;
                items[next++] = item;
                if (next == limit)
                    break;
            }
        }

        Draw(profile.Supplies, count / 4);
        Draw(Common, count);
        if (next < count)
            throw new InvalidOperationException($"Too few distinct supplies for {profile.Name}.");
        random.Shuffle(items);
        return items;
    }

    public static IEnumerable<List<EntProtoId>> RollExtras(EntityTableSystem tables, WreckProfile profile, int seed, int caches)
    {
        var random = new RobustRandom();
        random.SetSeed(seed);
        var used = new HashSet<EntProtoId>();
        var context = new EntityTableContext
        {
            { ExcludeEntitiesFromContextCondition.EntitiesToExclude, used },
            { EntityTableSelector.AdditionalConditionsKey, [new ExcludeEntitiesFromContextCondition()] },
        };

        // Bundles in a profile have disjoint contents, so excluding their items removes whole bundles.
        for (var i = 0; i < caches; i++)
        {
            var bundle = new List<EntProtoId>(tables.GetSpawns(profile.Extras, random, context));
            used.UnionWith(bundle);
            yield return bundle;
        }
    }
}
