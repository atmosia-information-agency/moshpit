#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.NPC;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Moshpit.Shared.Structures;
using Content.Server.GameTicking;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Doors.Components;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.EntityTable.ValueSelector;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Lock;
using Content.Shared.Prying.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using static Content.Moshpit.Server.SpaceBlock.SpaceBlockWreckField;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockWreckTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string WreckPrototypes = """
        - type: stack
          id: TestWreckMetal
          name: stack-steel
          spawn: TestWreckStack
          maxCount: 9

        - type: entity
          id: TestWreckStack
          parent: SheetSteel
          components:
          - type: Stack
            stackType: TestWreckMetal
            count: 6

        - type: entity
          id: TestWreckSingle
          parent: TestWreckStack
          components:
          - type: Stack
            maxCountOverride: 7

        - type: entity
          id: TestWreckUnlimited
          parent: TestWreckStack
          components:
          - type: Stack
            unlimited: true

        - type: entity
          id: TestWreckBlocker
          components:
          - type: Physics
            bodyType: Static
          - type: Fixtures
            fixtures:
              body:
                shape: !type:PhysShapeAabb {}
                layer: [MachineLayer]

        - type: entity
          id: TestWreckGuard
          components:
          - type: WreckGuard
            sightRange: 1
            leashRange: 1
            meleeApproachRange: 1
            collisionMask: [FlyingMobMask]
            flightClearance: 1
            homeTolerance: 1
            arrivalRange: 1
            repathRange: 1
            waypointRange: 1

        - type: entity
          id: TestWreckReplacement
          parent: TestWreckGuard

        - type: structureLayout
          id: TestWreckSplit
          size: 9,5
          minRoom: 3
          maxRoom: 3
          wall: WallSolid
          window: Window
          passage: FloorSteel
          rooms:
          - floor: FloorSteel
            fixtures: []

        - type: structureLayout
          id: TestWreckHull
          size: 15,15
          minRoom: 4
          maxRoom: 5
          wall: WallSolid
          window: Window
          passage: FloorSteel
          interiorDoor: Airlock
          doorChance: 1
          rooms:
          - floor: FloorSteel
            fixtures: []
          workshops: 1
          stock:
            machines: [Rack, Table]
            boards: [DoorElectronics]
            materials: [SheetGlass1]
            tools: [Wrench, Crowbar]
            details: [Pen, Paper]
            worktops: []
            locker: LockerSteel
            crates: []

        - type: entity
          id: TestWreckSites
          components:
          - type: SpaceBlockWrecks
            midpoint: SignalBox
            field:
              sectorSize: 60
              gridClearance: 2
              loadRadius: 90
              unloadRadius: 120
              approachDistance: 0
              kinds: [SignalBox]
              centerLargeChance: 1
              outerLargeChance: 0
              falloffDistance: 100
              sizes:
                Compact: { layout: TestWreckHull, caches: 1, guardChance: 0, guard: TestWreckGuard }
                Large: { layout: TestWreckHull, caches: 1, guardChance: 1, guard: TestWreckGuard }
                Flagship:
                  layout: TestWreckHull
                  caches: 1
                  guardChance: 1
                  guard: TestWreckGuard
                  extraGuards: 2
                  replacements: [TestWreckReplacement]
            renewableMaterials: [TestWreckMetal]
            restockInterval: 17
            loot:
              jackpotPercent: 0
              rarePercent: 100
              canisterPercent: 100
              canisterTheme: General
              packedPerWorkshop: 1
              loosePerWorkshop: 1
              profileSupplyFraction: 0
              common: [Screwdriver, Wirecutter, FlashlightLantern]
              jackpots: []
              canisters: [AirCanister, OxygenCanister]
            wrecks:
              SignalBox:
                name: spaceblock-clinic
                stripe: FloorSteel
                room: { floor: FloorSteel, fixtures: [] }
                cargo:
                - { item: TestWreckStack }
                - { item: TestWreckSingle, min: 1, max: 1 }
                - { item: TestWreckStack, min: 4, max: 4 }
                extras: !type:GroupSelector
                  children: [{ id: Gauze }, { id: Ointment }]
                supplies: []
                rare: [Beaker, Dropper]
        """;

    private SpaceBlockWrecksComponent Sites => SEntMan.AllEntities<SpaceBlockWrecksComponent>().Single().Comp;
    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private EntityUid Player => Match.Members[Pair.Player!.UserId].Body!.Value;

    private void AssertGuardCount(UnvisitedWreck site)
    {
        var guards = SEntMan.AllEntities<WreckGuardComponent>().Count(e => e.Comp.Home.EntityId == site.Grid);
        var size = Sites.Field.Sizes[site.Site.Size];
        Assert.That(guards, Is.EqualTo(site.Site.Guarded ? Sites.Wrecks[site.Site.Kind].GuardCount(size) : 0));
    }

    private async Task Start(bool explore = false, bool mobile = false)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            var previous = Server.CfgMan.GetCVar(SpaceBlockCVars.FixedBases);
            try
            {
                if (explore || mobile)
                    Server.CfgMan.SetCVar(SpaceBlockCVars.FixedBases, false);
                ticker.StartRound();
            }
            finally
            {
                Server.CfgMan.SetCVar(SpaceBlockCVars.FixedBases, previous);
            }
            if (!explore)
                return;

            // Survey a controlled field far from the live armory and the other team.
            var sites = Sites;
            var owner = SSpawn("TestWreckSites");
            var fixture = SComp<SpaceBlockWrecksComponent>(owner);
            sites.Wrecks = fixture.Wrecks;
            sites.Midpoint = fixture.Midpoint;
            sites.Loot = fixture.Loot;
            sites.RenewableMaterials = fixture.RenewableMaterials;
            sites.RestockInterval = fixture.RestockInterval;
            sites.Field = fixture.Field;
            var field = sites.Field;
            var width = SProtoMan.Index(field.Sizes[WreckSize.Compact].Layout).Size.X;
            field.CompactWidth = field.LargeWidth = field.FlagshipWidth = width;
            field.Sizes[WreckSize.Compact].GuardChance = 1;
            field.ArenaRadius = 10000;
            field.Seed = 42;
            sites.Validate();
            SEntMan.DeleteEntity(owner);
            SEntMan.AllEntities<SpaceBlockBoundaryComponent>().Single().Comp.Radius = field.ArenaRadius;
            var transform = Server.System<SharedTransformSystem>();
            transform.SetWorldPosition(SComp<TransformComponent>(Player).GridUid!.Value, new Vector2(0, -1200));
        });
        await Pair.RunTicksSync(36);
    }

    [Test]
    public async Task ArenaReturnsPlayersAndShips()
    {
        await Start(mobile: true);
        var transform = Server.System<SharedTransformSystem>();
        var physics = Server.System<SharedPhysicsSystem>();
        Vector2 direction = default;
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            var boundary = SEntMan.AllEntities<SpaceBlockBoundaryComponent>().Single().Comp;
            boundary.CheckInterval = TimeSpan.FromSeconds(0.05);
            boundary.NextCheck = TimeSpan.Zero;
            boundary.WarningDistance = 10;
            boundary.ReturnSpeed = 2;
            boundary.ReturnInset = 1;
            direction = Vector2.Normalize(transform.GetWorldPosition(Match.Red.Hub) - field.Armory);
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
            Assert.That(field.ArenaRadius, Is.EqualTo(Vector2.Distance(red, blue)).Within(0.001f));
            Assert.That(Vector2.Distance((red + blue) / 2, field.Armory), Is.LessThan(0.01f));
        });
    }

    [Test]
    public void RollHubPlacement()
    {
        var random = new RobustRandom();
        random.SetSeed(42);
        var layout = new SpaceBlockLayout { MinSeparation = 32, MaxSeparation = 41 };
        var placement = new SpaceBlockPlacement { CenterSpread = 19, AlignmentChance = 1, MaxLateralOffset = 3 };
        var directions = new HashSet<(bool Horizontal, int Sign)>();
        var laterals = new HashSet<float>();
        for (var i = 0; i < 256; i++)
        {
            var (center, offset) = SpaceBlockArenaSystem.RollHubPlacement(layout, random, placement);
            Assert.That(2 * offset.Length(), Is.InRange(layout.MinSeparation, layout.MaxSeparation));
            Assert.That(Math.Abs(center.X % 1), Is.EqualTo(0.5f));
            Assert.That(Math.Abs(center.Y % 1), Is.EqualTo(0.5f));
            Assert.That(offset.X % 1, Is.Zero);
            Assert.That(offset.Y % 1, Is.Zero);
            var horizontal = Math.Abs(offset.X) > Math.Abs(offset.Y);
            directions.Add((horizontal, Math.Sign(horizontal ? offset.X : offset.Y)));
            laterals.Add(horizontal ? offset.Y : offset.X);
        }
        Assert.That(directions, Has.Count.EqualTo(4));
        Assert.That(laterals, Is.EquivalentTo(new[] { -3f, -2f, -1f, 0f, 1f, 2f, 3f }));

        // Of the permitted lateral offsets, only zero gives an integral length along the bridge.
        layout.MinSeparation = layout.MaxSeparation = 20;
        for (var i = 0; i < 64; i++)
        {
            var (_, offset) = SpaceBlockArenaSystem.RollHubPlacement(layout, random, placement);
            Assert.That(offset.Length(), Is.EqualTo(10f));
            Assert.That(offset.X == 0 || offset.Y == 0, Is.True);
        }
        placement.MaxLateralOffset = 0;
        layout.MinSeparation = layout.MaxSeparation = 21;
        Assert.Throws<InvalidOperationException>(() => SpaceBlockArenaSystem.RollHubPlacement(layout, random, placement));
        placement.AlignmentChance = 0;
        var free = SpaceBlockArenaSystem.RollHubPlacement(layout, random, placement);
        Assert.That(free.Offset.Length(), Is.EqualTo(10.5f).Within(0.001f));
    }

    private static readonly Vector2 WreckCenter = (Vector2) SpaceBlockWreckPlan.Center + new Vector2(0.5f);

    // Place an isolated midpoint with controlled stock, guards and replenishment.
    private async Task<EntityUid> StartFixture()
    {
        await Start();
        EntityUid grid = default;
        await Server.WaitAssertion(() =>
        {
            var live = Sites;
            SEntMan.AllEntities<SpaceBlockBoundaryComponent>().Single().Comp.Radius = 10000;
            var previous = SEntMan.AllEntities<MapGridComponent>().Select(g => g.Owner).ToHashSet();
            var owner = SSpawn("TestWreckSites");
            var fixture = SComp<SpaceBlockWrecksComponent>(owner);
            live.RestockInterval = fixture.RestockInterval;
            var center = live.Field.Armory + new Vector2(1000, 0);
            var ready = new SpaceBlockArenaReadyEvent(center, 200);
            SEntMan.EventBus.RaiseLocalEvent(owner, ref ready);
            SEntMan.DeleteEntity(owner);
            var transform = Server.System<SharedTransformSystem>();
            grid = SEntMan.AllEntities<MapGridComponent>().Select(g => g.Owner).Single(uid => !previous.Contains(uid));
            var midpoint = transform.ToMapCoordinates(new EntityCoordinates(grid, WreckCenter)).Position;
            Assert.That(Vector2.Distance(midpoint, center), Is.LessThan(0.01f));
        });
        await Pair.RunTicksSync(4);
        return grid;
    }

    [Test]
    public async Task MidpointRequiresClearDeck()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawn("TestWreckSites");
            var center = Server.System<SharedTransformSystem>().GetWorldPosition(Match.Red.Hub);
            var ready = new SpaceBlockArenaReadyEvent(center, 200);
            var previous = SEntMan.AllEntities<MapGridComponent>().Select(g => g.Owner).ToHashSet();
            var error = Assert.Throws<InvalidOperationException>(() => SEntMan.EventBus.RaiseLocalEvent(owner, ref ready));
            Assert.That(error!.Message, Does.Contain("midpoint"));
            Assert.That(SEntMan.AllEntities<MapGridComponent>().Select(g => g.Owner), Is.EquivalentTo(previous));
            SEntMan.DeleteEntity(owner);
        });
    }

    [Test]
    public async Task GuardReplacementsRequireReachablePosts()
    {
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawn("TestWreckSites");
            var sites = SComp<SpaceBlockWrecksComponent>(owner);
            var field = sites.Field;
            field.CompactWidth = field.LargeWidth = field.FlagshipWidth = 15;
            var flagship = field.Sizes[WreckSize.Flagship];
            flagship.ExtraGuards = 0;
            flagship.Replacements = ["TestWreckReplacement", "TestWreckReplacement"];
            sites.Wrecks[WreckKind.Clinic] = new WreckProfile { Guards = 2, Rare = ["TestWreckStack"] };
            sites.Midpoint = WreckKind.Clinic;
            sites.Validate();

            field.CenterLargeChance = field.OuterLargeChance = 0;
            field.Sizes[WreckSize.Large].Replacements = flagship.Replacements;
            sites.Validate();
            field.OuterLargeChance = 0.1f;
            Assert.Throws<InvalidOperationException>(sites.Validate);
            field.OuterLargeChance = 0;

            sites.Midpoint = WreckKind.SignalBox;
            var error = Assert.Throws<InvalidOperationException>(sites.Validate);
            Assert.That(error!.Message, Does.Contain(nameof(WreckKind.SignalBox)).And.Contain(nameof(WreckSize.Flagship)));
            SEntMan.DeleteEntity(owner);
        });
    }

    [Test]
    public async Task GuardDistribution()
    {
        var grid = await StartFixture();
        await Server.WaitAssertion(() =>
        {
            var guards = SEntMan.AllEntities<WreckGuardComponent>().Where(e => e.Comp.Home.EntityId == grid).ToArray();
            Assert.That(guards, Has.Length.EqualTo(3));
            Assert.That(guards.Select(e => SComp<MetaDataComponent>(e.Owner).EntityPrototype!.ID),
                Is.EquivalentTo(new[] { "TestWreckGuard", "TestWreckGuard", "TestWreckReplacement" }));
            Assert.That(guards.Select(e => e.Comp.Home), Is.Unique);
            var doors = SEntMan.AllEntities<AirlockComponent>()
                .Where(e => SComp<TransformComponent>(e.Owner).GridUid == grid).ToArray();
            Assert.That(doors, Is.Not.Empty);
            foreach (var door in doors)
            {
                Assert.That(door.Comp.Powered, Is.False);
                Assert.That(SComp<DoorComponent>(door.Owner).CanPry, Is.True);
                Assert.That(SEntMan.HasComponent<PryUnpoweredComponent>(door.Owner), Is.True);
            }
        });
    }

    [Test]
    public async Task SalvageRolls()
    {
        await Start(explore: true);
        await Server.WaitAssertion(() =>
        {
            var fixture = Sites;
            var profile = fixture.Wrecks[WreckKind.SignalBox];
            var stock = SProtoMan.Index(fixture.Field.Sizes[WreckSize.Compact].Layout).Stock!;
            var extras = Server.System<EntityTableSystem>().ListSpawns(profile.Extras).Select(e => e.Item1).ToHashSet();
            var locks = Server.System<LockSystem>();
            var children = SEntMan.AllEntities<TransformComponent>().ToLookup(e => e.Comp.ParentUid, e => e.Owner);
            EntProtoId Id(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype!.ID;
            Assert.That(fixture.Field.Loaded, Is.Not.Empty);
            foreach (var grid in fixture.Field.Loaded.Values.Select(w => w.Grid))
            {
                var deck = children[grid].Where(uid => SComp<MetaDataComponent>(uid).EntityPrototype != null).ToArray();
                var locker = deck.Single(uid => Id(uid) == stock.Locker);
                Assert.That(locks.IsLocked(locker), Is.False);
                var packed = SComp<EntityStorageComponent>(locker).Contents.ContainedEntities.Select(Id).ToArray();
                Assert.That(packed, Has.Length.EqualTo(5));
                foreach (var pool in new[] { stock.Materials, stock.Boards, stock.Tools, stock.Details, fixture.Loot.Common })
                    Assert.That(packed.Count(pool.Contains), Is.EqualTo(1));
                var gas = deck.Single(uid => fixture.Loot.Canisters.Contains(Id(uid)));
                Assert.That(locks.IsLocked(gas), Is.False);
                var canister = SComp<GasCanisterComponent>(gas);
                Assert.That(canister.Air.TotalMoles, Is.Positive);
                Assert.That(canister.ReleaseValveOpen || canister.SafetyValveOpen, Is.False);
                var ids = deck.Select(Id).ToArray();
                var finds = new[] { Id(gas), ids.Single(profile.Rare.Contains), ids.Single(extras.Contains),
                    ids.Single(stock.Machines.Contains), ids.Single(fixture.Loot.Common.Contains) }.Concat(packed).ToArray();
                Assert.That(finds, Is.Unique);
            }
        });
    }

    private IEnumerable<Entity<StackComponent>> LooseStacks(EntityUid grid) =>
        SEntMan.AllEntities<StackComponent>().Where(s => s.Comp.StackTypeId.Id == "TestWreckMetal" &&
            SComp<TransformComponent>(s.Owner).ParentUid == grid);

    [Test]
    public async Task HullCargoAddsToProfileBeforeStocking()
    {
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawn("TestWreckSites");
            var fixture = SComp<SpaceBlockWrecksComponent>(owner);
            var profile = fixture.Wrecks[WreckKind.SignalBox];
            var hull = fixture.Field.Sizes[WreckSize.Flagship];
            // This item can also be drawn as a workshop supply. Reserve it for the loose pile.
            var item = fixture.Loot.Common[0];
            hull.ExtraCargo =
            [
                new WreckCargo { Item = item },
                new WreckCargo { Item = "TestWreckUnlimited", Chance = 0 },
            ];
            var tables = Server.System<EntityTableSystem>();
            for (var seed = 0; seed < 16; seed++)
            {
                var plan = new SpaceBlockWreckPlan(SProtoMan.Index(hull.Layout), hull, profile, seed,
                    fixture.Loot, tables, guarded: true);
                Assert.That(plan.Contents.Count(c => c.Item == item), Is.EqualTo(1), $"seed {seed}");
                Assert.That(plan.Contents.Any(c => c.Item == "TestWreckUnlimited"), Is.False, $"seed {seed}");
                Assert.That(plan.Packed.Values.SelectMany(p => p), Does.Not.Contain(item), $"seed {seed}");
                Assert.That(plan.Contents.Count(c => c.Item == "TestWreckStack"), Is.EqualTo(2), $"seed {seed}");
            }
            SEntMan.DeleteEntity(owner);
        });
    }

    [Test]
    public async Task CargoRequiresStackCapacity()
    {
        await Server.WaitAssertion(() =>
        {
            var owner = SSpawn("TestWreckSites");
            var profile = SComp<SpaceBlockWrecksComponent>(owner).Wrecks[WreckKind.SignalBox];
            var ready = new SpaceBlockArenaReadyEvent(Vector2.Zero, 200);
            void Reject(EntProtoId item, int? min, int? max)
            {
                profile.Cargo = [new WreckCargo { Item = item, Min = min, Max = max }];
                var error = Assert.Throws<InvalidOperationException>(() => SEntMan.EventBus.RaiseLocalEvent(owner, ref ready));
                Assert.That(error!.Message, Does.Contain(item.Id).And.Contain(profile.Name.Id));
            }
            Reject("TestWreckGuard", 1, 1);
            Reject("TestWreckGuard", null, 1);
            Reject("TestWreckGuard", 1, null);
            Reject("TestWreckStack", 2, null);
            Reject("TestWreckUnlimited", 1, 1);
            Reject("TestWreckStack", 0, 1);
            Reject("TestWreckStack", 1, 10);
            Reject("TestWreckSingle", 1, 8);
            Reject("TestWreckStack", 3, 2);
            profile.Cargo = [];
            var hull = SComp<SpaceBlockWrecksComponent>(owner).Field.Sizes[WreckSize.Flagship];
            hull.ExtraCargo = [new WreckCargo { Item = "TestWreckStack", Min = 1, Max = 10 }];
            var error = Assert.Throws<InvalidOperationException>(() => SEntMan.EventBus.RaiseLocalEvent(owner, ref ready));
            Assert.That(error!.Message, Does.Contain("TestWreckStack").And.Contain(hull.Layout.Id));
            hull.ExtraCargo = [new WreckCargo { Item = "TestWreckStack", Chance = 1.1f }];
            Assert.Throws<InvalidOperationException>(() => SEntMan.EventBus.RaiseLocalEvent(owner, ref ready));
        });
    }

    [Test]
    public async Task OneUnitPerResourceSpawnPerInterval()
    {
        var grid = await StartFixture();
        var maps = Server.System<SharedMapSystem>();
        await Server.WaitAssertion(() =>
        {
            var resources = SComp<SpaceBlockWreckResourcesComponent>(grid);
            var piles = LooseStacks(grid).ToArray();
            // The prototype supplies six by default. An explicit one must reduce that same starting count.
            Assert.That(piles.Select(s => (SComp<MetaDataComponent>(s.Owner).EntityPrototype!.ID, s.Comp.Count)),
                Is.EquivalentTo(new[] { ("TestWreckStack", 6), ("TestWreckSingle", 1), ("TestWreckStack", 4) }));
            Assert.That(resources.Spawns.Select(s => s.Capacity), Is.EquivalentTo(new[] { 6, 1, 4 }));
            Assert.That(resources.Spawns.Select(s => s.Cell), Is.Unique);
            Assert.That((resources.NextRestock - SGameTiming.CurTime).TotalSeconds,
                Is.EqualTo(Sites.RestockInterval.TotalSeconds).Within(1));
            foreach (var pile in piles)
                SEntMan.DeleteEntity(pile.Owner);
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(LooseStacks(grid), Is.Empty);
            SComp<SpaceBlockWreckResourcesComponent>(grid).NextRestock = SGameTiming.CurTime;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var resources = SComp<SpaceBlockWreckResourcesComponent>(grid);
            var hull = SComp<MapGridComponent>(grid);
            var restored = LooseStacks(grid).Select(stack =>
                (maps.LocalToTile(grid, hull, SComp<TransformComponent>(stack.Owner).Coordinates),
                    stack.Comp.StackTypeId, stack.Comp.Count));
            Assert.That(restored, Is.EquivalentTo(resources.Spawns.Select(s => (s.Cell, s.Material, 1))));
            Assert.That((resources.NextRestock - SGameTiming.CurTime).TotalSeconds,
                Is.EqualTo(Sites.RestockInterval.TotalSeconds).Within(1));
        });
    }

    [Test]
    public async Task RestockRespectsOriginalTileAndCapacity()
    {
        var grid = await StartFixture();
        var stacks = Server.System<SharedStackSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var maps = Server.System<SharedMapSystem>();
        EntityUid carried = default;
        SpaceBlockWreckResourcesComponent stock = default!;
        Vector2i cell = default, other = default;
        Entity<StackComponent>[] At(Vector2i tile) => LooseStacks(grid).Where(s => maps.LocalToTile(grid,
            SComp<MapGridComponent>(grid), SComp<TransformComponent>(s.Owner).Coordinates) == tile).ToArray();
        await Server.WaitAssertion(() =>
        {
            stock = SComp<SpaceBlockWreckResourcesComponent>(grid);
            cell = stock.Spawns.Single(s => s.Capacity == 6).Cell;
            other = stock.Spawns.Single(s => s.Capacity == 4).Cell;
            var pile = At(cell).Single();
            // Two loose stacks on the same tile still share the original cap.
            stacks.Split(pile.Owner, 1, SComp<TransformComponent>(pile.Owner).Coordinates);
            Assert.That(At(cell), Has.Length.EqualTo(2));
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(At(cell).Sum(s => s.Comp.Count), Is.EqualTo(6));
            SEntMan.DeleteEntity(At(cell).Single(s => s.Comp.Count == 1).Owner);
            SEntMan.DeleteEntity(At(other).Single().Owner);
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var pile = At(cell).Single();
            Assert.That(pile.Comp.Count, Is.EqualTo(6));
            Assert.That(At(other).Single().Comp.Count, Is.EqualTo(1));
            carried = pile.Owner;
            transform.SetCoordinates(carried, SComp<TransformComponent>(Player).Coordinates);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(Player, carried), Is.True);
            transform.SetWorldPosition(grid, new Vector2(-1900, 1300));
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(carried), Is.EqualTo(6));
            var refill = At(cell).Single();
            Assert.That(refill.Comp.Count, Is.EqualTo(1));
            SEntMan.DeleteEntity(refill.Owner);
            maps.SetTile((grid, SComp<MapGridComponent>(grid)), cell, Tile.Empty);
            stock.NextRestock = TimeSpan.Zero;
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(At(cell), Is.Empty);
            Assert.That(At(other).Single().Comp.Count, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task LooseBundlesCanSpanRooms()
    {
        await Server.WaitAssertion(() =>
        {
            // A 9 by 5 hull with a mandatory split has two 3 by 3 rooms and no other cargo floor.
            ProtoId<StructurePrototype> split = "TestWreckSplit";
            var preset = SProtoMan.Index(split);
            var settings = new WreckHull { Caches = 12, Guard = "TestWreckGuard" };
            var profile = new WreckProfile { Room = preset.Rooms[0], Stripe = preset.Passage, Guards = 1 };
            var tables = Server.System<EntityTableSystem>();
            // Sampling without replacement exhausts this selector after one roll. Empty rolls must not
            // reserve alcoves or loose space, and a bundle that fits in one room should stay together.
            profile.Extras = new EntSelector { Id = "TestWreckStack", Amount = new ConstantNumberSelector(9) };
            var small = new SpaceBlockWreckPlan(preset, settings, profile, 0, new WreckLoot(), tables, guarded: true);
            var bundle = small.Contents.Where(o => o.Item == "TestWreckStack").Select(o => o.Cell).ToArray();
            Assert.That(bundle, Has.Length.EqualTo(9));
            Assert.That(bundle.Select(c => Math.Sign(c.X - SpaceBlockWreckPlan.Center.X)).Distinct().Count(), Is.EqualTo(1));

            settings.Caches = 1;
            profile.Extras = new EntSelector { Id = "TestWreckStack", Amount = new ConstantNumberSelector(18) };
            for (var seed = 0; seed < 16; seed++)
            {
                var plan = new SpaceBlockWreckPlan(preset, settings, profile, seed, new WreckLoot(), tables, guarded: false);
                Assert.That(plan.Guards, Is.Empty);
                var cells = plan.Contents.Where(item => item.Item == "TestWreckStack").Select(item => item.Cell).ToArray();
                Assert.That(cells, Has.Length.EqualTo(18), $"seed {seed}");
                Assert.That(cells, Is.Unique);
                Assert.That(cells, Does.Not.Contain(SpaceBlockWreckPlan.Center));
                Assert.That(plan.Contents.Select(item => item.Cell), Is.Unique);
            }
            // Exactly full without guards. The same draw cannot also accommodate a guard post.
            var error = Assert.Throws<InvalidOperationException>(() =>
                new SpaceBlockWreckPlan(preset, settings, profile, 0, new WreckLoot(), tables, guarded: true));
            Assert.That(error!.Message, Does.Contain("19 loose"));
            profile.Extras = new EntSelector { Id = "TestWreckStack", Amount = new ConstantNumberSelector(19) };
            Assert.Throws<InvalidOperationException>(() =>
                new SpaceBlockWreckPlan(preset, settings, profile, 0, new WreckLoot(), tables, guarded: false));
        });
    }

    [Test]
    public async Task BlockingBundleItemsUseAlcoves()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<StructurePrototype> split = "TestWreckSplit";
            var preset = SProtoMan.Index(split);
            var settings = new WreckHull { Caches = 1 };
            var profile = new WreckProfile
            {
                Room = preset.Rooms[0],
                Stripe = preset.Passage,
                Extras = new AllSelector
                {
                    Children =
                    [
                        new EntSelector { Id = "TestWreckBlocker", Amount = new ConstantNumberSelector(2) },
                        new EntSelector { Id = "TestWreckStack" },
                    ],
                },
            };
            var tables = Server.System<EntityTableSystem>();
            for (var seed = 0; seed < 16; seed++)
            {
                var plan = new SpaceBlockWreckPlan(preset, settings, profile, seed, new WreckLoot(), tables, guarded: false);
                var blockers = plan.Contents.Where(item => item.Item == "TestWreckBlocker").ToArray();
                Assert.That(blockers, Has.Length.EqualTo(2), $"seed {seed}");
                Assert.That(plan.Contents.Count(item => item.Item == "TestWreckStack"), Is.EqualTo(1));
                Assert.That(plan.Contents.Select(item => item.Cell), Is.Unique);
                // Only the corners of these two 3 by 3 rooms are safe to obstruct.
                foreach (var blocker in blockers)
                {
                    var cell = blocker.Cell - SpaceBlockWreckPlan.Center;
                    Assert.That(Math.Abs(cell.Y), Is.EqualTo(1), $"seed {seed}");
                    Assert.That(Math.Abs(cell.X), Is.AnyOf(1, 3), $"seed {seed}");
                }
            }
        });
    }

    [Test]
    public async Task ConnectedLayouts()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var tables = Server.System<EntityTableSystem>();
            var sites = Sites;
            foreach (var (size, settings) in sites.Field.Sizes)
            foreach (var kind in sites.KindsFor(size).Distinct())
            {
                var profile = sites.Wrecks[kind];
                var preset = SProtoMan.Index(settings.Layout);
                // Excluding an item from a later draw must remove its entire bundle, never part of another.
                Assert.That(tables.ListSpawns(profile.Extras).Select(e => e.spawn), Is.Unique, $"Overlapping bundles for {kind}");
                Assert.That(tiles[profile.Room.Floor].ID, Is.EqualTo(profile.Room.Floor.Id));
                Assert.That(tiles[profile.Stripe].ID, Is.EqualTo(profile.Stripe.Id));
                for (var seed = 0; seed < 48; seed++)
                {
                    var label = $"{kind} {size} seed {seed}";
                    var guarded = settings.GuardChance > 0;
                    var plan = new SpaceBlockWreckPlan(preset, settings, profile, seed, sites.Loot, tables, guarded);
                    Assert.That(plan.Guards, Has.Length.EqualTo(guarded ? profile.GuardCount(settings) : 0), label);
                    var guards = plan.Guards.Select(g => g.Mob).ToArray();
                    var regular = Enumerable.Repeat(settings.Guard, guards.Length).ToArray();
                    var replaced = settings.Replacements.Concat(regular).Take(guards.Length);
                    Assert.That(settings.ReplacementChance < 1 && guards.SequenceEqual(regular) ||
                        settings.ReplacementChance > 0 && guards.SequenceEqual(replaced), Is.True, label);
                    var items = plan.Contents.Select(o => o.Item).ToArray();
                    var loot = sites.Loot.Roll(profile, seed);
                    if (loot.Bonus is { } bonus)
                        Assert.That(items, Does.Contain(bonus), label);
                    if (loot.Canister is { } canister)
                        Assert.That(items, Does.Contain(canister), label);
                    foreach (var cargo in profile.Cargo.Concat(settings.ExtraCargo).Where(c => c.Chance == 1).GroupBy(c => c.Item))
                        Assert.That(items.Count(item => item == cargo.Key), Is.AtLeast(cargo.Count()), label);
                    var cells = plan.Tiles.Where(t => tiles[t.Tile].TileId != Tile.Empty.TypeId).Select(t => t.Cell).ToHashSet();
                    Assert.That(cells.Count, Is.EqualTo(plan.Tiles.Count), label);
                    var occupied = plan.Contents.Select(o => o.Cell).Concat(plan.Guards.Select(g => g.Cell)).ToArray();
                    Assert.That(occupied, Is.Unique, label);
                    Assert.That(occupied, Does.Not.Contain(SpaceBlockWreckPlan.Center), label);
                    Assert.That(occupied, Is.SubsetOf(cells), label);
                    Assert.That(plan.Packed.Count, Is.EqualTo(preset.Workshops), label);
                    var stock = plan.Surface.Values.Concat(plan.Packed.Values.SelectMany(p => p)).ToArray();
                    // Each workshop has one board, material, tool and detail, plus the requested packed supplies.
                    Assert.That(stock, Has.Length.EqualTo((4 + sites.Loot.PackedPerWorkshop) * preset.Workshops), label);
                    Assert.That(stock, Is.Unique, label);
                    var supplies = profile.Supplies.Concat(sites.Loot.Common).ToHashSet();
                    Assert.That(items.Count(supplies.Contains), Is.AtLeast(sites.Loot.LoosePerWorkshop * preset.Workshops), label);
                    foreach (var (cell, packed) in plan.Packed)
                    {
                        var store = plan.Contents.Single(o => o.Cell == cell).Item;
                        Assert.That(SProtoMan.Index(store).HasComp<EntityStorageComponent>(SEntMan.ComponentFactory), Is.True, label);
                        var pool = preset.Stock!;
                        Assert.That(packed.Any(pool.Boards.Contains), Is.True, label);
                        Assert.That(packed.Any(pool.Materials.Contains), Is.True, label);
                    }
                    AssertConnected(cells, SpaceBlockWreckPlan.Center, $"Detached tiles in {label}");
                }
            }
        });
    }

    [Test]
    public async Task CompartmentAccess()
    {
        await Server.WaitAssertion(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            foreach (var preset in SProtoMan.EnumeratePrototypes<StructurePrototype>())
            for (var seed = 0; seed < 100; seed++)
            {
                var plan = StructureGenerator.Generate(preset, seed);
                var label = $"{preset.ID} seed {seed}";
                Assert.That(plan.Tiles.Values.All(tile => tiles[tile].TileId != Tile.Empty.TypeId), Is.True, label);
                Assert.That(plan.Rooms, Is.Not.Empty, label);
                Assert.That(plan.Entrances.Count, Is.EqualTo(preset.Entrances), label);
                Assert.That(plan.Packed.Count, Is.EqualTo(preset.Workshops), label);
                foreach (var cell in plan.Packed.Keys)
                    Assert.That(SProtoMan.Index(plan.Fixtures[cell]).HasComp<EntityStorageComponent>(SEntMan.ComponentFactory), Is.True, label);
                Assert.That(plan.Surface.Values.Concat(plan.Packed.Values.SelectMany(items => items)), Is.Unique, label);
                var open = plan.Tiles.Keys.Where(cell => !plan.Fixtures.TryGetValue(cell, out var item) ||
                    item == preset.InteriorDoor).ToHashSet();
                var rooms = plan.Rooms.SelectMany(room => room.Cells).Concat(plan.HallwayTiles).ToHashSet();
                Assert.That(rooms.Count, Is.EqualTo(plan.Rooms.Sum(r => r.Cells.Count) + plan.HallwayTiles.Count), label);
                // A one-tile route must stay passable even if every remaining cargo slot fills.
                open.ExceptWith(plan.Alcoves);
                if (plan.Method != StructureMethod.Partition)
                    Assert.That(open.Contains(Vector2i.Zero), Is.True, $"Obstructed scanner target on {label}");
                Assert.That(plan.HallwayTiles.All(open.Contains), Is.True, label);
                Assert.That(plan.Hallways.Sum(h => (h.Max.X - h.Min.X + 1) * (h.Max.Y - h.Min.Y + 1)),
                    Is.EqualTo(plan.HallwayTiles.Count), label);
                foreach (var room in plan.Rooms)
                {
                    var aisle = room.Cells.Where(open.Contains).ToHashSet();
                    Assert.That(aisle, Is.Not.Empty, label);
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
                    if (exterior && preset.ExteriorWall != null && preset.ExteriorWall != preset.Wall)
                        Assert.That(item, Is.Not.EqualTo(preset.Wall), label);
                    if (exterior && preset.ReinforcedWindow != null && preset.ReinforcedWindow != preset.Window)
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

    [TestPrototypes]
    private static readonly string MethodLayouts = string.Join("\n", Enum.GetValues<StructureMethod>().Select(method => $$"""
        - type: structureLayout
          id: TestWreck{{method}}
          size: 37,33
          minRoom: 3
          maxRoom: 7
          targetRooms: 14
          annexChance: 1
          layoutWeights:
            {{method}}: 1
          wall: WallSolid
          window: Window
          passage: FloorSteel
          rooms:
          - floor: FloorSteel
            fixtures: []
        """));

    [Test]
    public async Task WreckVariety()
    {
        await Server.WaitAssertion(() =>
        {
            var directions = new[] { Vector2i.Right, Vector2i.Up, -Vector2i.Right, -Vector2i.Up };
            foreach (var method in Enum.GetValues<StructureMethod>())
            {
                // Force each method independently, including those omitted by the live preset.
                var preset = SProtoMan.Index<StructurePrototype>($"TestWreck{method}");
                var layouts = new HashSet<string>();
                var turns = false;
                var irregular = false;
                for (var seed = 0; seed < 64; seed++)
                {
                    var plan = StructureGenerator.Generate(preset, seed);
                    if (plan.Method != method)
                    {
                        Assert.That(plan.Method, Is.EqualTo(StructureMethod.Partition), $"{method} seed {seed}");
                        continue;
                    }
                    if (method == StructureMethod.Graph)
                        Assert.That(plan.HallwayWeight, Is.InRange(1d, 64d), $"seed {seed}");
                    var cells = plan.Tiles.Keys;
                    layouts.Add(string.Join(" ", cells.OrderBy(c => c.Y).ThenBy(c => c.X)));
                    irregular |= plan.Rooms.Any(r => r.Cells.Count < (r.Max.X - r.Min.X + 1) * (r.Max.Y - r.Min.Y + 1));
                    var halls = plan.HallwayTiles;
                    foreach (var cell in halls)
                    foreach (var d in directions)
                    {
                        var side = new Vector2i(-d.Y, d.X);
                        turns |= halls.Contains(cell + d) && halls.Contains(cell + side) && !halls.Contains(cell + d + side);
                    }
                }
                if (method == StructureMethod.Partition)
                    Assert.That(irregular, Is.True);
                else
                {
                    Assert.That(layouts.Count, Is.GreaterThan(1), method.ToString());
                    Assert.That(turns, Is.True, method.ToString());
                }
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
        var field = new SpaceBlockWreckField
        {
            CompactWidth = 9, LargeWidth = 17, SectorSize = 32, ArenaRadius = 1000,
            LoadRadius = 96, UnloadRadius = 130, ApproachDistance = 10, GridClearance = 6,
            OuterLargeChance = 0.1f, CenterLargeChance = 0.95f, FalloffDistance = 200,
            Kinds = [WreckKind.Clinic],
            Sizes =
            {
                [WreckSize.Compact] = new WreckHull { GuardChance = 0 },
                [WreckSize.Large] = new WreckHull { GuardChance = 1 },
            },
        };
        field.Validate();
        var near = 0;
        var far = 0;
        for (var seed = 0; seed < 1000; seed++)
        {
            field.Seed = seed;
            if (field.SitesFor(new Vector2i(0, 2)).First().Size == WreckSize.Large) near++;
            if (field.SitesFor(new Vector2i(0, 20)).First().Size == WreckSize.Large) far++;
        }
        Assert.That(far, Is.Positive);
        Assert.That(near, Is.GreaterThan(2 * far));
        var slots = new HashSet<Vector2i>();
        for (var x = -6; x <= 6; x++)
        for (var y = 2; y <= 8; y++)
        {
            var sector = new Vector2i(x, y);
            var sites = field.SitesFor(sector).ToArray();
            Assert.That(sites, Has.Length.EqualTo(sites[0].Size == WreckSize.Large ? 1 : 4));
            foreach (var site in sites)
            {
                Assert.That(slots.Add(site.Slot), Is.True);
                Assert.That(site.Kind, Is.EqualTo(WreckKind.Clinic));
                Assert.That(site.Guarded, Is.EqualTo(site.Size == WreckSize.Large));
                Assert.That(site.Approach, Is.EqualTo(site.Size == WreckSize.Large ? 18f : 14f));
                var side = site.Size == WreckSize.Large ? field.SectorSize : field.SectorSize / 2f;
                var origin = site.Size == WreckSize.Large ? sector : site.Slot;
                var offset = site.Position - (Vector2) origin * side;
                var margin = (site.Width + field.GridClearance) / 2f;
                Assert.That(offset.X, Is.InRange(margin, side - margin));
                Assert.That(offset.Y, Is.InRange(margin, side - margin));
            }
        }
        field.ArenaRadius = 100;
        field.Viewers.Add(new Vector2(70, 0));
        field.Survey();
        Assert.That(field.Pending.Count, Is.Positive);
        while (field.Pending.TryDequeue(out var queued, out _))
        {
            var corner = Vector2.Abs(queued.Position - field.Armory) + new Vector2(queued.Width / 2f);
            Assert.That(corner.Length(), Is.LessThanOrEqualTo(field.ArenaRadius));
        }
        field.UnloadRadius = field.LoadRadius;
        Assert.Throws<InvalidOperationException>(field.Validate);
        field.UnloadRadius = 130;

        field.ApproachDistance = 0;
        // Only the inner compact slot clears the rim, even when the roll always selects a large hull.
        field.CenterLargeChance = field.OuterLargeChance = 1;
        field.ArenaRadius = 48;
        var edge = field.SitesFor(new Vector2i(1, 0)).Single();
        Assert.That(edge.Size, Is.EqualTo(WreckSize.Compact));
        Assert.That(edge.Slot, Is.EqualTo(new Vector2i(2, 0)));

        field.ArenaRadius = 100;
        field.CenterLargeChance = field.OuterLargeChance = 0;
        var siblings = field.SitesFor(new Vector2i(1, 0)).ToArray();
        var target = siblings[0];
        field.Viewers[0] = target.Position + new Vector2(target.Width / 2f - 0.1f);
        field.Survey();
        Assert.That(field.Pending.UnorderedItems.Select(pair => pair.Element.Slot), Does.Not.Contain(target.Slot));
        field.Viewers[0] = target.Position - new Vector2(20, 0);
        field.Survey();
        Assert.That(field.Pending.UnorderedItems.Select(pair => pair.Element.Slot), Does.Contain(target.Slot));
        field.Visited.Add(target.Slot);
        field.Survey();
        var pending = field.Pending.UnorderedItems.Select(pair => pair.Element.Slot).ToArray();
        Assert.That(pending, Does.Not.Contain(target.Slot));
        Assert.That(pending, Is.SupersetOf(siblings.Skip(1).Select(site => site.Slot)));
        field.LoadRadius = 11; // Inside a 17-wide hull's corner, even with no extra approach distance.
        Assert.Throws<InvalidOperationException>(field.Validate);
        field.LoadRadius = 96;
        field.SectorSize = 2 * (field.CompactWidth + field.GridClearance) - 1;
        Assert.Throws<InvalidOperationException>(field.Validate);
    }

    [Test]
    public void WreckLootOdds()
    {
        var profile = new WreckProfile { Rare = ["TestWreckGuard"], Supplies = ["TestWreckStack"] };
        var loot = new WreckLoot
        {
            JackpotPercent = 100, CanisterPercent = 100, Jackpots = ["TestWreckReplacement"],
            Canisters = ["TestWreckUnlimited"], Common = ["TestWreckSingle"],
        };
        loot.Validate([profile]);
        var roll = loot.Roll(profile, 42);
        Assert.That(roll.Bonus, Is.EqualTo(loot.Jackpots.Single()));
        Assert.That(roll.Canister, Is.EqualTo(loot.Canisters.Single()));
        Assert.That(loot.RollSupplies(profile, 42, 1, new()), Is.EqualTo(loot.Common));
        loot.RarePercent = 100;
        Assert.Throws<InvalidOperationException>(() => loot.Validate([profile]));
        loot.JackpotPercent = 0;
        loot.CanisterPercent = 0;
        loot.ProfileSupplyFraction = 1;
        loot.Validate([profile]);
        roll = loot.Roll(profile, 42);
        Assert.That(roll.Bonus, Is.EqualTo(profile.Rare.Single()));
        Assert.That(roll.Canister, Is.Null);
        Assert.That(loot.RollSupplies(profile, 42, 1, new()), Is.EqualTo(profile.Supplies));
    }

    [Test]
    public async Task QueuedWreckRechecksPlayerClearance()
    {
        await Start(explore: true);
        var transform = Server.System<SharedTransformSystem>();
        WreckSite target = default;
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            field.NextSurvey = TimeSpan.MaxValue;
            field.Viewers.Clear();
            field.Viewers.Add(new Vector2(2200, -1800));
            field.Survey();
            target = field.Pending.Peek();
            // Reach the site in open space before its turn in the construction queue.
            transform.SetMapCoordinates(Player, new MapCoordinates(target.Position, transform.GetMapCoordinates(Player).MapId));
            Assert.That(SComp<TransformComponent>(Player).GridUid, Is.Null);
        });
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(field.Loaded.ContainsKey(target.Slot), Is.False);
            Assert.That(field.Pending.UnorderedItems.Select(pair => pair.Element.Slot), Does.Not.Contain(target.Slot));
        });
    }

    [Test]
    public async Task ExploreAndReturn()
    {
        await Start(explore: true);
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
            Assert.That(first[0].Site.Guarded, Is.True);
            Assert.That(first[0].Guards, Is.Not.Empty);
            foreach (var wreck in first.Skip(1))
                originalLoot.Add(wreck.Site.Slot, Items(wreck));
            // Remove an item at range, without triggering a visit in person.
            SEntMan.DeleteEntity(first[0].Objects[0].Uid);
            transform.SetWorldPosition(Player, new Vector2(2200, -1800));
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(SEntMan.Deleted(first[0].Grid), Is.False);
            Assert.That(field.Visited, Does.Contain(first[0].Site.Slot));
            AssertGuardCount(first[0]);
            foreach (var wreck in first.Skip(1))
            {
                Assert.That(SEntMan.Deleted(wreck.Grid), Is.True, $"Leaked {wreck.Site.Kind} at {wreck.Site.Position}");
                Assert.That(wreck.Objects.All(o => SEntMan.Deleted(o.Uid)), Is.True);
            }
            Assert.That(field.Loaded, Is.Not.Empty);
            Assert.That(field.Loaded.Values.All(w => w.Site.Slot.X > 0 && w.Site.Slot.Y < 0), Is.True);
            transform.SetWorldPosition(Player, original);
        });
        await Pair.RunTicksSync(96);
        await Server.WaitAssertion(() =>
        {
            var field = Sites.Field;
            Assert.That(field.Loaded.ContainsKey(first[0].Site.Slot), Is.False);
            Assert.That(field.Visited.Count, Is.EqualTo(1));
            foreach (var wreck in first.Skip(1))
            {
                var rebuilt = field.Loaded[wreck.Site.Slot];
                Assert.That(rebuilt.Site, Is.EqualTo(wreck.Site));
                Assert.That(rebuilt.Rotation, Is.EqualTo(wreck.Rotation));
                Assert.That(rebuilt.Guards, Is.EqualTo(wreck.Guards));
                Assert.That(Items(rebuilt), Is.EqualTo(originalLoot[wreck.Site.Slot]));
                Assert.That(rebuilt.Objects.Select(o => (o.Cell, o.Count)), Is.EqualTo(wreck.Objects.Select(o => (o.Cell, o.Count))));
            }
        });
    }

    [Test]
    public async Task UntouchedSectorsUnloadDuringLongTrips()
    {
        await Start(explore: true);
        var transform = Server.System<SharedTransformSystem>();
        int GridCount()
        {
            var map = transform.GetMapCoordinates(Player).MapId;
            return SEntMan.AllEntities<MapGridComponent>().Count(e => transform.GetMapCoordinates(e.Owner).MapId == map);
        }
        var permanent = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sites.Field.Loaded, Is.Not.Empty);
            permanent = GridCount() - Sites.Field.Loaded.Count;
        });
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
                var origin = new Vector2i((int) MathF.Floor(viewer.X / field.SectorSize),
                    (int) MathF.Floor(viewer.Y / field.SectorSize));
                var reach = (int) MathF.Ceiling(field.LoadRadius / field.SectorSize);
                var expected = 0;
                for (var x = -reach; x <= reach; x++)
                for (var y = -reach; y <= reach; y++)
                foreach (var site in field.SitesFor(origin + new Vector2i(x, y)))
                {
                    var distance = Vector2.Distance(site.Position, viewer);
                    if (distance <= 36 || distance > field.LoadRadius)
                        continue;
                    expected++;
                    Assert.That(field.Loaded.ContainsKey(site.Slot), Is.True, $"Missing wreck at {site.Position}");
                }
                Assert.That(expected, Is.Positive);
                Assert.That(field.Loaded.Values.All(w =>
                    Vector2.Distance(w.Site.Position, viewer) <= field.LoadRadius), Is.True);
                Assert.That(field.Visited, Is.Empty);
                Assert.That(GridCount(), Is.EqualTo(permanent + field.Loaded.Count));
            });
        }
    }

    [Test]
    public async Task ClaimedWreckLeavesItsSlot()
    {
        await Start(explore: true);
        var transform = Server.System<SharedTransformSystem>();
        UnvisitedWreck site = default;
        await Server.WaitAssertion(() =>
        {
            // With zero approach distance, boarding near a corner must still activate this 15-wide hull.
            var corner = SpaceBlockWreckPlan.Center + new Vector2i(6, 6);
            site = Sites.Field.Loaded.Values.First(w => w.Objects.All(obj => obj.Cell != corner));
            var map = Server.System<SharedMapSystem>();
            var grid = SComp<MapGridComponent>(site.Grid);
            Assert.That(map.GetTileRef(site.Grid, grid, corner).Tile.IsEmpty, Is.False);
            transform.SetCoordinates(Player, map.GridTileToLocal(site.Grid, grid, corner));
            Sites.Field.NextSurvey = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Sites.Field.Visited, Does.Contain(site.Site.Slot));
            AssertGuardCount(site);
            Assert.That(Sites.Field.Loaded.ContainsKey(site.Site.Slot), Is.False);
            transform.SetWorldPosition(site.Grid, new Vector2(-1900, 1300));
        });
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(SComp<TransformComponent>(Player).GridUid, Is.EqualTo(site.Grid));
            Assert.That(Sites.Field.Loaded, Is.Not.Empty);
            transform.SetWorldPosition(Player, site.Site.Position + new Vector2(45, 0));
        });
        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(Sites.Field.Loaded.ContainsKey(site.Site.Slot), Is.False);
        });
    }
}
