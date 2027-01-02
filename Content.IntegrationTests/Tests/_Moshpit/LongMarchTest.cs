#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Moshpit.Shared.Structures;
using Content.Server.Atmos.Components;
using Content.Server.Power.Components;
using Content.Shared.Access.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Pinpointer;
using Content.Shared.Power;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using SpriteSystem = Robust.Client.GameObjects.SpriteSystem;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class LongMarchTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string Layout = """
        - type: entity
          id: TestMarchResident
          parent: MobXenoDrone
          components:
          - type: MarchHunter

        - type: structureLayout
          id: TestMarch
          size: 15,13
          minRoom: 6
          doorChance: 1
          wall: WallSolid
          window: Window
          passage: FloorSteelMono
          supplies:
            worktops: [Table]
            items: {}
          rooms:
          - floor: FloorSteel
            fixtures: [Table]

        - type: marchStock
          id: TestMarchStock
          rolls: 1
          baseChance: 1
          isolatedChance: 1
          smallRoomArea: 25
          isolationRadius: 4
          isolationWeight: 1
          maxItemSize: Normal
          maxStack: 1
          fixtures:
            CrateGenericSteel: { extras: [MarchHandheldMap] }

        # A monitor at full load uses exactly one generator. Adding a door needs another.
        - type: entity
          id: TestMarchGenerator
          parent: GeneratorRTG
          components:
          - type: PowerSupplier
            supplyRate: 100

        - type: entity
          id: TestMarchMonitor
          parent: ComputerPowerMonitoring
          components:
          - type: ApcPowerReceiver
            powerLoad: 10
          - type: PowerState
            idlePowerDraw: 10
            workingPowerDraw: 100

        - type: marchPower
          id: TestMarchPower
          brokenConsole: ComputerBroken
          consoleChance: 0
          consoles: {}
          engineeringTheme: General
          generatorSites: [Table, ReinforcedWindow]
          utilitySites: []
          portableChance: 0
          portables: [PortableGeneratorJrPacman]
          islandChance: 1
          wiringRange: 13
          generator: TestMarchGenerator
          substation: SubstationBasic
          pillar: WallSolid
          apc: APCBasic
          monitor: TestMarchMonitor
          highVoltage: CableHV
          mediumVoltage: CableMV
          lowVoltage: CableApcExtension

        - type: longMarchPreview
          id: TestMarchPreview

        """ + Parameters + "\n" + """
        - type: longMarchPreview
          id: TestMarchFinds
          finds:
            alternativeChance: 1
            jackpotChance: 1
            alternatives:
              General: [{ weight: 1, items: [Wrench] }]
            jackpots: [{ weight: 1, items: [Pen, Pen] }]

        """ + Parameters + "\n" + """
        - type: longMarchPreview
          id: TestMarchContours

        """ + Building + "\n" + """
            contourSpan: 20
            jumpSize: 150
        """ + "\n" + Defaults + "\n" + """
        - type: longMarchPreview
          id: TestMarchWithPower
          power: TestMarchPower

        """ + Parameters + "\n" + """
        - type: longMarchPreview
          id: TestMarchWithBlackouts

        """ + Parameters + "\n" + """
            blackouts: { span: 24, chance: 0.5, fixtureChance: 0.5, outageChance: 1, burnedChance: 0 }

        - type: longMarchPreview
          id: TestMarchParallel

        """ + Parallel + "\n" + Lighting + "\n" + """
        - type: longMarchPreview
          id: TestMarchCrossings

        """ + Parallel + "\n" + """
            crossingSpacing: 8
        """ + "\n" + Lighting + "\n" + """
        - type: longMarchPreview
          id: TestMarchWithClosets
          hallwayClosets: { fixtures: { LockerSteel: 1 }, chance: 1 }

        """ + Common + "\n" + """
            presets:
            - weight: 1
              values:
                HallChance: 100
                HallLength: 12
                HallWidth: 6
                Bias: 0
                RoomScale: 100
                MergeChance: 0
                LoopChance: 0
                WideChance: 0
                WindowChance: 100
        """ + "\n" + Lighting;

    private const string Lighting = """
          lighting:
            tube: AlwaysPoweredWallLight
            post: LightPostSmall
            burned: MarchBurnedTube
            department: {}
            spacing: 5
            separation: 3
            outageChance: 0
            burnedChance: 0
        """;

    private const string Building = """
          layout: TestMarch
          doors:
            junctionChance: 1
            openChance: 0.5
            utilityChance: 0.25
            utility: [WoodDoor]
            department: { General: [AirlockSecurityLocked] }
          stock: TestMarchStock
          maps:
            wall: MarchStationMap
            handheld: MarchHandheldMap
            spawnRange: 6
            chance: 0.1
            separation: 4
            radius: 34
            maxOffset: 96
          lootChance: 1
          loot:
            General:
            - weight: 1
              items: [Pen, Crowbar]
          furnishing:
            baySize: 8
            biasSpan: 30
            localWeight: 3
            uses:
              General:
              - weight: 1
                floor: FloorSteel
                accent: FloorWhite
                pattern: Edge
                density: 0.15
                fixtures: [Table, ReinforcedWindow, CrateGenericSteel]
                # Only installed circuits supply this monitor, never the original room furniture.
                fabrication: { chance: 1, sites: [TestMarchMonitor], machines: [Autolathe] }
                layouts: []
            largeThreshold: 0
            largeChance: 0
            bankThreshold: 0
            bankChance: 0
            alignChance: 0
          architecture:
            coherence: 8
            minHall: 5
            roomSpread: 2
            circulationBias: 0
            endBias: 0
            flankBias: 0
            regionSize: 48
            blend: 0
            drift: 0
            driftSpan: 16
            themeChance: 0
            fields:
              HallChance: { min: 0, max: 100, unit: 1 }
              HallLength: { min: 5, max: 12, unit: 1 }
              HallWidth: { min: 1, max: 6, unit: 1 }
              Bias: { min: -100, max: 100, unit: 1 }
              RoomScale: { min: 0, max: 100, unit: 1 }
              MergeChance: { min: 0, max: 100, unit: 1 }
              LoopChance: { min: 0, max: 100, unit: 1 }
              WideChance: { min: 0, max: 100, unit: 1 }
              WindowChance: { min: 0, max: 100, unit: 1 }
        """;

    private const string Common = Building + "\n" + """
            domainSize: 20
            jumpChance: 0
            jumpSize: 0
        """;

    private const string Parallel = Common + "\n" + """
            presets:
            - weight: 1
              values:
                HallChance: 100
                HallLength: 12
                HallWidth: 3
                Bias: 100
                RoomScale: 100
                MergeChance: 0
                LoopChance: 0
                WideChance: 0
                WindowChance: 0
        """;

    private const string Parameters = Common + "\n" + Defaults;

    private const string Defaults = """
            presets:
            - weight: 1
              values:
                HallChance: 30
                HallLength: 10
                HallWidth: 3
                Bias: 0
                RoomScale: 100
                MergeChance: 35
                LoopChance: 65
                WideChance: 80
                WindowChance: 100
        """ + "\n" + Lighting;

    private LongMarchPreviewPrototype Preview()
    {
        ProtoId<LongMarchPreviewPrototype> id = "TestMarchPreview";
        return SProtoMan.Index(id);
    }

    [Test]
    public void DetourRewardFollowsWalkingDistanceEvenWithAnotherHallBehindTheWall()
    {
        const int radius = 8;
        var routes = new MarchRoutes(radius);
        var tiles = new MarchTiles();
        for (var i = -radius; i <= radius; i++)
        {
            tiles[new Vector2i(i, 0)] = 1;
            tiles[new Vector2i(i, radius + 1)] = 0;
            tiles[new Vector2i(i, radius + 2)] = 2;
        }
        for (var i = 1; i <= radius; i++)
            tiles[new Vector2i(0, i)] = 3;
        Assert.That(routes.Detour(tiles, Vector2i.Zero), Is.Zero);
        Assert.That(routes.Detour(tiles, new Vector2i(0, radius / 2)), Is.EqualTo(0.5));
        Assert.That(routes.Detour(tiles, new Vector2i(0, radius)), Is.EqualTo(1));

        // Open a shortcut to the parallel hall. The same branch now provides through travel.
        tiles[new Vector2i(0, radius + 1)] = -2;
        Assert.That(routes.Detour(tiles, new Vector2i(0, radius)), Is.Zero);
    }

    [Test]
    public async Task AlternativeAndJackpotShareTheWinningWorktop()
    {
        await Server.WaitAssertion(() =>
        {
            var normal = Preview();
            ProtoId<LongMarchPreviewPrototype> id = "TestMarchFinds";
            var finds = SProtoMan.Index(id);
            MarchSection Generate(LongMarchPreviewPrototype preview) => new MarchPlan(-37, preview,
                SProtoMan.Index(preview.Layout), SProtoMan, SEntMan.ComponentFactory).Advance(Vector2i.Zero, int.MaxValue)!;
            var before = Generate(normal);
            var after = Generate(finds);
            Assert.That(after.Drops, Is.Not.Empty);
            Assert.That(after.Drops.Keys, Is.EquivalentTo(before.Drops.Keys));
            foreach (var items in after.Drops.Values)
                Assert.That(items, Is.EqualTo(new EntProtoId[] { "Wrench", "Pen", "Pen" }));
        });
    }

    [Test]
    public async Task RoomUsesHavePlayableFloorsAndReachableArrangements()
    {
        await Server.WaitAssertion(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var layouts = new HashSet<ProtoId<RoomArrangementPrototype>>();
            foreach (var preview in SProtoMan.EnumeratePrototypes<LongMarchPreviewPrototype>())
            foreach (var use in preview.Furnishing.Uses.Values.SelectMany(uses => uses))
            {
                // Tile migration aliases work on saved maps but cannot be placed by a live generator.
                Assert.That(tiles[use.Floor].TileId, Is.Not.EqualTo(Tile.Empty.TypeId));
                Assert.That(tiles[use.Accent].TileId, Is.Not.EqualTo(Tile.Empty.TypeId));
                layouts.UnionWith(use.Layouts);
                layouts.UnionWith(use.LargeLayouts);
                if (use.Centerpiece is { } centerpiece)
                    layouts.Add(centerpiece);
            }

            // Even in an empty room a group with a buried fixture would silently fail every fit.
            Vector2i[] directions = [Vector2i.Up, Vector2i.Right, Vector2i.Down, Vector2i.Left];
            foreach (var id in layouts)
            {
                var group = SProtoMan.Index(id);
                var occupied = group.Props.Select(prop => prop.Offset).ToHashSet();
                foreach (var prop in group.Props)
                {
                    var message = $"{id} blocks access to {prop.Entity} at {prop.Offset}";
                    if (SProtoMan.Index(prop.Entity).TryComp<EntityStorageComponent>(out var storage, SEntMan.ComponentFactory)
                        && storage.EnteringOffset != Vector2.Zero)
                    {
                        var offset = Angle.FromDegrees(90 * prop.Facing).RotateVec(storage.EnteringOffset);
                        Assert.That(occupied.Contains(prop.Offset + (Vector2i) offset.Rounded()), Is.False, message);
                    }
                    else
                        Assert.That(directions.Any(dir => !occupied.Contains(prop.Offset + dir)), Is.True, message);
                }
            }
        });
    }

    [Test]
    public async Task MixedPlansPreserveFurnishedSectionsAcrossGrowthBudgets()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var preview in SProtoMan.EnumeratePrototypes<LongMarchPreviewPrototype>())
            {
                if (preview.Architecture.Mix == null)
                    continue;
                var layout = SProtoMan.Index(preview.Layout);
                MarchPlan Create() => new(7, preview, layout, SProtoMan, SEntMan.ComponentFactory);
                var staged = Create();
                var initial = staged.Advance(Vector2i.Zero, int.MaxValue)!;
                var far = new Vector2i(-3, 2);
                var direct = Create();
                var expected = direct.Advance(far, int.MaxValue)!;
                MarchSection? actual = null;
                for (var i = 0; i < 10000 && actual == null; i++)
                    actual = staged.Advance(far, 127);
                Assert.That(actual, Is.Not.Null);
                Compare(expected, actual!);
                Compare(initial, direct.Advance(Vector2i.Zero, 0)!);
                Compare(initial, staged.Advance(Vector2i.Zero, 0)!);
            }
        });

        static void Compare(MarchSection a, MarchSection b)
        {
            Assert.That(b.Plan.Tiles, Is.EqualTo(a.Plan.Tiles));
            Assert.That(b.Plan.Fixtures, Is.EqualTo(a.Plan.Fixtures));
            Assert.That(b.Plan.Rotations, Is.EqualTo(a.Plan.Rotations));
            Assert.That(b.DoorOpen, Is.EqualTo(a.DoorOpen));
            Assert.That(b.Drops, Is.EqualTo(a.Drops));
            Assert.That(b.Lights, Is.EqualTo(a.Lights));
            Assert.That(b.Displays, Is.EqualTo(a.Displays));
            Assert.That(b.Utilities, Is.EquivalentTo(a.Utilities));
        }
    }

    [TestCase("TestMarchPreview")]
    [TestCase("TestMarchContours")]
    public async Task GrowthOrderAndBudgetPreserveCompletedSections(string id)
    {
        await Server.WaitAssertion(() =>
        {
            var preview = SProtoMan.Index<LongMarchPreviewPrototype>(id);
            var layout = SProtoMan.Index(preview.Layout);
            var plan = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var direct = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var far = new Vector2i(-4, 3);
            var origin = plan.Advance(Vector2i.Zero, int.MaxValue)!;
            Assert.That(origin.Plan.Fixtures.Keys, Does.Not.Contain(Vector2i.Zero));
            Assert.That(origin.Drops, Is.Not.Empty);
            var maps = preview.Maps!;
            Assert.That(origin.Displays.Any(pair => pair.Value.Entity == maps.Handheld
                ? pair.Key.LengthSquared <= 1 && !origin.Plan.Fixtures.ContainsKey(pair.Key)
                : pair.Key.LengthSquared <= maps.SpawnRange * maps.SpawnRange &&
                  origin.Plan.Fixtures.GetValueOrDefault(pair.Key) == layout.Wall), Is.True);
            Assert.That(origin.Displays.Keys.Any(at => plan.SurveyCenter(at) == Vector2i.Zero), Is.True);
            var expected = direct.Advance(far, int.MaxValue)!;
            var staged = plan.Advance(far, 1);
            Assert.That(staged, Is.Null);
            for (var i = 0; staged == null && i < 10000; i++)
                staged = plan.Advance(far, 11);
            Assert.That(staged, Is.Not.Null);
            Assert.That(staged!.Plan.Tiles, Is.EqualTo(expected.Plan.Tiles));
            Assert.That(staged.Plan.Fixtures, Is.EqualTo(expected.Plan.Fixtures));
            Assert.That(staged.Plan.Rotations, Is.EqualTo(expected.Plan.Rotations));
            Assert.That(staged.DoorOpen, Is.EqualTo(expected.DoorOpen));
            Assert.That(staged.Drops, Is.EqualTo(expected.Drops));
            Assert.That(staged.Lights, Is.EqualTo(expected.Lights));
            Assert.That(origin.Lights, Is.Not.Empty);
            Assert.That(origin.Plan.Tiles.Values, Does.Contain(preview.Furnishing.Uses[RoomTheme.General][0].Accent));
            var again = plan.Advance(Vector2i.Zero, 0)!;
            Assert.That(again.Lights, Is.EqualTo(origin.Lights));
            Assert.That(again.Displays, Is.EqualTo(origin.Displays));
            Assert.That(direct.Advance(Vector2i.Zero, 0)!.Displays, Is.EqualTo(origin.Displays));
            Assert.That(again.Plan.Tiles, Is.EqualTo(origin.Plan.Tiles));
            Assert.That(again.Plan.Fixtures, Is.EqualTo(origin.Plan.Fixtures));
            Assert.That(again.DoorOpen, Is.EqualTo(origin.DoorOpen));
            Assert.That(again.Drops.Keys, Is.EquivalentTo(origin.Drops.Keys));
            foreach (var (cell, items) in again.Drops)
            {
                Assert.That(layout.Supplies!.Worktops, Does.Contain(again.Plan.Fixtures[cell]));
                Assert.That(items, Is.EqualTo(preview.Loot[RoomTheme.General].Single().Items));
            }
        });
    }

    [Test]
    public async Task LightsHaveClearPlacementAndSolidBackingAcrossSectionBoundaries()
    {
        await Server.WaitAssertion(() =>
        {
            var preview = Preview();
            var layout = SProtoMan.Index(preview.Layout);
            var plan = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var fixtures = new Dictionary<Vector2i, EntProtoId>();
            var mounts = new List<Vector2i>();
            var crossesBoundary = false;
            var posts = new HashSet<Vector2i>();
            for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
            {
                var index = new Vector2i(x, y);
                var center = layout.Size * index;
                var section = plan.Advance(index, int.MaxValue)!;
                foreach (var (cell, entity) in section.Plan.Fixtures)
                    fixtures.Add(center + cell, entity);
                // The outer ring supplies backing walls for lights on the inner perimeter.
                if (x is -2 or 2 || y is -2 or 2)
                    continue;
                foreach (var (cell, light) in section.Lights)
                {
                    Assert.That(section.Plan.Tiles.ContainsKey(cell), Is.True);
                    if (light.Entity == preview.Lighting.Post)
                    {
                        Assert.That(center + cell, Is.Not.EqualTo(Vector2i.Zero));
                        Assert.That(section.Plan.Fixtures.ContainsKey(cell), Is.False);
                        posts.Add(center + cell);
                        continue;
                    }
                    if (section.Plan.Fixtures.TryGetValue(cell, out var fixture))
                        Assert.That(layout.Supplies!.Worktops, Does.Contain(fixture), $"Blocked wall light at {center + cell}");
                    var support = cell + (Vector2i) light.Rotation.RotateVec(Vector2.UnitY).Rounded();
                    mounts.Add(center + support);
                    crossesBoundary |= !section.Plan.Tiles.ContainsKey(support);
                }
            }
            Assert.That(fixtures.Values, Does.Contain(layout.Window));
            Assert.That(posts, Is.Not.Empty);
            Assert.That(crossesBoundary, Is.True);
            foreach (var mount in mounts)
                Assert.That(fixtures[mount], Is.EqualTo(layout.Wall), $"Light mounted at {mount}");

            // A post has collision. Every approach must still be reachable without walking
            // through the post, even when the path around it crosses a section boundary.
            var steps = new[] { Vector2i.Left, Vector2i.Right, Vector2i.Up, Vector2i.Down };
            foreach (var post in posts)
            {
                var approaches = steps.Select(step => post + step).Where(at => !fixtures.ContainsKey(at)).ToArray();
                Assert.That(approaches, Is.Not.Empty, $"Enclosed post at {post}");
                var bounds = new Box2i(post - Vector2i.One, post + Vector2i.One);
                var reached = new HashSet<Vector2i>();
                var pending = new Queue<Vector2i>();
                pending.Enqueue(approaches[0]);
                while (pending.TryDequeue(out var at))
                {
                    if (!bounds.Contains(at) || fixtures.ContainsKey(at) || posts.Contains(at) || !reached.Add(at))
                        continue;
                    foreach (var step in steps)
                        pending.Enqueue(at + step);
                }
                Assert.That(approaches, Is.SubsetOf(reached), $"Post blocks a path at {post}");
            }
        });
    }

    [Test]
    public async Task RegionalBlackoutsThinFixturesWithoutChangingGrowth()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<LongMarchPreviewPrototype> id = "TestMarchWithBlackouts";
            var preview = SProtoMan.Index(id);
            var layout = SProtoMan.Index(preview.Layout);
            var plan = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var constant = new MarchPlan(-37, Preview(), layout, SProtoMan, SEntMan.ComponentFactory);
            var origin = plan.Advance(Vector2i.Zero, int.MaxValue)!;
            var bright = false;
            var dark = false;
            var missingTube = false;
            for (var y = -3; y <= 3; y++)
            for (var x = -3; x <= 3; x++)
            {
                var index = new Vector2i(x, y);
                var original = constant.Advance(index, int.MaxValue)!;
                var section = plan.Advance(index, int.MaxValue)!;
                Assert.That(section.Plan.Tiles, Is.EqualTo(original.Plan.Tiles));
                Assert.That(section.Plan.Fixtures, Is.EqualTo(original.Plan.Fixtures));
                // A failed tube remains mounted. A missing tube proves the density roll also took effect.
                missingTube |= original.Lights.Any(pair => pair.Value.Entity == preview.Lighting.Tube &&
                    !section.Lights.ContainsKey(pair.Key));
                if (section.Lights.Count == 0)
                    continue;
                bright |= section.Lights.Values.All(light => light.Entity != preview.Lighting.Burned);
                dark |= section.Lights.Values.All(light => light.Entity == preview.Lighting.Burned);
            }
            Assert.That(bright, Is.True, "No fully working section");
            Assert.That(dark, Is.True, "No section with only failed tubes");
            Assert.That(missingTube, Is.True, "Every tube was still mounted");
            Assert.That(origin.Lights.Values.Any(light => light.Entity != preview.Lighting.Burned), Is.True);
            Assert.That(plan.Advance(Vector2i.Zero, 0)!.Lights, Is.EqualTo(origin.Lights));
        });
    }

    [Test]
    public async Task ParallelHallsGainLateralDoorsIndependentOfStreamingOrder()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<LongMarchPreviewPrototype> plainId = "TestMarchParallel";
            ProtoId<LongMarchPreviewPrototype> linkedId = "TestMarchCrossings";
            var parallel = SProtoMan.Index(plainId);
            var crossings = SProtoMan.Index(linkedId);
            var layout = SProtoMan.Index(crossings.Layout);
            var before = new MarchPlan(-37, parallel, layout, SProtoMan, SEntMan.ComponentFactory);
            var after = new MarchPlan(-37, crossings, layout, SProtoMan, SEntMan.ComponentFactory);
            var distant = new MarchPlan(-37, crossings, layout, SProtoMan, SEntMan.ComponentFactory);
            distant.Advance(new Vector2i(9, -6), int.MaxValue);
            var added = 0;
            for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
            {
                var index = new Vector2i(x, y);
                var original = before.Advance(index, int.MaxValue)!;
                var section = after.Advance(index, int.MaxValue)!;
                var revisit = distant.Advance(index, int.MaxValue)!;
                Assert.That(section.DoorOpen, Is.EqualTo(revisit.DoorOpen));
                Assert.That(section.Plan.Tiles, Is.EqualTo(original.Plan.Tiles));
                foreach (var cell in section.DoorOpen.Keys)
                {
                    if (original.Plan.Fixtures.GetValueOrDefault(cell) == layout.Wall &&
                        !section.Plan.Rotations.ContainsKey(cell))
                        added++;
                }
            }
            // Horizontal halls need north/south movement through their long sides.
            Assert.That(added, Is.Positive);
        });
    }

    [Test]
    public async Task HallwayClosetsLeaveClearBypassesAcrossSectionBoundaries()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<LongMarchPreviewPrototype> id = "TestMarchWithClosets";
            var preview = SProtoMan.Index(id);
            var layout = SProtoMan.Index(preview.Layout);
            var plan = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var displays = new HashSet<Vector2i>();
            var closets = new HashSet<Vector2i>();
            var walls = new HashSet<Vector2i>();
            var passage = new HashSet<Vector2i>();
            var clear = new HashSet<Vector2i>();
            var inner = new Box2i(-layout.Size - layout.Size / 2, layout.Size + layout.Size / 2);
            for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
            {
                var index = new Vector2i(x, y);
                var center = layout.Size * index;
                var section = plan.Advance(index, int.MaxValue)!;
                foreach (var offset in section.Displays.Keys)
                    displays.Add(center + offset);
                foreach (var (cell, floor) in section.Plan.Tiles)
                {
                    var at = center + cell;
                    var occupied = section.Plan.Fixtures.TryGetValue(cell, out var fixture);
                    if (floor == layout.Passage && fixture != layout.Wall && fixture != layout.Window)
                        passage.Add(at);
                    if (!occupied)
                    {
                        if (floor == layout.Passage && !section.Lights.ContainsKey(cell))
                            clear.Add(at);
                    }
                    else if (fixture == layout.Wall && !section.Displays.ContainsKey(cell))
                        walls.Add(at);
                    else if (fixture == preview.HallwayClosets!.Fixtures.Keys.Single())
                    {
                        Assert.That(floor, Is.EqualTo(layout.Passage));
                        Assert.That(section.Lights.ContainsKey(cell), Is.False);
                        closets.Add(at);
                    }
                }
            }

            var gap = preview.Maps!.Separation;
            Assert.That(displays.Count, Is.GreaterThan(1));
            foreach (var at in displays)
                Assert.That(displays.Any(other => at != other && (at - other).LengthSquared < gap * gap), Is.False);

            Assert.That(closets, Does.Not.Contain(Vector2i.Zero));
            var directions = new[] { Vector2i.Left, Vector2i.Right, Vector2i.Up, Vector2i.Down };
            var sites = closets.Where(at => inner.Contains(at)).ToArray();
            var bypasses = new HashSet<int>();
            foreach (var at in sites)
            {
                var back = directions.Single(dir => walls.Contains(at + dir));
                var along = new Vector2i(back.Y, back.X);
                // A two-wide hall can spare one lane. Wider halls must keep both open.
                var lanes = Enumerable.Range(-1, 3).All(i => passage.Contains(at + along * i - back * 2)) ? 2 : 1;
                for (var i = -1; i <= 1; i++)
                for (var depth = 0; depth <= lanes; depth++)
                {
                    var cell = at + along * i - back * depth;
                    if (cell != at)
                        Assert.That(clear.Contains(cell), Is.True, $"Closet at {at} blocked at {cell}");
                }
                bypasses.Add(lanes);
                var nearby = new Box2i(at, at).Enlarged(2);
                Assert.That(closets.Count(other => nearby.Contains(other)), Is.EqualTo(1), $"Closets near {at}");
            }
            Assert.That(bypasses, Is.EquivalentTo(new[] { 1, 2 }));
        });
    }

    [Test]
    public async Task RemoteSurveyMatchesIndependentSectionsAndStaysFixedAsTheBuildingGrows()
    {
        await Server.WaitAssertion(() =>
        {
            var preview = Preview();
            var maps = preview.Maps!;
            var layout = SProtoMan.Index(preview.Layout);
            MarchPlan Plan() => new(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var plan = Plan();
            var direct = Plan();
            var origin = new Vector2i(-137, 83);
            var survey = plan.Survey(origin);
            Assert.That(survey.Advance(1), Is.Null);
            byte[]? cells = null;
            for (var i = 0; i < 10000 && cells == null; i++)
                cells = survey.Advance(53);
            Assert.That(cells, Is.Not.Null);

            var width = 2 * maps.Radius + 1;
            var sections = new Dictionary<Vector2i, MarchSection>();
            for (var i = 0; i < width * width; i++)
            {
                var delta = new Vector2i(i % width - maps.Radius, i / width - maps.Radius);
                var terrain = (MarchMapTile) cells![i];
                if (delta.LengthSquared > maps.Radius * maps.Radius)
                {
                    Assert.That(terrain, Is.EqualTo(MarchMapTile.Unknown));
                    continue;
                }
                var cell = origin + delta;
                var index = ((Vector2) (cell + layout.Size / 2) / (Vector2) layout.Size).Floored();
                if (!sections.TryGetValue(index, out var actual))
                {
                    actual = direct.Advance(index, int.MaxValue)!;
                    sections.Add(index, actual);
                }
                var tile = cell - index * layout.Size;
                var fixture = actual.Plan.Fixtures.GetValueOrDefault(tile);
                var expected = fixture == layout.Wall ? MarchMapTile.Wall :
                    fixture == layout.Window ? MarchMapTile.Window :
                    actual.DoorOpen.ContainsKey(tile) ? MarchMapTile.Door :
                    actual.Plan.Tiles[tile] == layout.Passage ? MarchMapTile.Passage : MarchMapTile.General;
                Assert.That(terrain, Is.EqualTo(expected), $"Survey disagreed at {cell}");
            }
            plan.Advance(new Vector2i(16, 0), int.MaxValue);
            Assert.That(plan.Survey(origin).Advance(int.MaxValue), Is.EqualTo(cells));
            foreach (var (index, actual) in sections)
                Assert.That(plan.Advance(index, int.MaxValue)!.Plan.Fixtures, Is.EqualTo(actual.Plan.Fixtures));
        });
    }

    [Test]
    public async Task SurveyCentersSampleTheWholeDiskByArea()
    {
        await Server.WaitAssertion(() =>
        {
            var preview = Preview();
            var radius = preview.Maps!.MaxOffset;
            var plan = new MarchPlan(-37, preview, SProtoMan.Index(preview.Layout), SProtoMan, SEntMan.ComponentFactory);
            var inner = 0;
            const int count = 4096;
            for (var i = 0; i < count; i++)
            {
                var spawn = new Vector2i(i % 64 - 32, i / 64 - 32);
                var offset = plan.SurveyCenter(spawn) - spawn;
                Assert.That(offset.LengthSquared, Is.AtMost(radius * radius));
                if (offset.LengthSquared <= radius * radius / 4)
                    inner++;
            }
            // Half the radius covers one quarter of the area. A uniform distance would give half.
            Assert.That(inner, Is.InRange(count / 5, count * 3 / 10));
        });
    }

    [Test]
    public async Task PausedDoorsStartUnrestrictedWithMatchingSpriteAndCollision()
    {
        var map = Server.System<SharedMapSystem>();
        var xform = Server.System<SharedTransformSystem>();
        MapId id = default;
        EntityUid grid = default, viewer = default, openAirlock = default;
        await Server.WaitAssertion(() =>
        {
            id = Server.System<InfiniteBuildingSystem>().Create(Preview(), -37);
            grid = map.GetMap(id);
            viewer = SSpawnAtPosition(null, new EntityCoordinates(grid, new Vector2(0.5f)));
            Server.PlayerMan.SetAttachedEntity(ServerSession, viewer);
        });
        await Pair.RunTicksSync(24);
        await Server.WaitAssertion(() =>
        {
            var doors = SComp<InfiniteBuildingComponent>(grid).Loaded.Values.SelectMany(list => list)
                .Where(e => SEntMan.HasComponent<DoorComponent>(e)).ToArray();
            Assert.That(doors.Any(e => !SEntMan.HasComponent<AirlockComponent>(e)), Is.True);
            Assert.That(doors.Any(e => SComp<DoorComponent>(e).State == DoorState.Closed), Is.True);
            foreach (var uid in doors)
            {
                var door = SComp<DoorComponent>(uid);
                Assert.That(SComp<MetaDataComponent>(uid).EntityPaused, Is.True);
                Assert.That(SEntMan.HasComponent<AccessReaderComponent>(uid), Is.False);
                Assert.That(door.NextStateChange, Is.Null);
                Assert.That(door.Partial, Is.False);
                var closed = door.State == DoorState.Closed;
                Assert.That(SComp<PhysicsComponent>(uid).CanCollide, Is.EqualTo(closed));
                Assert.That(SComp<OccluderComponent>(uid).Enabled, Is.EqualTo(closed && door.Occludes));
                Assert.That(SComp<AirtightComponent>(uid).AirBlocked, Is.EqualTo(closed));
            }
            openAirlock = doors.First(e => SEntMan.HasComponent<AirlockComponent>(e) &&
                SComp<DoorComponent>(e).State == DoorState.Open);
            xform.SetWorldPosition(viewer, xform.GetWorldPosition(openAirlock));
        });
        await Pair.RunTicksSync(12);
        await Client.WaitAssertion(() =>
        {
            var uid = ToClientUid(openAirlock);
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.TryGetLayer(uid, DoorVisualLayers.Base, out var layer, false), Is.True);
            Assert.That(layer!.State.Name, Is.EqualTo(CComp<DoorComponent>(uid).OpenSpriteState));
            Assert.That(CComp<PhysicsComponent>(uid).CanCollide, Is.False);
        });
        await Server.WaitPost(() =>
        {
            Server.PlayerMan.SetAttachedEntity(ServerSession, null);
            map.DeleteMap(id);
        });
    }

    [Test]
    public async Task NearbyDevicesShareCablesAndAddGenerationAcrossSectionBoundaries()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<LongMarchPreviewPrototype> preset = "TestMarchWithPower";
            var preview = SProtoMan.Index(preset);
            var power = SProtoMan.Index(preview.Power!.Value);
            var layout = SProtoMan.Index(preview.Layout);
            var plan = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            var sections = new Dictionary<Vector2i, MarchSection>();
            EntProtoId fabricator = preview.Furnishing.Uses[RoomTheme.General].Single().Fabrication!.Machines.Single();
            var apcs = new HashSet<Vector2i>();
            var lv = new HashSet<Vector2i>();
            var hv = new HashSet<Vector2i>();
            var substations = new HashSet<Vector2i>();
            var generators = new HashSet<Vector2i>();
            var doors = new List<Vector2i>();
            for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
            {
                var index = new Vector2i(x, y);
                var center = index * layout.Size;
                var section = plan.Advance(index, int.MaxValue)!;
                sections.Add(index, section);
                Assert.That(section.Plan.Fixtures.Values, Does.Not.Contain(fabricator),
                    "Fabricator replaced a dedicated monitor");
                foreach (var (offset, entity) in section.Utilities)
                {
                    Assert.That(section.Plan.Tiles.ContainsKey(offset), Is.True);
                    if (entity == power.Apc)
                        apcs.Add(center + offset);
                    if (entity == power.LowVoltage)
                        Assert.That(lv.Add(center + offset), Is.True);
                    if (entity == power.HighVoltage)
                        Assert.That(hv.Add(center + offset), Is.True);
                }
                foreach (var (offset, entity) in section.Plan.Fixtures)
                {
                    if (entity == power.Substation)
                        substations.Add(center + offset);
                    if (entity == power.Generator)
                        generators.Add(center + offset);
                    if (section.DoorOpen.ContainsKey(offset) &&
                        SProtoMan.Index(entity).HasComp<ApcPowerReceiverComponent>(SEntMan.ComponentFactory))
                        doors.Add(center + offset);
                }
            }

            var inner = layout.Size * 2 + layout.Size / 2 - Vector2i.One * power.WiringRange;
            bool Interior(Vector2i at) => Math.Abs(at.X) <= inner.X && Math.Abs(at.Y) <= inner.Y;
            var covered = doors.Where(Interior).Where(door => apcs.Any(apc =>
                Math.Abs(door.X - apc.X) + Math.Abs(door.Y - apc.Y) <= power.WiringRange)).ToArray();
            Assert.That(covered, Is.Not.Empty);
            Assert.That(covered, Is.SubsetOf(Connected(lv, apcs)));
            Assert.That(generators.Count, Is.GreaterThan(apcs.Count));
            Assert.That(generators.Where(Interior), Is.SubsetOf(Connected(hv, substations)));

            // Discover APCs and consumers in reverse order, then compare the clipped runs.
            var reverse = new MarchPlan(-37, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            foreach (var (index, expected) in sections.Reverse())
            {
                var actual = reverse.Advance(index, int.MaxValue)!;
                Assert.That(actual.Utilities, Is.EquivalentTo(expected.Utilities), $"Cable run in {index}");
                Assert.That(actual.Plan.Fixtures, Is.EqualTo(expected.Plan.Fixtures), $"Equipment in {index}");
            }
        });

        static HashSet<Vector2i> Connected(HashSet<Vector2i> cable, HashSet<Vector2i> terminals)
        {
            var reached = new HashSet<Vector2i>();
            var pending = new Queue<Vector2i>(terminals);
            while (pending.TryDequeue(out var at))
            {
                if (!cable.Contains(at) || !reached.Add(at))
                    continue;
                pending.Enqueue(at + Vector2i.Left);
                pending.Enqueue(at + Vector2i.Right);
                pending.Enqueue(at + Vector2i.Up);
                pending.Enqueue(at + Vector2i.Down);
            }
            return reached;
        }
    }

    [Test]
    public async Task CircuitsReconnectAfterStreamingAndCarriedMapsKeepTheirOriginalSurvey()
    {
        ProtoId<LongMarchPreviewPrototype> preset = "TestMarchWithPower";
        var preview = SProtoMan.Index(preset);
        var map = Server.System<SharedMapSystem>();
        var xform = Server.System<SharedTransformSystem>();
        var ui = Server.System<SharedUserInterfaceSystem>();
        var key = StationMapUiKey.Key;
        MapId id = default;
        EntityUid uid = default, viewer = default, tablet = default;
        InfiniteBuildingComponent state = default!;
        Vector2i center = default;
        var start = new Vector2(0.5f);
        var devices = new List<EntityUid>();
        await Server.WaitAssertion(() =>
        {
            id = Server.System<InfiniteBuildingSystem>().Create(preview, -37);
            uid = map.GetMap(id);
            state = SComp<InfiniteBuildingComponent>(uid);
            viewer = SSpawnAtPosition("MobHuman", new EntityCoordinates(uid, start));
            Server.PlayerMan.SetAttachedEntity(ServerSession, viewer);
        });
        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            var fixtures = state.Loaded.Values.SelectMany(list => list).ToArray();
            devices.AddRange(fixtures.Where(e => SEntMan.HasComponent<PowerMonitoringConsoleComponent>(e)));
            Assert.That(devices.Any(e => SComp<ApcPowerReceiverComponent>(e).Provider != null), Is.True);
            var crate = fixtures.First(e => SEntMan.HasComponent<EntityStorageComponent>(e));
            var contents = SComp<EntityStorageComponent>(crate).Contents;
            tablet = contents.ContainedEntities.Single();
            var origin = SComp<TransformComponent>(crate).LocalPosition.Floored();
            center = SComp<MarchMapComponent>(tablet).Origin;
            Assert.That((center - origin).LengthSquared, Is.AtMost(preview.Maps!.MaxOffset * preview.Maps.MaxOffset));
            xform.SetWorldPosition(viewer, (Vector2) origin + start);
            Assert.That(Server.System<SharedContainerSystem>().Remove(tablet, contents), Is.True);
            // Body initialization is paused on the preview, so supply a hand explicitly.
            var hands = Server.System<SharedHandsSystem>();
            hands.AddHand(viewer, "reader", HandLocation.Left);
            Assert.That(hands.TryPickup(viewer, tablet, "reader", checkActionBlocker: false, animate: false), Is.True);
            xform.SetWorldPosition(viewer, new Vector2(100.5f, 0.5f));
        });
        await Pair.RunTicksSync(64);
        await Server.WaitAssertion(() =>
        {
            Assert.That(devices.Any(e => SEntMan.Deleted(e)), Is.True);
            Assert.That(xform.GetWorldPosition(tablet), Is.EqualTo(xform.GetWorldPosition(viewer)));
            Assert.That(ui.TryOpenUi(tablet, key, viewer), Is.True);
            Assert.That(SEntMan.HasComponent<MarchDrawingComponent>(tablet), Is.True);
        });
        await Pair.RunTicksSync(24);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ui.TryGetUiState<MarchMapState>(tablet, key, out var chart), Is.True);
            Assert.That(chart!.Origin, Is.EqualTo(center));
            Assert.That(chart.Radius, Is.EqualTo(preview.Maps!.Radius));
            Assert.That(chart.Cells[chart.Cells.Length / 2], Is.Not.EqualTo((byte) MarchMapTile.Unknown));
            SEntMan.RemoveComponent<MarchMapComponent>(tablet);
            Assert.That(ui.IsUiOpen(tablet, key), Is.False);
            Assert.That(ui.TryGetUiState<MarchMapState>(tablet, key, out _), Is.False);
            xform.SetWorldPosition(viewer, start);
        });
        await Pair.RunTicksSync(64);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Values.SelectMany(list => list).Any(e => !devices.Contains(e) &&
                SEntMan.HasComponent<PowerMonitoringConsoleComponent>(e) &&
                SComp<ApcPowerReceiverComponent>(e).Provider != null), Is.True);
            Server.PlayerMan.SetAttachedEntity(ServerSession, null);
            map.DeleteMap(id);
        });
    }

    [Test]
    public void EncounterRampUsesDistanceThenProgress()
    {
        var encounters = new MarchEncounters { RampDistance = 60, ExtractionMultiplier = 4 };
        var destination = new Vector2(0, -180);
        double Odds(float x, float y) => encounters.Multiplier(new Vector2(x, y), destination);

        Assert.That(Odds(0, 0), Is.Zero);
        Assert.That(Odds(18, 24), Is.EqualTo(0.5));
        Assert.That(Odds(0, -60), Is.EqualTo(1));
        Assert.That(Odds(0, 240), Is.EqualTo(1));
        Assert.That(Odds(0, -120), Is.EqualTo(2.5));
        Assert.That(Odds(0, -180), Is.EqualTo(4));
    }

    [Test]
    public async Task LocalHuntersRespectOccupantsAndStayCleared()
    {
        var maps = Server.System<SharedMapSystem>();
        var buildings = Server.System<InfiniteBuildingSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var preview = Preview();
        var size = SProtoMan.Index(preview.Layout).Size;
        var destination = new Vector2i(3, 0) * size;
        var origin = new Vector2(0.5f);
        var center = (Vector2) destination + origin;
        var bounds = new Box2i(destination - size / 2, destination + size / 2);
        var settings = new MarchEncounters
        {
            SafeSections = 1,
            ExtractionMultiplier = 1,
            Chances = new() { ["TestMarchResident"] = 1 },
        };
        Vector2? occupied = null;
        // Replay the same floor with an explorer already standing on the original spawn site.
        for (var pass = 0; pass < 2; pass++)
        {
            MapId id = default;
            EntityUid grid = default, viewer = default, beacon = default;
            EntityUid[] Residents(Box2i area) => SEntMan.AllEntities<MarchHunterComponent>()
                .Where(e => SComp<TransformComponent>(e.Owner).MapUid == grid &&
                    area.Contains(transform.GetWorldPosition(e.Owner).Floored()))
                .Select(e => e.Owner).ToArray();

            await Server.WaitAssertion(() =>
            {
                grid = maps.CreateMap(out id);
                beacon = SSpawnAtPosition(null, new EntityCoordinates(grid, center));
                buildings.StartMarch(grid, preview, -37, beacon, settings);
                viewer = SSpawnAtPosition(null, new EntityCoordinates(grid, origin));
                Server.PlayerMan.SetAttachedEntity(ServerSession, viewer);
            });
            await Pair.RunTicksSync(32);
            await Server.WaitAssertion(() =>
            {
                var safe = size + size / 2;
                Assert.That(SComp<InfiniteBuildingComponent>(grid).Loaded.ContainsKey(Vector2i.UpRight));
                Assert.That(Residents(new Box2i(-safe, safe)), Is.Empty);
                if (occupied is { } pos)
                    SEntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, pos));
                transform.SetWorldPosition(viewer, center);
            });
            await Pair.RunTicksSync(48);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<TransformComponent>(beacon).Anchored);
                var hunter = Residents(bounds).Single();
                var site = transform.GetWorldPosition(hunter);
                Assert.That(site, Is.Not.EqualTo(transform.GetWorldPosition(beacon)));
                Assert.That(site, Is.Not.EqualTo(occupied));
                occupied = site;
                SEntMan.DeleteEntity(hunter);
                transform.SetWorldPosition(viewer, origin);
            });
            await Pair.RunTicksSync(16);
            await Server.WaitPost(() => transform.SetWorldPosition(viewer, center));
            await Pair.RunTicksSync(16);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Residents(bounds), Is.Empty);
                Server.PlayerMan.SetAttachedEntity(ServerSession, null);
                maps.DeleteMap(id);
            });
        }
    }

    [Test]
    public async Task RemovedSuppliesStayGoneWhenNeighborsStreamOutAndBack()
    {
        var map = Server.System<SharedMapSystem>();
        var xform = Server.System<SharedTransformSystem>();
        var preview = Preview();
        var layout = SProtoMan.Index(preview.Layout);
        var far = new Vector2i(5, 0);
        var origin = new Vector2(0.5f);
        MapId id = default;
        EntityUid uid = default, viewer = default, added = default;
        InfiniteBuildingComponent state = default!;
        List<EntityUid> original = default!;
        EntProtoId item = preview.Loot[RoomTheme.General][0].Items[0];
        int CountItems() => state.Loaded[Vector2i.Zero].Count(e => !SEntMan.Deleted(e) &&
            SComp<MetaDataComponent>(e).EntityPrototype?.ID == item.ToString());
        EntityUid crate = default;
        Vector2i looted = default;
        var count = 0;
        await Server.WaitAssertion(() =>
        {
            id = Server.System<InfiniteBuildingSystem>().Create(preview, -37);
            uid = map.GetMap(id);
            state = SComp<InfiniteBuildingComponent>(uid);
            original = state.Loaded[Vector2i.Zero];
            if (SEntMan.TryGetComponent<MapLightComponent>(uid, out var ambient))
                Assert.That(ambient.AmbientLightColor, Is.EqualTo(MapLightComponent.DefaultColor));
            Assert.That(original.Any(e => SEntMan.TryGetComponent<Robust.Server.GameObjects.PointLightComponent>(e,
                out var light) && light.Enabled), Is.True);
            count = CountItems();
            var removed = original.First(e => SComp<MetaDataComponent>(e).EntityPrototype?.ID == item.ToString());
            SEntMan.DeleteEntity(removed);
            viewer = SSpawnAtPosition(null, new EntityCoordinates(uid, origin));
            Server.PlayerMan.SetAttachedEntity(ServerSession, viewer);
        });
        await Pair.RunTicksSync(24);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Keys, Does.Contain(Vector2i.Left));
            // Taking just a child must protect its crate. Untouched containers can stream out.
            (looted, crate) = state.Loaded.Where(pair => pair.Key != Vector2i.Zero && pair.Key != Vector2i.Up &&
                    pair.Key != Vector2i.Left)
                .SelectMany(pair => pair.Value.Select(e => (pair.Key, e)))
                .First(pair => SEntMan.HasComponent<EntityStorageComponent>(pair.e));
            var tablet = SComp<EntityStorageComponent>(crate).Contents.ContainedEntities.Single();
            var chart = SComp<MarchMapComponent>(tablet);
            Assert.That(chart.Grid, Is.EqualTo(uid));
            var spawn = SComp<TransformComponent>(crate).LocalPosition.Floored();
            var replay = new MarchPlan(state.Seed, preview, layout, SProtoMan, SEntMan.ComponentFactory);
            Assert.That(chart.Origin, Is.EqualTo(replay.SurveyCenter(spawn)));
            SEntMan.DeleteEntity(tablet);
            // Also protect new construction in a section whose original fixtures are untouched.
            var occupied = state.Loaded[Vector2i.Up].Select(e => SComp<TransformComponent>(e).LocalPosition).ToHashSet();
            var cell = Enumerable.Range(0, layout.Size.X * layout.Size.Y)
                .Select(i => new Vector2i(i % layout.Size.X, i / layout.Size.X) - layout.Size / 2 + Vector2i.Up * layout.Size)
                .First(pos => !occupied.Contains((Vector2) pos + origin));
            added = SSpawnAtPosition(layout.Wall.ToString(), new EntityCoordinates(uid, (Vector2) cell + origin));
            Assert.That(SComp<TransformComponent>(added).Anchored, Is.True);
            xform.SetWorldPosition(viewer, (Vector2) (far * layout.Size) + origin);
        });
        await Pair.RunTicksSync(48);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Keys, Does.Contain(far));
            Assert.That(SEntMan.AllEntities<MarchHunterComponent>().Any(e => SComp<TransformComponent>(e.Owner).MapUid == uid), Is.False);
            Assert.That(state.Loaded.Keys, Does.Not.Contain(Vector2i.Left));
            Assert.That(state.Loaded.Keys, Does.Contain(Vector2i.Up));
            Assert.That(state.Loaded[looted], Does.Contain(crate));
            Assert.That(SComp<TransformComponent>(added).Anchored, Is.True);
            Assert.That(map.GetTileRef((uid, SComp<MapGridComponent>(uid)), -layout.Size * Vector2i.Right).Tile.IsEmpty, Is.True);
            xform.SetWorldPosition(viewer, origin);
        });
        await Pair.RunTicksSync(40);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Keys, Does.Contain(Vector2i.Left));
            Assert.That(state.Loaded[Vector2i.Zero], Is.SameAs(original));
            Assert.That(CountItems(), Is.EqualTo(count - 1));
            Assert.That(SComp<EntityStorageComponent>(crate).Contents.ContainedEntities, Is.Empty);
            Server.PlayerMan.SetAttachedEntity(ServerSession, null);
            map.DeleteMap(id);
        });
    }
}
