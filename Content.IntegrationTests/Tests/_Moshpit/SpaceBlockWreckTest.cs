#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Moshpit.Shared.Structures;
using Content.Server.GameTicking;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Doors.Components;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Lock;
using Content.Shared.Prying.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using static Content.Moshpit.Server.SpaceBlock.SpaceBlockWreckField;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockWreckTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockWrecksComponent Sites => SEntMan.AllEntities<SpaceBlockWrecksComponent>().Single().Comp;
    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private EntityUid Player => Match.Members[Pair.Player!.UserId].Body!.Value;

    private void AssertGuardCount(UnvisitedWreck site)
    {
        var guards = SEntMan.AllEntities<WreckGuardComponent>().Count(e => e.Comp.Home.EntityId == site.Grid);
        Assert.That(guards, Is.EqualTo(site.Site.Guarded ? Sites.Wrecks[site.Site.Kind].GuardCount(site.Site.Size) : 0));
    }

    private async Task Start(bool longTrip = false)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            // Exercise unloading across many disjoint regions in a deliberately oversized arena.
            if (longTrip)
                Sites.Field.ArenaRadius = 10000;
        });
        await Pair.RunTicksSync(36);
    }

    [Test]
    public async Task ArenaReturnsPlayersAndShips()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        var physics = Server.System<SharedPhysicsSystem>();
        Vector2 direction = default;
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(field.ArenaRadius, Is.EqualTo(Vector2.Distance(field.RedStart, field.BlueStart)).Within(0.001f));
            foreach (var wreck in field.Loaded.Values)
            {
                var corner = Vector2.Abs(wreck.Site.Position - field.Armory) + new Vector2(wreck.Site.Width / 2f);
                Assert.That(corner.Length(), Is.LessThanOrEqualTo(field.ArenaRadius));
            }
            direction = Vector2.Normalize(field.RedStart - field.Armory);
            transform.SetWorldPosition(Player, field.Armory + direction * (field.ArenaRadius + 10));
            physics.SetLinearVelocity(Player, direction * 5);
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(Vector2.Distance(transform.GetWorldPosition(Player), field.Armory), Is.LessThan(field.ArenaRadius));
            Assert.That(Vector2.Dot(physics.GetMapLinearVelocity(Player), direction), Is.Negative);
            Assert.That(SComp<SpaceBlockStatusComponent>(Player).NearBoundary, Is.True);

            var ship = Match.Red.Grid;
            transform.SetCoordinates(Player, new EntityCoordinates(ship, Match.Red.SpawnPoints[0]));
            transform.SetWorldPosition(ship, field.Armory + direction * (field.ArenaRadius + 50));
            physics.SetLinearVelocity(ship, direction * 5);
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            var ship = Match.Red.Grid;
            var center = Vector2.Transform(SComp<PhysicsComponent>(ship).LocalCenter, transform.GetWorldMatrix(ship));
            Assert.That(Vector2.Distance(center, Sites.Field.Armory), Is.LessThan(Sites.Field.ArenaRadius));
            Assert.That(Vector2.Dot(physics.GetMapLinearVelocity(ship), direction), Is.Negative);
            Assert.That(SComp<TransformComponent>(Player).GridUid, Is.EqualTo(ship));
        });
    }

    [Test]
    public async Task HubPlacement()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            var transform = Server.System<SharedTransformSystem>();
            var red = transform.GetWorldPosition(Match.Red.Hub);
            var blue = transform.GetWorldPosition(Match.Blue.Hub);
            Assert.That(Vector2.Distance(red, field.RedStart), Is.LessThan(0.01f));
            Assert.That(Vector2.Distance(blue, field.BlueStart), Is.LessThan(0.01f));
            Assert.That(Vector2.Distance((red + blue) / 2, field.Armory), Is.LessThan(0.01f));

            var random = new RobustRandom();
            random.SetSeed(42);
            foreach (var layout in new[] { Match.Duel, Match.Small, Match.Standard })
            {
                var directions = new int[4];
                var laterals = new HashSet<float>();
                var oblique = 0;
                for (var i = 0; i < 10000; i++)
                {
                    var (center, offset) = SpaceBlockRuleSystem.RollHubPlacement(layout, random);
                    Assert.That(2 * offset.Length(), Is.InRange(layout.MinSeparation, layout.MaxSeparation));
                    var horizontal = Math.Abs(offset.X) > Math.Abs(offset.Y);
                    var along = horizontal ? offset.X : offset.Y;
                    var lateral = horizontal ? offset.Y : offset.X;
                    if (Math.Abs(lateral) > Math.Abs(along) / 2)
                        oblique++;

                    // Only the straight layouts snap both legs of the trip to whole tiles.
                    if (along % 1 != 0 || lateral % 1 != 0)
                        continue;
                    Assert.That(Math.Abs(center.X % 1), Is.EqualTo(0.5f));
                    Assert.That(Math.Abs(center.Y % 1), Is.EqualTo(0.5f));
                    laterals.Add(lateral);
                    directions[(horizontal ? 0 : 2) + (along > 0 ? 1 : 0)]++;
                }
                Assert.That(directions.Sum(), Is.InRange(8300, 8700));
                Assert.That(directions, Has.All.InRange(1900, 2350));
                Assert.That(laterals, Is.EquivalentTo(new[] { -2f, -1f, 0f, 1f, 2f }));
                Assert.That(oblique, Is.GreaterThan(400));
            }
        });
    }

    [Test]
    public async Task GuardDistribution()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            var midpoint = (field.RedStart + field.BlueStart) / 2;
            var flagship = SEntMan.AllEntities<MapGridComponent>().Single(grid =>
                Vector2.DistanceSquared(Server.System<SharedTransformSystem>().ToMapCoordinates(
                    new EntityCoordinates(grid.Owner, 7.5f, 7.5f)).Position, midpoint) < 0.01f);
            Assert.That(flagship.Comp.LocalAABB.Width, Is.GreaterThan(field.LargeWidth));
            var expected = Sites.Wrecks.Where(p => field.StarterGuarded(p.Key)).Sum(p => p.Key switch
            {
                WreckKind.Armory => p.Value.GuardCount(WreckSize.Flagship),
                WreckKind.SignalBox or WreckKind.Checkpoint => 0,
                _ => 2 * p.Value.Guards,
            });
            Assert.That(SEntMan.AllEntities<WreckGuardComponent>().Count(), Is.EqualTo(expected));
            var defenders = SEntMan.AllEntities<WreckGuardComponent>().Where(e => e.Comp.Home.EntityId == flagship.Owner).ToArray();
            Assert.That(defenders, Has.Length.EqualTo(7));
            Assert.That(defenders.Count(e => SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID == "MoshpitWreckShark"), Is.EqualTo(2));
            Assert.That(defenders.Select(e => e.Comp.Home), Is.Unique);
            var doors = SEntMan.AllEntities<AirlockComponent>()
                .Where(e => SComp<TransformComponent>(e.Owner).GridUid == flagship.Owner).ToArray();
            Assert.That(doors.All(e => !e.Comp.Powered && SComp<DoorComponent>(e.Owner).CanPry &&
                SEntMan.HasComponent<PryUnpoweredComponent>(e.Owner)), Is.True);
            var sites = Enumerable.Range(0, 10000).Select(x => field.SiteFor(new Vector2i(x, 0))).ToArray();
            foreach (var kind in Enum.GetValues<WreckKind>())
            {
                var group = sites.Where(site => site.Kind == kind).ToArray();
                Assert.That(group.Length, Is.GreaterThan(1000));
                Assert.That(group.Where(site => site.Size == WreckSize.Large).All(site => site.Guarded), Is.True);
                var compact = group.Where(site => site.Size == WreckSize.Compact).ToArray();
                Assert.That(compact.Count(site => site.Guarded) / (double) compact.Length, Is.InRange(0.65, 0.85));
            }
        });
    }

    [Test]
    public async Task SalvageRolls()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var loot = Sites.Loot;
            var clinic = Sites.Wrecks[WreckKind.Clinic];
            var rolls = Enumerable.Range(0, 20000).Select(seed => loot.Roll(clinic, seed)).ToArray();
            var rares = rolls.Where(r => r.Bonus is { } item && clinic.Rare.Contains(item)).ToArray();
            var jackpots = rolls.Where(r => r.Bonus is { } item && loot.Jackpots.Contains(item)).ToArray();
            Assert.That(rares.Length, Is.InRange(4700, 5300));
            Assert.That(jackpots.Length, Is.InRange(500, 700));
            Assert.That(rolls.Count(r => r.Bonus == null), Is.EqualTo(rolls.Length - rares.Length - jackpots.Length));
            Assert.That(rolls.Count(r => r.Canister != null), Is.InRange(9700, 10300));
            Assert.That(rares.Count(r => r.Canister != null) / (double) rares.Length, Is.InRange(0.45, 0.55));
            Assert.That(jackpots.Count(r => r.Canister != null) / (double) jackpots.Length, Is.InRange(0.4, 0.6));
            Assert.That(rolls.Select(r => r.Canister).OfType<EntProtoId>().Distinct(),
                Is.EquivalentTo(loot.Canisters));
            Assert.That(loot.Canisters, Has.Length.EqualTo(10));
            foreach (var id in loot.Canisters)
            {
                var uid = SSpawnAtPosition(id, new EntityCoordinates(Match.Red.Grid, 8.5f, 9.5f));
                var gas = SComp<GasCanisterComponent>(uid);
                Assert.That(gas.Air.TotalMoles, Is.EqualTo(2769.36f).Within(0.1), id.Id);
                Assert.That(gas.Volume, Is.EqualTo(1500), id.Id);
                Assert.That(gas.ReleaseValveOpen || gas.SafetyValveOpen, Is.False, id.Id);
                SEntMan.DeleteEntity(uid);
            }
            // The paired hulls may differ, but neither team should start with better special finds.
            var outer = Sites.Field.Loaded.Values.Select(w => w.Grid).ToHashSet();
            var grids = SEntMan.AllEntities<MapGridComponent>().Where(g => !outer.Contains(g.Owner)).ToArray();
            var contents = SEntMan.AllEntities<TransformComponent>().ToLookup(e => e.Comp.ParentUid,
                e => SComp<MetaDataComponent>(e.Owner).EntityPrototype?.ID);
            var stock = SProtoMan.Index(Sites.Layouts[WreckSize.Compact]).Stock!;
            foreach (var kind in new[] { WreckKind.Drydock, WreckKind.Clinic, WreckKind.Solar, WreckKind.Freighter })
            {
                var profile = Sites.Wrecks[kind];
                var name = Loc.GetString(profile.Name);
                var pair = grids.Where(g => SComp<MetaDataComponent>(g.Owner).EntityName == name).ToArray();
                Assert.That(pair, Has.Length.EqualTo(2), name);
                var special = profile.Rare.Concat(loot.Jackpots).Concat(loot.Canisters)
                    .Concat(stock.Machines).Select(id => id.Id).ToHashSet();
                var first = contents[pair[0].Owner].Where(id => id != null && special.Contains(id));
                var second = contents[pair[1].Owner].Where(id => id != null && special.Contains(id));
                Assert.That(first, Is.EquivalentTo(second), name);
            }
            var locks = Server.System<LockSystem>();
            var containers = stock.Crates.Select(id => id.Id).Append("LockerSteel").ToHashSet();
            var lockers = SEntMan.AllEntities<EntityStorageComponent>()
                .Where(e => SComp<MetaDataComponent>(e.Owner).EntityPrototype is { } p && containers.Contains(p.ID)).ToArray();
            Assert.That(lockers, Is.Not.Empty);
            foreach (var locker in lockers)
            {
                Assert.That(locks.IsLocked(locker.Owner), Is.False);
                Assert.That(locker.Comp.Contents.ContainedEntities, Has.Count.InRange(6, 8));
            }
            foreach (var can in SEntMan.AllEntities<GasCanisterComponent>())
                Assert.That(locks.IsLocked(can.Owner), Is.False);
        });
    }

    private IEnumerable<Entity<StackComponent>> LooseStacks(EntityUid grid) =>
        SEntMan.AllEntities<StackComponent>().Where(s => SComp<TransformComponent>(s.Owner).ParentUid == grid);

    [Test]
    public async Task OneUnitPerResourceSpawnPerInterval()
    {
        await Start();
        var timing = Server.ResolveDependency<IGameTiming>();
        var maps = Server.System<SharedMapSystem>();
        Entity<SpaceBlockWreckResourcesComponent>[] wrecks = [];
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sites.RestockInterval, Is.EqualTo(TimeSpan.FromMinutes(5)));
            var outer = Sites.Field.Loaded.Values.Select(w => w.Grid).ToHashSet();
            wrecks = SEntMan.AllEntities<SpaceBlockWreckResourcesComponent>().Where(w => !outer.Contains(w.Owner)).ToArray();
            Assert.That(wrecks, Has.Length.EqualTo(9));
            Assert.That(wrecks.SelectMany(w => w.Comp.Spawns).Select(s => s.Material.Id).Distinct(),
                Is.EquivalentTo(new[] { "Gold", "Silver", "Plasteel", "Plasma", "Uranium", "Diamond", "Durathread" }));
            // Two spawn points for the same material should restock independently.
            var spawns = wrecks.First(w => w.Comp.Spawns.Any(s => s.Material.Id == "Plasteel")).Comp.Spawns;
            spawns.Add((SpaceBlockWreckPlan.Center, "Plasteel", 1));
            foreach (var wreck in wrecks)
            {
                Assert.That((wreck.Comp.NextRestock - timing.CurTime).TotalSeconds, Is.InRange(295d, 300d));
                foreach (var stack in LooseStacks(wreck.Owner).ToArray())
                    SEntMan.DeleteEntity(stack.Owner);
            }
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            foreach (var wreck in wrecks)
            {
                Assert.That(LooseStacks(wreck.Owner), Is.Empty);
                wreck.Comp.NextRestock = timing.CurTime;
            }
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            foreach (var wreck in wrecks)
            {
                var grid = SComp<MapGridComponent>(wreck.Owner);
                var restored = LooseStacks(wreck.Owner).Select(stack =>
                    (maps.LocalToTile(wreck.Owner, grid, SComp<TransformComponent>(stack.Owner).Coordinates),
                        stack.Comp.StackTypeId, stack.Comp.Count));
                Assert.That(restored, Is.EquivalentTo(wreck.Comp.Spawns.Select(s => (s.Cell, s.Material, 1))));
                Assert.That((wreck.Comp.NextRestock - timing.CurTime).TotalSeconds, Is.InRange(299d, 300d));
            }
        });
    }

    [Test]
    public async Task RestockRespectsOriginalTileAndCapacity()
    {
        await Start();
        var stacks = Server.System<SharedStackSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var maps = Server.System<SharedMapSystem>();
        EntityUid grid = default, carried = default;
        SpaceBlockWreckResourcesComponent stock = default!;
        var capacity = 0;
        var cell = Vector2i.Zero;
        Entity<StackComponent>[] Gold() => LooseStacks(grid).Where(s => s.Comp.StackTypeId.Id == "Gold").ToArray();
        Entity<StackComponent> Plasteel() => LooseStacks(grid).Single(s => s.Comp.StackTypeId.Id == "Plasteel");
        await Server.WaitAssertion(() =>
        {
            var wreck = SEntMan.AllEntities<SpaceBlockWreckResourcesComponent>().First(w =>
                w.Comp.Spawns.Any(s => s.Material.Id == "Diamond") && Sites.Field.Loaded.Values.All(o => o.Grid != w.Owner));
            grid = wreck.Owner;
            stock = wreck.Comp;
            var gold = Gold().Single();
            capacity = gold.Comp.Count;
            cell = stock.Spawns.Single(s => s.Material.Id == "Gold").Cell;
            // Two loose stacks on the same tile still share the original cap.
            stacks.Split(gold.Owner, 1, SComp<TransformComponent>(gold.Owner).Coordinates);
            Assert.That(Gold(), Has.Length.EqualTo(2));
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gold().Sum(s => s.Comp.Count), Is.EqualTo(capacity));
            SEntMan.DeleteEntity(Gold().Single(s => s.Comp.Count == 1).Owner);
            SEntMan.DeleteEntity(Plasteel().Owner);
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var gold = Gold().Single();
            Assert.That(gold.Comp.Count, Is.EqualTo(capacity));
            Assert.That(Plasteel().Comp.Count, Is.EqualTo(1));
            carried = gold.Owner;
            transform.SetCoordinates(carried, SComp<TransformComponent>(Player).Coordinates);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(Player, carried), Is.True);
            transform.SetWorldPosition(grid, new Vector2(-1900, 1300));
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(carried), Is.EqualTo(capacity));
            var refill = Gold().Single();
            Assert.That(refill.Comp.Count, Is.EqualTo(1));
            var hull = SComp<MapGridComponent>(grid);
            Assert.That(maps.LocalToTile(grid, hull, SComp<TransformComponent>(refill.Owner).Coordinates), Is.EqualTo(cell));
            SEntMan.DeleteEntity(refill.Owner);
            maps.SetTile((grid, hull), cell, Tile.Empty);
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gold(), Is.Empty);
            Assert.That(Plasteel().Comp.Count, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task ConnectedLayouts()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            foreach (var kind in Enum.GetValues<WreckKind>())
            {
                var profile = Sites.Wrecks[kind];
                Assert.That(tiles[profile.Room.Floor].ID, Is.EqualTo(profile.Room.Floor.Id));
                Assert.That(tiles[profile.Stripe].ID, Is.EqualTo(profile.Stripe.Id));
                var tables = Server.System<EntityTableSystem>();
                var extras = tables.ListSpawns(profile.Extras).Select(x => x.Item1).ToArray();
                Assert.That(extras, Is.Unique, "Overlapping bundles break sampling without replacement");
                Assert.That(profile.Rare, Is.Unique);
                var items = profile.Cargo.Select(c => c.Item).Concat(extras).Concat(profile.Room.Fixtures)
                    .Concat(profile.Supplies).Concat(Sites.Loot.Common)
                    .Concat(profile.Rare).Concat(Sites.Loot.Jackpots).Concat(Sites.Loot.Canisters);
                Assert.That(items.Any(item => SProtoMan.Index(item).Components.ContainsKey("Jetpack")), Is.False);
                var layouts = new HashSet<string>();
                for (var seed = 0; seed < 100; seed++)
                {
                    var size = seed % 11 == 0 ? WreckSize.Flagship : seed % 5 == 0 ? WreckSize.Large : WreckSize.Compact;
                    var loot = Sites.Loot.Roll(profile, HashCode.Combine(seed, 1));
                    var preset = SProtoMan.Index(Sites.Layouts[size]);
                    var plan = new SpaceBlockWreckPlan(preset, size, profile, seed, Sites.Loot, tables);
                    if (loot.Bonus is { } bonus)
                        Assert.That(plan.Contents.Count(item => item.Item == bonus), Is.EqualTo(1));
                    if (loot.Canister is { } canister)
                        Assert.That(plan.Contents.Count(item => item.Item == canister), Is.EqualTo(1));
                    Assert.That(plan.Contents.Count(item => extras.Contains(item.Item)), Is.AtLeast(2));
                    var cells = plan.Tiles.Select(t => t.Cell).ToHashSet();
                    layouts.Add(string.Join(" ", cells.OrderBy(c => c.Y).ThenBy(c => c.X)));
                    Assert.That(cells.Count, Is.EqualTo(plan.Tiles.Count));
                    Assert.That(plan.Contents.All(item => cells.Contains(item.Cell)), Is.True);
                    Assert.That(plan.Contents.All(item => item.Cell != SpaceBlockWreckPlan.Center), Is.True);
                    Assert.That(plan.Contents.Select(o => o.Cell).Concat(plan.Guards.Select(g => g.Cell)), Is.Unique);
                    Assert.That(plan.Guards.All(g => cells.Contains(g.Cell)), Is.True);
                    var stock = preset.Stock!;
                    Assert.That(plan.Packed.Count, Is.EqualTo(preset.Workshops));
                    // Each workshop adds four finds and six supplies. Two supplies stay loose
                    // even if damage forces every worktop item into storage.
                    Assert.That(plan.Surface.Count + plan.Packed.Values.Sum(items => items.Length),
                        Is.EqualTo(8 * preset.Workshops));
                    Assert.That(plan.Contents.Count(o => profile.Supplies.Contains(o.Item) || Sites.Loot.Common.Contains(o.Item)),
                        Is.AtLeast(2 * preset.Workshops));
                    var machines = plan.Contents.Where(o => stock.Machines.Contains(o.Item)).Select(o => o.Item).ToArray();
                    Assert.That(machines.Length, Is.AtLeast(preset.Workshops));
                    Assert.That(machines, Is.Unique);
                    Assert.That(plan.Packed.Values.All(items => items.Any(stock.Materials.Contains) &&
                        items.Any(stock.Boards.Contains)), Is.True);
                    // Foldable chairs and plants are furniture with an Item component. Check every loot source.
                    var portable = plan.Contents.Where(o => o.Item != "ChairFolding" &&
                        !o.Item.Id.StartsWith("PottedPlant", StringComparison.Ordinal) &&
                        SProtoMan.Index(o.Item).Components.ContainsKey("Item")).Select(o => o.Item)
                        .Concat(plan.Surface.Values).Concat(plan.Packed.Values.SelectMany(items => items));
                    Assert.That(portable, Is.Unique, $"{kind} {size} seed {seed}");
                    Assert.That(plan.Packed.Keys.All(cell => plan.Contents.Any(o => o.Cell == cell &&
                        SProtoMan.Index(o.Item).Components.ContainsKey("EntityStorage"))), Is.True);
                    Assert.That(profile.Cargo.All(cargo => plan.Contents.Any(o => o.Item == cargo.Item)), Is.True);
                    AssertConnected(cells, SpaceBlockWreckPlan.Center, $"Detached tiles in {kind} seed {seed}");
                }
                Assert.That(layouts.Count, Is.GreaterThan(80));
            }
        });
    }

    [Test]
    public async Task CompartmentAccess()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var preset in SProtoMan.EnumeratePrototypes<StructurePrototype>())
            for (var seed = 0; seed < 100; seed++)
            {
                var plan = StructureGenerator.Generate(preset, seed);
                var label = $"{preset.ID} seed {seed}";
                Assert.That(plan.Rooms.Count, Is.GreaterThan(1), label);
                Assert.That(plan.Entrances.Count, Is.EqualTo(preset.Entrances), label);
                Assert.That(plan.Packed.Count, Is.EqualTo(preset.Workshops), label);
                Assert.That(plan.Fixtures.Where(pair => SProtoMan.Index(pair.Value).Components.ContainsKey("EntityStorage"))
                    .Select(pair => pair.Key), Is.EquivalentTo(plan.Packed.Keys), label);
                Assert.That(plan.Surface.Values.Concat(plan.Packed.Values.SelectMany(items => items)), Is.Unique, label);
                var open = plan.Tiles.Keys.Where(cell => !plan.Fixtures.TryGetValue(cell, out var item) ||
                    item == preset.InteriorDoor).ToHashSet();
                var damaged = plan.Tiles.Values.Count(t => t.Id is "PlatingDamaged" or "FloorSteelDamaged" or "Lattice");
                Assert.That(damaged, Is.LessThan(plan.Tiles.Count / 4), label);
                var rooms = plan.Rooms.SelectMany(room => room.Cells).Concat(plan.HallwayTiles).ToHashSet();
                Assert.That(rooms.Count, Is.EqualTo(plan.Rooms.Sum(r => r.Cells.Count) + plan.HallwayTiles.Count), label);
                // A one-tile route must stay passable even if every remaining cargo slot fills.
                open.ExceptWith(plan.Alcoves);
                if (preset.LayoutWeights != null)
                    Assert.That(open.Contains(Vector2i.Zero), Is.True, $"Obstructed scanner target on {label}");
                Assert.That(plan.HallwayTiles.All(open.Contains), Is.True, label);
                Assert.That(plan.Hallways.Sum(h => (h.Max.X - h.Min.X + 1) * (h.Max.Y - h.Min.Y + 1)),
                    Is.EqualTo(plan.HallwayTiles.Count), label);
                foreach (var room in plan.Rooms)
                {
                    var aisle = room.Cells.Where(open.Contains).ToHashSet();
                    AssertConnected(aisle, aisle.First(), label);
                }
                bool Outside(Vector2i cell) => !plan.Tiles.ContainsKey(cell);
                // A void between two wings can look like an entrance from inside the room.
                bool Approach(Vector2i cell, Vector2i direction)
                {
                    cell += direction;
                    while (Math.Abs(cell.X) <= preset.Size.X / 2 && Math.Abs(cell.Y) <= preset.Size.Y / 2)
                    {
                        if (!Outside(cell))
                            return false;
                        cell += direction;
                    }
                    return true;
                }
                foreach (var entrance in plan.Entrances)
                {
                    Assert.That(Approach(entrance, Vector2i.Up) || Approach(entrance, -Vector2i.Up) ||
                        Approach(entrance, Vector2i.Right) || Approach(entrance, -Vector2i.Right),
                        Is.True, $"No clear approach to {entrance} on {label}");
                }

                bool Clear(Vector2i cell) => !plan.Fixtures.ContainsKey(cell) && !plan.Alcoves.Contains(cell) &&
                    (rooms.Contains(cell) || Outside(cell));
                foreach (var (cell, item) in plan.Fixtures)
                {
                    var exterior = Outside(cell - Vector2i.Up) || Outside(cell + Vector2i.Up) ||
                        Outside(cell - Vector2i.Right) || Outside(cell + Vector2i.Right);
                    if (exterior && preset.ExteriorWall != null)
                        Assert.That(item, Is.Not.EqualTo(preset.Wall), label);
                    if (exterior && preset.ReinforcedWindow != null)
                        Assert.That(item, Is.Not.EqualTo(preset.Window), label);
                    if (item != preset.Window && item != preset.ReinforcedWindow)
                        continue;
                    bool Pane(Vector2i other) => plan.Fixtures.TryGetValue(other, out var adjacent) && adjacent == item;
                    Assert.That(Pane(cell - Vector2i.Up) || Pane(cell + Vector2i.Up) ||
                        Pane(cell - Vector2i.Right) || Pane(cell + Vector2i.Right), Is.True, $"Isolated pane {cell} on {label}");
                    Assert.That(Clear(cell - Vector2i.Up) && Clear(cell + Vector2i.Up) ||
                        Clear(cell - Vector2i.Right) && Clear(cell + Vector2i.Right), Is.True, $"Blind window {cell} on {label}");
                }
                AssertConnected(open, plan.Entrances[0], label);
            }
        });
    }

    [Test]
    public async Task WreckVariety()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "MoshpitWreckCompact", "MoshpitWreckLarge", "MoshpitWreckFlagship" })
            {
                var preset = SProtoMan.Index<StructurePrototype>(id);
                var stock = preset.Stock!;
                var directions = new[] { Vector2i.Right, Vector2i.Up, -Vector2i.Right, -Vector2i.Up };
                var methods = new Dictionary<StructureMethod, int>();
                var turns = new HashSet<StructureMethod>();
                var weights = new List<double>();
                var withHalls = 0;
                var localHalls = 0;
                var narrow = 0;
                var widths = new HashSet<int>();
                var irregular = 0;
                var recessed = 0;
                var matches = 0;
                const int samples = 200;
                for (var seed = 0; seed < samples; seed++)
                {
                    var plan = StructureGenerator.Generate(preset, seed);
                    methods[plan.Method] = methods.GetValueOrDefault(plan.Method) + 1;
                    if (plan.Method == StructureMethod.Graph)
                        weights.Add(plan.HallwayWeight!.Value);
                    // A missing diagonal distinguishes a real turn from a wide straight strip.
                    var halls = plan.HallwayTiles;
                    foreach (var cell in halls)
                    foreach (var d in directions)
                    {
                        var side = new Vector2i(-d.Y, d.X);
                        if (halls.Contains(cell + d) && halls.Contains(cell + side) && !halls.Contains(cell + d + side))
                            turns.Add(plan.Method);
                    }
                    // A small rectangle floating inside the preset also has a rectangular hull.
                    var cells = plan.Tiles.Keys;
                    var hullWidth = cells.Max(c => c.X) - cells.Min(c => c.X) + 1;
                    var hullHeight = cells.Max(c => c.Y) - cells.Min(c => c.Y) + 1;
                    if (cells.Count < 0.9 * hullWidth * hullHeight)
                        recessed++;
                    if (plan.Hallways.Count > 0)
                        withHalls++;
                    var hasNarrowHall = false;
                    foreach (var (min, max) in plan.Hallways)
                    {
                        var span = max - min;
                        var width = Math.Min(span.X, span.Y) + 1;
                        widths.Add(width);
                        hasNarrowHall |= width <= 2;
                        if (span.X + 1 < preset.Size.X - 2 && span.Y + 1 < preset.Size.Y - 2)
                            localHalls++;
                    }
                    if (hasNarrowHall)
                        narrow++;
                    foreach (var room in plan.Rooms)
                    {
                        var span = room.Max - room.Min;
                        if (room.Cells.Count < (span.X + 1) * (span.Y + 1))
                            irregular++;
                        matches += room.Cells.Count(cell => plan.Fixtures.TryGetValue(cell, out var item) &&
                            stock.Machines.Contains(item) && stock.Preferences[room.Type.Theme].Contains(item));
                    }
                }
                Assert.That(methods.Keys, Is.EquivalentTo(preset.LayoutWeights!.Keys), id);
                Assert.That(methods.MaxBy(pair => pair.Value).Key, Is.EqualTo(StructureMethod.Graph), id);
                Assert.That(weights, Has.All.InRange(1d, 64d), id);
                Assert.That(weights.Max(), Is.GreaterThan(8d), id);
                Assert.That(weights.Count(w => w <= 2), Is.InRange(weights.Count / 3, 2 * weights.Count / 3), id);
                if (id == "MoshpitWreckFlagship")
                    Assert.That(turns, Is.EquivalentTo(preset.LayoutWeights.Keys), id);
                Assert.That(recessed, Is.AtLeast(samples / 4), id);
                var rate = matches / (double) (samples * preset.Workshops);
                if (id == "MoshpitWreckCompact")
                {
                    Assert.That(withHalls, Is.InRange(1, samples / 5));
                    Assert.That(rate, Is.LessThan(0.5));
                    continue;
                }
                Assert.That(withHalls, Is.LessThan(samples), id);
                Assert.That(widths, Is.EquivalentTo(new[] { 1, 2, 3 }), id);
                Assert.That(narrow, Is.AtLeast(samples / 2), id);
                Assert.That(localHalls, Is.Positive, id);
                Assert.That(irregular, Is.Positive, id);
                Assert.That(rate, Is.GreaterThan(id == "MoshpitWreckFlagship" ? 0.7 : 0.5), id);
            }
        });
    }

    private static void AssertConnected(HashSet<Vector2i> cells, Vector2i start, string message)
    {
        var pending = new Stack<Vector2i>();
        pending.Push(start);
        while (pending.TryPop(out var cell))
        {
            if (!cells.Remove(cell))
                continue;
            pending.Push(cell + Vector2i.Up);
            pending.Push(cell - Vector2i.Up);
            pending.Push(cell + Vector2i.Right);
            pending.Push(cell - Vector2i.Right);
        }
        Assert.That(cells, Is.Empty, message);
    }

    [Test]
    public void ExplorationSpacing()
    {
        var field = new SpaceBlockWreckField { Seed = 42, CompactWidth = 13, LargeWidth = 23 };
        var near = 0;
        var far = 0;
        for (var seed = 0; seed < 1000; seed++)
        {
            field.Seed = seed;
            if (field.SiteFor(new Vector2i(0, 2)).Size == WreckSize.Large) near++;
            if (field.SiteFor(new Vector2i(0, 20)).Size == WreckSize.Large) far++;
        }
        Assert.That(far, Is.Positive);
        Assert.That(near, Is.GreaterThan(2 * far));
        for (var x = -16; x < 16; x++)
        for (var y = -16; y < 16; y++)
        {
            var sector = new Vector2i(x, y);
            var site = field.SiteFor(sector);
            var offset = site.Position - (Vector2) sector * SectorSize;
            var margin = site.Width / 2 + 3;
            Assert.That(offset.X, Is.InRange((float) margin, SectorSize - margin - 1f));
            Assert.That(offset.Y, Is.InRange((float) margin, SectorSize - margin - 1f));
        }
    }

    [Test]
    public async Task ExploreAndReturn()
    {
        await Start(longTrip: true);
        var transform = Server.System<SharedTransformSystem>();
        var original = Vector2.Zero;
        UnvisitedWreck[] first = [];
        var originalLoot = new Dictionary<Vector2i, string?[]>();
        string?[] Items(UnvisitedWreck wreck)
        {
            var items = new List<string?>();
            foreach (var obj in wreck.Objects)
            {
                items.Add(SComp<MetaDataComponent>(obj.Uid).EntityPrototype?.ID);
                if (SEntMan.TryGetComponent<EntityStorageComponent>(obj.Uid, out var store))
                    items.AddRange(store.Contents.ContainedEntities.Select(uid => SComp<MetaDataComponent>(uid).EntityPrototype?.ID));
            }
            return items.ToArray();
        }
        await Server.WaitAssertion(() =>
        {
            original = transform.GetWorldPosition(Player);
            first = Sites.Field.Loaded.Values.OrderByDescending(w => w.Site.Guarded ? w.Guards.Length : 0).ToArray();
            Assert.That(first.Length, Is.GreaterThanOrEqualTo(2));
            foreach (var wreck in first.Skip(1))
                originalLoot.Add(wreck.Site.Sector, Items(wreck));
            // Remove an item at range, without triggering a visit in person.
            SEntMan.DeleteEntity(first[0].Objects[0].Uid);
            transform.SetWorldPosition(Player, new Vector2(2200, -1800));
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(SEntMan.Deleted(first[0].Grid), Is.False);
            Assert.That(field.Visited, Does.Contain(first[0].Site.Sector));
            AssertGuardCount(first[0]);
            foreach (var wreck in first.Skip(1))
            {
                Assert.That(SEntMan.Deleted(wreck.Grid), Is.True, $"Leaked {wreck.Site.Kind} at {wreck.Site.Position}");
                Assert.That(wreck.Objects.All(o => SEntMan.Deleted(o.Uid)), Is.True);
            }
            Assert.That(field.Loaded.Count, Is.GreaterThan(4));
            Assert.That(field.Loaded.Values.All(w => w.Site.Sector.X > 0 && w.Site.Sector.Y < 0), Is.True);
            transform.SetWorldPosition(Player, original);
        });
        await Pair.RunTicksSync(96);
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(field.Loaded.ContainsKey(first[0].Site.Sector), Is.False);
            Assert.That(field.Visited.Count, Is.EqualTo(1));
            foreach (var wreck in first.Skip(1))
            {
                var rebuilt = field.Loaded[wreck.Site.Sector];
                Assert.That(rebuilt.Site, Is.EqualTo(wreck.Site));
                Assert.That(rebuilt.Rotation, Is.EqualTo(wreck.Rotation));
                Assert.That(rebuilt.Guards, Is.EqualTo(wreck.Guards));
                Assert.That(Items(rebuilt), Is.EqualTo(originalLoot[wreck.Site.Sector]));
                Assert.That(rebuilt.Objects.Select(o => (o.Cell, o.Count)), Is.EqualTo(wreck.Objects.Select(o => (o.Cell, o.Count))));
            }
        });
    }

    [Test]
    public async Task UntouchedSectorsUnloadDuringLongTrips()
    {
        await Start(longTrip: true);
        var transform = Server.System<SharedTransformSystem>();
        // Long journeys require a ship. Stay on deck while moving between distant regions.
        for (var i = 1; i <= 12; i++)
        {
            await Server.WaitPost(() => transform.SetWorldPosition(SComp<TransformComponent>(Player).GridUid!.Value,
                new Vector2(i * 500, -1200)));
            // Allow one survey and one tick per new grid before checking the whole region.
            await Pair.RunTicksSync(96);
            await Server.WaitAssertion(() =>
            {
                var field = Sites.Field;
                var viewer = field.Viewers.Single();
                // Every site outside the ship's clearance zone should load. No grid from the
                // last stop should remain in the field or on the map.
                var origin = new Vector2i((int) MathF.Floor(viewer.X / SectorSize), (int) MathF.Floor(viewer.Y / SectorSize));
                const int reach = (LoadRadius + SectorSize - 1) / SectorSize;
                for (var x = -reach; x <= reach; x++)
                for (var y = -reach; y <= reach; y++)
                {
                    var site = field.SiteFor(origin + new Vector2i(x, y));
                    if (Vector2.Distance(site.Position, viewer) is > 36 and <= LoadRadius)
                        Assert.That(field.Loaded.ContainsKey(site.Sector), Is.True, $"Missing wreck at {site.Position}");
                }
                Assert.That(field.Loaded.Values.All(w => Vector2.Distance(w.Site.Position, viewer) <= LoadRadius), Is.True);
                Assert.That(field.Visited, Is.Empty);
                var map = transform.GetMapCoordinates(Player).MapId;
                var grids = SEntMan.AllEntities<MapGridComponent>().Count(e => transform.GetMapCoordinates(e.Owner).MapId == map);
                Assert.That(grids, Is.EqualTo(11 + field.Loaded.Count));
            });
        }
    }

    [Test]
    public async Task ClaimedWreckLeavesItsSector()
    {
        await Start(longTrip: true);
        var transform = Server.System<SharedTransformSystem>();
        UnvisitedWreck site = default;
        await Server.WaitPost(() =>
        {
            site = Sites.Field.Loaded.Values.First();
            transform.SetCoordinates(Player, new EntityCoordinates(site.Grid, 7.5f, 7.5f));
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sites.Field.Visited, Does.Contain(site.Site.Sector));
            AssertGuardCount(site);
            Assert.That(Sites.Field.Loaded.ContainsKey(site.Site.Sector), Is.False);
            transform.SetWorldPosition(site.Grid, new Vector2(-1900, 1300));
        });
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(SComp<TransformComponent>(Player).GridUid, Is.EqualTo(site.Grid));
            Assert.That(Sites.Field.Loaded.Count, Is.GreaterThan(4));
            transform.SetWorldPosition(Player, site.Site.Position + new Vector2(45, 0));
        });
        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(Sites.Field.Loaded.ContainsKey(site.Site.Sector), Is.False);
        });
    }
}
