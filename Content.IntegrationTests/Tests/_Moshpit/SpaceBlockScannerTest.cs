#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Moshpit.Server.SpaceBlock;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockScannerTest : GameTest
{
    [Test, RunOnSide(Side.Server)]
    public void ScanSurfaces()
    {
        var map = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var scanner = Server.System<SpaceBlockScannerSystem>();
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
