using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.Conditions;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Maps;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[DataDefinition]
public sealed partial class WreckProfile
{
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public Compartment Room = default!;
    [DataField(required: true)] public ProtoId<ContentTileDefinition> Stripe;
    [DataField(required: true)] public WreckCargo[] Cargo = [];
    [DataField(required: true)] public EntityTableSelector Extras = default!;
    [DataField(required: true)] public EntProtoId[] Supplies = [];
    [DataField(required: true)] public EntProtoId[] Rare = [];
    [DataField] public int Guards = 1;

    public int GuardCount(WreckHull hull) => checked(Guards + hull.ExtraGuards);
}

[DataDefinition]
public sealed partial class WreckCargo
{
    [DataField(required: true)] public EntProtoId Item;
    [DataField] public float Chance = 1;
    [DataField] public int? Min;
    [DataField] public int? Max;

    // Omitting both bounds leaves the spawned prototype's count alone, even for stacks.
    public (int Min, int Max)? CountRange => Min == null && Max == null ? null : (Min ?? 1, Max ?? 1);

    public void Validate(string owner)
    {
        if (Chance is not (>= 0 and <= 1) ||
            CountRange is { } range && (range.Min < 1 || range.Max < range.Min || range.Max == int.MaxValue))
            throw new InvalidOperationException($"Invalid {Item} cargo chance or range for {owner}.");
    }
}

[DataDefinition]
public sealed partial class WreckLoot
{
    [DataField(required: true)] public int JackpotPercent;
    [DataField(required: true)] public int RarePercent;
    [DataField(required: true)] public int CanisterPercent;
    [DataField(required: true)] public RoomTheme CanisterTheme;
    [DataField(required: true)] public int PackedPerWorkshop;
    [DataField(required: true)] public int LoosePerWorkshop;
    [DataField(required: true)] public float ProfileSupplyFraction;
    [DataField(required: true)] public EntProtoId[] Common = [];
    [DataField(required: true)] public EntProtoId[] Jackpots = [];
    [DataField(required: true)] public EntProtoId[] Canisters = [];

    public void Validate(IEnumerable<WreckProfile> profiles)
    {
        if (JackpotPercent is < 0 or > 100 || RarePercent < 0 || RarePercent > 100 - JackpotPercent ||
            CanisterPercent is < 0 or > 100 || JackpotPercent > 0 && Jackpots.Length == 0 ||
            CanisterPercent > 0 && Canisters.Length == 0)
            throw new InvalidOperationException("Invalid SpaceBlock wreck bonus or canister odds or empty loot pool.");
        if (PackedPerWorkshop < 0 || LoosePerWorkshop < 0 || ProfileSupplyFraction is not (>= 0 and <= 1))
            throw new InvalidOperationException("Invalid SpaceBlock workshop supply counts or profile fraction.");
        foreach (var profile in profiles)
        {
            if (RarePercent > 0 && profile.Rare.Length == 0)
                throw new InvalidOperationException($"Missing rare loot for {profile.Name}.");
            foreach (var cargo in profile.Cargo)
                cargo.Validate(profile.Name.Id);
        }
    }

    public (EntProtoId? Bonus, EntProtoId? Canister) Roll(WreckProfile profile, int seed)
    {
        // Keep the bonus roll independent of the hull rotation drawn from the same site seed.
        var random = new Random(HashCode.Combine(seed, 1));
        var tier = random.Next(100);
        EntProtoId? canister = random.Next(100) < CanisterPercent
            ? Canisters[random.Next(Canisters.Length)]
            : (EntProtoId?) null;
        EntProtoId? bonus = null;
        if (tier < JackpotPercent)
            bonus = Jackpots[random.Next(Jackpots.Length)];
        else if (tier < JackpotPercent + RarePercent)
            bonus = profile.Rare[random.Next(profile.Rare.Length)];
        return (bonus, canister);
    }

    // Deal site-specific supplies first. Top up from the shared pool without repeating cargo or bundles.
    public EntProtoId[] RollSupplies(WreckProfile profile, int seed, int count, HashSet<EntProtoId> used)
    {
        if (count == 0)
            return [];
        if (count > profile.Supplies.Length + Common.Length)
            throw new InvalidOperationException($"Too few supplies for {profile.Name}.");
        var random = new Random(seed);
        var items = new EntProtoId[count];
        var next = 0;
        void Draw(EntProtoId[] pool, int limit)
        {
            if (next >= limit)
                return;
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

        Draw(profile.Supplies, (int) (count * ProfileSupplyFraction));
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
