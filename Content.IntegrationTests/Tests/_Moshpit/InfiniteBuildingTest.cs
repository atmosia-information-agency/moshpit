#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class InfiniteBuildingTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string Layouts = """
        - type: structureLayout
          id: TestBuildingMixed
          size: 23,19
          targetRooms: 7
          layoutWeights: { Graph: 1, Wfc: 1, Diffusion: 1, Accretion: 1 }
          wall: WallSolid
          window: Window
          interiorDoor: WoodDoor
          doorChance: 1
          passage: FloorSteelMono
          supplies:
            worktops: [Table, Rack]
            items:
              General: [Pen]
          rooms:
          - floor: FloorSteel
            fixtures: [Rack, Table]
        - type: structureLayout
          id: TestBuildingPartition
          size: 19,23
          wall: WallSolid
          window: Window
          passage: FloorSteelMono
          rooms:
          - floor: FloorSteel
            fixtures: [Table]
        """;

    [Test]
    public async Task ContinuousFloorAcrossIndependentSections()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<StructurePrototype> mixed = "TestBuildingMixed";
            ProtoId<StructurePrototype> partition = "TestBuildingPartition";
            foreach (var layout in new[] { SProtoMan.Index(mixed), SProtoMan.Index(partition) })
            {
                var half = layout.Size / 2;
                var sections = new Dictionary<Vector2i, HashSet<Vector2i>>();
                var fixtures = new Dictionary<Vector2i, EntProtoId>();
                for (var y = -2; y <= 2; y++)
                for (var x = -2; x <= 2; x++)
                {
                    var section = new Vector2i(x, y);
                    var plan = StructureGenerator.GenerateSection(layout, -47, section);
                    Assert.That(plan.Tiles.Count, Is.EqualTo(layout.Size.X * layout.Size.Y));
                    var shell = StructureGenerator.GenerateSection(layout, -47, section, wallsOnly: true);
                    Assert.That(shell.Fixtures.Keys, Is.EquivalentTo(plan.Fixtures.Where(pair =>
                        pair.Value == layout.Wall || pair.Value == layout.Window).Select(pair => pair.Key)));
                    foreach (var (cell, fixture) in plan.Fixtures)
                        fixtures.Add(section * layout.Size + cell, fixture);
                    if (layout.Supplies is { } supplies)
                    {
                        Assert.That(plan.Surface, Is.Not.Empty);
                        foreach (var (top, item) in plan.Surface)
                        {
                            Assert.That(supplies.Worktops.Contains(plan.Fixtures[top]), Is.True);
                            Assert.That(supplies.Items[RoomTheme.General], Does.Contain(item));
                        }
                    }
                    var floor = plan.Tiles.Keys.Where(cell => !plan.Fixtures.TryGetValue(cell, out var item) ||
                        item == layout.InteriorDoor).ToHashSet();
                    Assert.That(floor, Does.Contain(Vector2i.Zero));
                    sections.Add(section, floor);
                    AssertConnected(floor);

                    // Each edge must work before the other neighbors are loaded.
                    foreach (var step in new[] { Vector2i.Up, Vector2i.Right })
                    {
                        if (!sections.TryGetValue(section - step, out var previous))
                            continue;
                        var along = step == Vector2i.Up ? Vector2i.Right : Vector2i.Up;
                        var span = along.X == 0 ? half.Y : half.X;
                        bool Clear(int i) => previous.Contains(step * half + along * i) &&
                                             floor.Contains(along * i - step * half);
                        Assert.That(Enumerable.Range(-span, span * 2).Any(i => Clear(i) && Clear(i + 1)), Is.True);
                    }
                }
                AssertWalls(layout, fixtures);
            }
        });
    }

    private static void AssertWalls(StructurePrototype layout, Dictionary<Vector2i, EntProtoId> fixtures)
    {
        bool Wall(Vector2i p) => fixtures.TryGetValue(p, out var item) && item == layout.Wall;
        bool Pane(Vector2i p) => fixtures.TryGetValue(p, out var item) && item == layout.Window;
        bool Structural(Vector2i p) => Wall(p) || Pane(p);
        var banks = 0;
        foreach (var cell in fixtures.Keys)
        {
            if (fixtures[cell] == layout.InteriorDoor)
            {
                var jamb = Wall(cell + Vector2i.Up) ? Vector2i.Up : Vector2i.Right;
                var path = new Vector2i(jamb.Y, jamb.X);
                Assert.That(Wall(cell - jamb) && Wall(cell + jamb), Is.True, $"Missing jamb at {cell}");
                Assert.That(fixtures.ContainsKey(cell - path) || fixtures.ContainsKey(cell + path), Is.False);
            }
            if (!Structural(cell))
                continue;
            if (Structural(cell + Vector2i.Up) && Structural(cell + Vector2i.Right) && Structural(cell + Vector2i.One))
                Assert.Fail($"Double wall at {cell}");
            if (!Pane(cell) || Pane(cell - Vector2i.Up) || Pane(cell - Vector2i.Right))
                continue;
            banks++;
            var along = Pane(cell + Vector2i.Up) ? Vector2i.Up : Vector2i.Right;
            var across = new Vector2i(along.Y, along.X);
            var end = cell;
            var panes = 0;
            while (Pane(end))
            {
                for (var depth = 1; depth <= 2; depth++)
                {
                    if (fixtures.ContainsKey(end + across * depth) || fixtures.ContainsKey(end - across * depth))
                        Assert.Fail($"Obstructed window at {end}");
                }
                panes++;
                end += along;
            }
            Assert.That(panes, Is.InRange(2, 3));
            Assert.That(Wall(cell - along) && Wall(end), Is.True, $"Missing post at {cell}");
        }
        Assert.That(banks, Is.Positive);
    }

    private static void AssertConnected(HashSet<Vector2i> floor)
    {
        var unseen = new HashSet<Vector2i>(floor);
        var pending = new Stack<Vector2i>();
        pending.Push(Vector2i.Zero);
        while (pending.TryPop(out var cell))
        {
            if (!unseen.Remove(cell))
                continue;
            pending.Push(cell + Vector2i.Up);
            pending.Push(cell + Vector2i.Down);
            pending.Push(cell + Vector2i.Left);
            pending.Push(cell + Vector2i.Right);
        }
        Assert.That(unseen, Is.Empty);
    }

    [Test]
    public async Task LeavingAndReturningRebuildsTheSameSection()
    {
        var map = Server.System<SharedMapSystem>();
        var xform = Server.System<SharedTransformSystem>();
        ProtoId<StructurePrototype> mixed = "TestBuildingMixed";
        var layout = SProtoMan.Index(mixed);
        var far = new Vector2i(-71, 45);
        var origin = new Vector2(0.5f);
        MapId id = default;
        EntityUid uid = default, viewer = default;
        List<EntityUid> original = default!;
        InfiniteBuildingComponent state = default!;
        (string?, Vector2, Angle)[] before = [];

        (string?, Vector2, Angle) Fixture(EntityUid entity)
        {
            var transform = SComp<TransformComponent>(entity);
            return (SComp<MetaDataComponent>(entity).EntityPrototype?.ID, transform.LocalPosition, transform.LocalRotation);
        }

        await Server.WaitAssertion(() =>
        {
            id = Server.System<InfiniteBuildingSystem>().Create(layout, 27);
            uid = map.GetMap(id);
            state = SComp<InfiniteBuildingComponent>(uid);
            original = state.Loaded[Vector2i.Zero];
            before = original.Select(Fixture).ToArray();
            viewer = SSpawnAtPosition(null, new EntityCoordinates(uid, origin));
            Server.PlayerMan.SetAttachedEntity(ServerSession, viewer);
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Keys, Does.Contain(Vector2i.Left));
            xform.SetWorldPosition(viewer, (Vector2) (far * layout.Size) + origin);
        });
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Keys, Does.Contain(far));
            Assert.That(state.Loaded.Keys, Does.Not.Contain(Vector2i.Zero));
            Assert.That(original.All(e => SEntMan.Deleted(e)), Is.True);
            Assert.That(map.GetTileRef((uid, SComp<MapGridComponent>(uid)), Vector2i.Zero).Tile.IsEmpty, Is.True);
            xform.SetWorldPosition(viewer, origin);
        });
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(state.Loaded.Keys, Does.Not.Contain(far));
            Assert.That(state.Loaded[Vector2i.Zero].Select(Fixture), Is.EqualTo(before));
            Server.PlayerMan.SetAttachedEntity(ServerSession, null);
            map.DeleteMap(id);
        });
    }
}
