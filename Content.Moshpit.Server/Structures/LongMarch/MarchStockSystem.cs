using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Clothing.Components;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Item;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Lock;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.Structures.LongMarch;

public sealed partial class MarchStockSystem : EntitySystem
{
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedStackSystem _stacks = default!;

    // Recipe packs are shared across containers. Rebuild only when the prototypes change.
    private readonly Dictionary<MarchWardrobe, (List<EntProtoId> Ordinary, List<EntProtoId> Premium)> _clothing = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _clothing.Clear());
    }

    public IReadOnlyList<EntityUid> Fill(EntityUid container, EntProtoId fixture, MarchStockPrototype stock,
        int seed, Vector2i cell, MarchPlan planner)
    {
        if (!stock.Fixtures.TryGetValue(fixture, out var pool))
            return [];

        // There are no department IDs here. Unlock() would spawn a sound child on the paused map.
        if (RemComp<LockComponent>(container))
            _appearance.SetData(container, LockVisuals.Locked, false);

        var slot = SharedEntityStorageSystem.ContainerName;
        if (!TryComp(container, out EntityStorageComponent? locker))
        {
            if (!HasComp<StorageComponent>(container))
                throw new InvalidOperationException($"{stock.ID}: {fixture} has no storage.");
            slot = StorageComponent.ContainerId;
        }

        var stockSeed = unchecked((seed ^ 0x1e67d9b) + cell.X * 73856093 + cell.Y * 19349663);
        var random = new RobustRandom();
        random.SetSeed(stockSeed);
        var items = new List<EntityUid>();
        var maxSize = ProtoMan.Index(stock.MaxItemSize);
        if (pool.Contents != null)
        {
            // Emergency gear includes bulky suits and full inflatable stacks.
            foreach (var item in _tables.GetSpawns(pool.Contents, random))
                Insert(item, keepStack: true, allowBulky: true);
            return Finish();
        }

        // Roll the room's original finds first. Mundane supplies only use remaining space,
        // so adding clothing or scrap doesn't dilute the catalogue or displace a rare find.
        var chance = planner.StockChance(cell, stock);
        var finds = Roll(stock.Rolls, chance);
        if (pool.ExtraChanceMultiplier > 1)
        {
            // Even a zero-find container can get an extra. Keep the original stream for its other loot.
            var bonus = new RobustRandom();
            bonus.SetSeed(stockSeed ^ 0x25a3ce71);
            var candidates = Candidates(pool, finds > 0 ? random : bonus);
            var eligible = 0;
            foreach (var id in candidates)
            {
                if (Fits(id))
                    eligible++;
            }
            Draw(candidates, finds);
            var retry = ExtraRetryChance(stock.Rolls, chance, eligible, pool.ExtraChanceMultiplier);
            foreach (var extra in pool.Extras)
            {
                // Draw removes attempted items. Give each remaining extra just one retry.
                if (candidates.Remove(extra) && bonus.NextDouble() < retry)
                    Insert(extra);
            }
        }
        else if (finds > 0)
            Draw(Candidates(pool, random), finds);
        if (pool.Cache is { } cache && random.NextDouble() < cache.Chance)
            Insert(cache.Stacks[random.Next(cache.Stacks.Length)], keepStack: true);
        if (pool.Bonus != null)
        {
            foreach (var item in _tables.GetSpawns(pool.Bonus, random))
                Insert(item);
        }
        if (pool.ClothingChance > 0 && random.NextDouble() < pool.ClothingChance)
            Insert(Garment(stock.Wardrobe!, random), allowBulky: true);
        if (pool.Common.Length > 0)
        {
            var common = new List<EntProtoId>(pool.Common.Length);
            foreach (var id in pool.Common)
                common.Add(id);
            Draw(common, Roll(stock.CommonRolls, stock.CommonChance));
        }
        return Finish();

        IReadOnlyList<EntityUid> Finish()
        {
            // Use only leftover space and draws so existing seeded finds stay put.
            if (pool.Supplement != null)
            {
                foreach (var item in _tables.GetSpawns(pool.Supplement, random))
                    Insert(item);
            }
            return items;
        }

        int Roll(int rolls, double chance)
        {
            var count = 0;
            for (var i = 0; i < rolls; i++)
            {
                if (random.NextDouble() < chance)
                    count++;
            }
            return count;
        }

        void Draw(List<EntProtoId> candidates, int count)
        {
            var target = items.Count + count;
            while (items.Count < target && candidates.Count > 0)
                Insert(random.PickAndTake(candidates));
        }

        bool Fits(EntProtoId id, bool allowBulky = false) =>
            ProtoMan.Index(id).TryComp(out ItemComponent? item, Factory) && (allowBulky || ProtoMan.Index(item.Size) <= maxSize);

        void Insert(EntProtoId id, bool keepStack = false, bool allowBulky = false)
        {
            if (locker != null && (locker.Open || locker.Contents.ContainedEntities.Count >= locker.Capacity))
                return;
            if (!Fits(id, allowBulky))
                return;
            foreach (var existing in items)
            {
                if (MetaData(existing).EntityPrototype?.ID == id.Id)
                    return;
            }
            if (!TrySpawnInContainer(id, container, slot, out var child))
                return;
            if (!keepStack && TryComp(child.Value, out StackComponent? stack) && stack.Count > stock.MaxStack &&
                !stock.PreserveStacks.Contains(id.Id))
                _stacks.SetCount((child.Value, stack), stock.MaxStack);
            items.Add(child.Value);
        }
    }

    private static double ExtraRetryChance(int rolls, double chance, int choices, double multiplier)
    {
        if (choices == 0 || multiplier <= 1)
            return 0;

        // A distinct candidate's probability is the expected number of finds divided by the pool size.
        var probability = rolls * chance / choices;
        if (rolls > choices && chance < 1)
        {
            // The pool can run out. Subtract the expected fraction left over for each short draw.
            probability = 1;
            var mass = Math.Pow(1 - chance, rolls);
            for (var found = 0; found < choices; found++)
            {
                probability -= mass * (choices - found) / choices;
                mass *= (rolls - found) * chance / ((found + 1) * (1 - chance));
            }
        }

        // Solve probability + (1 - probability) * retry = probability * multiplier.
        return probability * multiplier >= 1 ? 1 : probability * (multiplier - 1) / (1 - probability);
    }

    private EntProtoId Garment(MarchWardrobe wardrobe, IRobustRandom random)
    {
        if (!_clothing.TryGetValue(wardrobe, out var pool))
        {
            // Multiple packs can offer the same garment. Prefer its cheapest recipe.
            var results = new Dictionary<EntProtoId, bool>();
            var printer = wardrobe.Printer.Get(ProtoMan, Factory);
            Add(printer.StaticPacks);
            Add(printer.DynamicPacks);
            if (ProtoMan.Index(wardrobe.Printer).TryComp(out EmagLatheRecipesComponent? emag, Factory))
            {
                Add(emag.EmagStaticPacks);
                Add(emag.EmagDynamicPacks);
            }
            foreach (var extra in wardrobe.Extras)
                results.TryAdd(extra, false);
            if (results.Count == 0)
                throw new InvalidOperationException($"No wearable outputs for {wardrobe.Printer}.");
            pool = (new List<EntProtoId>(), new List<EntProtoId>());
            foreach (var (id, premium) in results)
                (premium ? pool.Premium : pool.Ordinary).Add(id);
            // Recipes are sets. Keep the same draw order after a restart.
            pool.Ordinary.Sort(Compare);
            pool.Premium.Sort(Compare);
            _clothing.Add(wardrobe, pool);

            static int Compare(EntProtoId a, EntProtoId b) => string.CompareOrdinal(a.Id, b.Id);

            void Add(List<ProtoId<LatheRecipePackPrototype>> packs)
            {
                foreach (var pack in packs)
                foreach (var recipe in ProtoMan.Index(pack).Recipes)
                {
                    var data = ProtoMan.Index(recipe);
                    if (data.Result is not { } id || !ProtoMan.Index(id).HasComp<ClothingComponent>(Factory))
                        continue;
                    results[id] = data.Materials.GetValueOrDefault(wardrobe.PremiumMaterial) > 0 &&
                                  results.GetValueOrDefault(id, true);
                }
            }
        }
        var total = pool.Ordinary.Count + pool.Premium.Count * wardrobe.PremiumWeight;
        return random.Pick(random.NextDouble() * total < pool.Ordinary.Count ? pool.Ordinary : pool.Premium);
    }

    private List<EntProtoId> Candidates(MarchStockPool pool, IRobustRandom random)
    {
        var candidates = new List<EntProtoId>();
        void Add(EntProtoId id)
        {
            if (!candidates.Contains(id))
                candidates.Add(id);
        }

        // Read only the ordinary fill. A crate can draw loose tools from a toolbox without spawning the kit.
        if (pool.Filled is { } filled)
        {
            IReadOnlyDictionary<string, EntityTableSelector> fills = filled.Get(ProtoMan, Factory).Containers;
            var slot = ProtoMan.Index(filled).HasComp<StorageComponent>(Factory)
                ? StorageComponent.ContainerId
                : SharedEntityStorageSystem.ContainerName;
            if (!fills.TryGetValue(slot, out var table))
                throw new InvalidOperationException($"Long March stock: {filled} has no fill for {slot}.");
            foreach (var id in _tables.GetSpawns(table, random))
                Add(id);
        }
        foreach (var extra in pool.Extras)
            Add(extra);
        return candidates;
    }
}
