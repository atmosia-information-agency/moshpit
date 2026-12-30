#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Client.Scanning;
using Content.Moshpit.Server.Scanning;
using Content.Shared.Interaction;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockScannerTest : GameTest
{
    [Test, RunOnSide(Side.Server)]
    public void GridSilhouettes()
    {
        var map = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var scanner = Server.System<DirectionalScannerSystem>();
        var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Lattice"].TileId);
        map.CreateMap(out var id);
        try
        {
            var start = new MapCoordinates(0, 0, id);
            var home = map.CreateGridEntity(id);
            map.SetTile(home, Vector2i.Zero, tile);
            var grid = map.CreateGridEntity(id);
            // A 2 m face spanning the angle discontinuity, with the grid origin out of range.
            transform.SetWorldPosition(grid, new Vector2(-125, 0));
            map.SetTile(grid, new Vector2i(99, -1), tile);
            map.SetTile(grid, new Vector2i(99, 0), tile);
            var arc = scanner.ScanArcs(start, home.Owner, 50).Single();
            Assert.That(arc.Start + arc.Sweep / 2, Is.EqualTo(MathF.PI).Within(0.0001));
            Assert.That(arc.Sweep, Is.EqualTo(2 * MathF.Atan(1f / 25)).Within(0.0001));
            Assert.That(arc.Strength, Is.EqualTo(0.5f).Within(0.0001));
            Assert.That(scanner.ScanArcs(start, home.Owner, 24), Is.Empty);

            transform.SetWorldRotation(grid, Angle.FromDegrees(90));
            transform.SetWorldPosition(grid, new Vector2(0, -125));
            arc = scanner.ScanArcs(start, home.Owner, 50).Single();
            Assert.That(arc.Start + arc.Sweep / 2, Is.EqualTo(1.5f * MathF.PI).Within(0.0001));
            Assert.That(arc.Sweep, Is.EqualTo(2 * MathF.Atan(1f / 25)).Within(0.0001));
            // Only part of the near edge is inside the range circle.
            var clipped = scanner.ScanArcs(start, home.Owner, MathF.Sqrt(625.25f)).Single();
            Assert.That(clipped.Sweep, Is.EqualTo(2 * MathF.Atan(0.5f / 25)).Within(0.0001));
        }
        finally
        {
            map.DeleteMap(id);
        }
    }

    [Test, RunOnSide(Side.Server)]
    public void ScanSurfaces()
    {
        var map = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var scanner = Server.System<DirectionalScannerSystem>();
        var tiles = Server.ResolveDependency<ITileDefinitionManager>();
        map.CreateMap(out var id);
        try
        {
            var start = new MapCoordinates(0.5f, 0.5f, id);
            var home = map.CreateGridEntity(id);
            map.SetTile(home, Vector2i.Zero, new Tile(tiles["SpaceBlockDeck"].TileId));
            var far = map.CreateGridEntity(id);
            transform.SetWorldPosition(far, new Vector2(30, 0));
            map.SetTile(far, Vector2i.Zero, new Tile(tiles["Plating"].TileId));
            var near = map.CreateGridEntity(id);
            transform.SetWorldPosition(near, new Vector2(15, 0));
            map.SetTile(near, new Vector2i(1, 0), new Tile(tiles["Lattice"].TileId));

            var hit = scanner.Scan(start, home.Owner, Vector2.UnitX, 40);
            Assert.That(hit?.Tile.ID, Is.EqualTo("Lattice"));
            Assert.That(hit?.Distance, Is.EqualTo(15.5f).Within(0.001));
            Assert.That(scanner.Scan(start, home.Owner, Vector2.UnitX, 15), Is.Null);
            Assert.That(scanner.Scan(start, home.Owner, -Vector2.UnitX, 40), Is.Null);
            Assert.That(scanner.Scan(start, home.Owner, Vector2.Zero, 40), Is.Null);
            var floating = new MapCoordinates(20, 0.5f, id);
            Assert.That(scanner.Scan(floating, null, Vector2.UnitX, 40)?.Tile.ID, Is.EqualTo("Plating"));
            Assert.That(scanner.Scan(floating, null, -Vector2.UnitX, 40)?.Distance, Is.EqualTo(3f).Within(0.001));
            transform.SetWorldRotation(near, Angle.FromDegrees(90));
            Assert.That(scanner.Scan(start, home.Owner, Vector2.UnitX, 40)?.Tile.ID, Is.EqualTo("Plating"));
            Assert.That(scanner.Scan(new MapCoordinates(14.5f, -5, id), null, Vector2.UnitY, 40)?.Tile.ID, Is.EqualTo("Lattice"));
        }
        finally
        {
            map.DeleteMap(id);
        }
    }
}

public sealed class SpaceBlockScannerSoundTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Scanners = """
        - type: entity
          id: TestPulseScanner
          parent: BaseItem
          components:
          - type: DirectionalScanner
            range: 90
            cooldown: 0.3
            nearPitchScale: 1.8
            hitSound:
              path: /Audio/Machines/quickbeep.ogg
            missSound:
              path: /Audio/Machines/quickbeep.ogg
              params: { pitch: 0.7 }

        - type: entity
          id: TestArcScanner
          parent: TestPulseScanner
          components:
          - type: DirectionalScanner
            showArcs: true
            arcPersistence: 1.2
        """;

    [TestCase(true)]
    [TestCase(false)]
    public async Task AdvancedPulse(bool drop)
    {
        var held = await PlaceInHands("TestArcScanner", enableToggleable: false);
        var display = Client.System<DirectionalScanSystem>();
        await Server.WaitAssertion(() =>
        {
            var start = Transform.GetWorldPosition(SPlayer);
            foreach (var distance in new[] { 9f, 45f, 91f })
            {
                var grid = MapSystem.CreateGridEntity(MapId);
                Transform.SetWorldPosition(grid, start + new Vector2(distance, -0.5f));
                MapSystem.SetTile(grid, Vector2i.Zero, new Tile(TileMan["Lattice"].TileId));
            }
            // Aim away from both contacts. The directional pulse misses but both arcs should arrive.
            var scanner = SEntMan.GetEntity(held);
            var pulse = new AfterInteractEvent(SPlayer, scanner, null,
                new EntityCoordinates(MapData.MapUid, start - Vector2.UnitX), false);
            SEntMan.EventBus.RaiseLocalEvent(scanner, pulse);
            Assert.That(pulse.Handled, Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(display.Signals, Has.Count.EqualTo(2));
            var (near, inner) = display.Signals[0];
            var (far, outer) = display.Signals[1];
            Assert.That(near.Strength, Is.EqualTo(0.9f).Within(0.001f));
            Assert.That(far.Strength, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(near.Sweep, Is.GreaterThan(far.Sweep));
            Assert.That(inner, Is.LessThan(outer));
            Assert.That(CEntMan.AllEntities<AudioComponent>().Any(e => e.Comp.FileName == "/Audio/Machines/quickbeep.ogg"), Is.True);
        });
        if (drop)
        {
            await Drop();
            await RunTicks(5);
        }
        else
        {
            await RunSeconds(1);
            await Client.WaitAssertion(() => Assert.That(display.Signals, Has.Count.EqualTo(2)));
            await RunSeconds(0.6f);
        }
        await Client.WaitAssertion(() => Assert.That(display.Signals, Is.Empty));
    }

    [TestCase(9f, 1.72f)]
    [TestCase(45f, 1.4f)]
    [TestCase(90f, 1f)]
    [TestCase(91f, 0.7f)]
    public async Task ScanPitch(float distance, float pitch)
    {
        var held = await PlaceInHands("TestPulseScanner", enableToggleable: false);
        await Server.WaitAssertion(() =>
        {
            var start = Transform.GetWorldPosition(SPlayer);
            var grid = MapSystem.CreateGridEntity(MapId);
            Transform.SetWorldPosition(grid, start + new Vector2(distance, -0.5f));
            MapSystem.SetTile(grid, Vector2i.Zero, new Tile(TileMan["Lattice"].TileId));
            var scanner = SEntMan.GetEntity(held);
            var pulse = new AfterInteractEvent(SPlayer, scanner, null,
                new EntityCoordinates(MapData.MapUid, start + Vector2.UnitX), false);
            SEntMan.EventBus.RaiseLocalEvent(scanner, pulse);
            Assert.That(pulse.Handled, Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<DirectionalScanSystem>().Signals, Is.Empty);
            var beep = CEntMan.AllEntities<AudioComponent>().Single(e => e.Comp.FileName == "/Audio/Machines/quickbeep.ogg");
            Assert.That(beep.Comp.Params.Pitch, Is.EqualTo(pitch).Within(0.001f));
        });
    }
}
