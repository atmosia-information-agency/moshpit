#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Client.Interaction;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class FloorDragTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SwappingAwayAndBackEndsDrag()
    {
        await SetTile(Lattice, PlayerCoords);
        await PlaceInHands("FloorTileItemSteel", 6);
        await RunTicks(5);
        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Down);
        await Client.WaitPost(() =>
        {
            var hands = Client.System<SharedHandsSystem>();
            hands.SwapHands(CPlayer);
            Assert.That(hands.GetActiveItem(CPlayer), Is.Null);
            hands.SwapHands(CPlayer);
            Assert.That(hands.GetActiveItem(CPlayer), Is.Not.Null);
            var cursor = Client.System<SharedTransformSystem>().ToMapCoordinates(CEntMan.GetCoordinates(PlayerCoords));
            Client.System<HeldUseSystem>().ContinueUse(cursor);
        });
        await SetKey(EngineKeyFunctions.Use, BoundKeyState.Up);
        await RunTicks(6);
        await AssertTile(Lattice, PlayerCoords);
    }

    [TestCase("FloorTileItemSteel", "FloorSteel")]
    [TestCase("FloorTileItemWood", "FloorWood")]
    public async Task OneLayerPerHold(string item, string finish)
    {
        await SetTile(Lattice);
        await SetTile(Lattice, PlayerCoords);
        await PlaceInHands(item, 6);
        await RunTicks(5);
        var controls = Client.System<HeldUseSystem>();
        var transform = Client.System<SharedTransformSystem>();
        async Task Sweep()
        {
            await SetKey(EngineKeyFunctions.Use, BoundKeyState.Down);
            // Revisit both tiles after the previous layer has reached the server and client.
            // Checking current turf alone would allow an accidental second layer here.
            for (var pass = 0; pass < 2; pass++)
            {
                await RunTicks(6);
                await Client.WaitPost(() =>
                {
                    controls.ContinueUse(transform.ToMapCoordinates(CEntMan.GetCoordinates(TargetCoords)));
                    controls.ContinueUse(transform.ToMapCoordinates(CEntMan.GetCoordinates(PlayerCoords)));
                });
            }
            await SetKey(EngineKeyFunctions.Use, BoundKeyState.Up);
            await RunTicks(5);
        }
        await Sweep();
        await AssertTile(Plating);
        await AssertTile(Plating, PlayerCoords);
        await Sweep();
        await AssertTile(finish);
        await AssertTile(finish, PlayerCoords);
    }
}
