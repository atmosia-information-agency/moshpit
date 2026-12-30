#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Client.Interaction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Tiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;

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

    [Test]
    public async Task RejectedTileNeedsNewDrag()
    {
        // Protect the original deck, then extend it with a tile on which attempts will be vetoed.
        await SetTile(Floor, PlayerCoords);
        await SetTile(null);
        await Server.WaitPost(() => SEntMan.EnsureComponent<ProtectedGridComponent>(MapData.Grid.Owner));
        await SetTile(Lattice, grid: MapData.Grid);
        var held = await PlaceInHands(FloorItem, 3);
        await RunTicks(5);

        // Feed deterministic cursor samples without the live mouse adding passes between ticks.
        var item = ToClient(held);
        var transform = Client.System<SharedTransformSystem>();
        bool Sample(NetCoordinates coords)
        {
            var cursor = transform.ToMapCoordinates(CEntMan.GetCoordinates(coords));
            var repeat = new HeldUseRepeatEvent(CPlayer, cursor, cursor.Position - transform.GetWorldPosition(CPlayer));
            CEntMan.EventBus.RaiseLocalEvent(item, ref repeat);
            return repeat.RepeatDelay != null;
        }

        await Client.WaitAssertion(() =>
        {
            var start = new HeldUseStartEvent(CPlayer, CEntMan.GetCoordinates(PlayerCoords));
            CEntMan.EventBus.RaiseLocalEvent(item, ref start);
            Assert.That(Sample(TargetCoords));
            Assert.That(Sample(TargetCoords), Is.False);
        });
        await RunTicks(7);
        await AssertTile(Lattice);
        await Server.WaitPost(() => SEntMan.RemoveComponent<ProtectedGridComponent>(MapData.Grid.Owner));
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Sample(TargetCoords), Is.False, "A stationary cursor must not resend attempts");
            Assert.That(Sample(PlayerCoords), Is.False);
            Assert.That(Sample(TargetCoords), Is.False, "A rejected use can still consume an item");
            var start = new HeldUseStartEvent(CPlayer, CEntMan.GetCoordinates(PlayerCoords));
            CEntMan.EventBus.RaiseLocalEvent(item, ref start);
            Assert.That(Sample(TargetCoords), Is.True, "A new drag can retry the same base tile");
        });
        await RunTicks(7);
        await AssertTile(Plating);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Sample(PlayerCoords), Is.False);
            Assert.That(Sample(TargetCoords), Is.False, "The new surface needs a new hold");
        });
        await RunTicks(5);
        await AssertTile(Plating);
        Assert.That(Stack.GetCount(ToServer(held)), Is.EqualTo(2));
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
