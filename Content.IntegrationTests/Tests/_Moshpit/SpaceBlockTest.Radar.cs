#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Shuttles.Systems;
using Content.Client.Shuttles.UI;
using Content.Server.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task ShortRangeRadar()
    {
        const string contact = "Radar target";
        static bool HasContact(Control control) =>
            control is Button { Text: contact } || control.Children.Any(HasContact);

        MapScreen screen = default!;
        EntityCoordinates helm = default, beyondHelmRange = default;
        EntityUid home = default, other = default, player = default;
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            home = Match.Base(Local.Team).Grid;
            other = home == Match.Red.Grid ? Match.Blue.Grid : Match.Red.Grid;
            Server.System<MetaDataSystem>().SetEntityName(other, contact);
            player = Local.Body!.Value;
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var shuttles = Client.System<ShuttleSystem>();
            var own = ToClientUid(home);
            var target = ToClientUid(other);
            helm = CComp<TransformComponent>(ToClientUid(player)).Coordinates;
            using var radar = new ShuttleNavControl();
            var range = shuttles.GetRadarRange(helm);
            Assert.That(range?.Radius, Is.EqualTo(35));
            Assert.That(shuttles.CanDetectGrid(range, own), Is.True);
            Assert.That(shuttles.CanDetectGrid(range, target), Is.False);
            radar.UpdateState(new NavInterfaceState(256, CEntMan.GetNetCoordinates(helm), Angle.Zero, new()));
            Assert.That(radar.WorldRange, Is.EqualTo(35));

            // The deck spans [0, 17] on both axes. The center is outside the scanner's
            // range even when the last 25 cm of the outermost tile are visible.
            var transform = Client.System<SharedTransformSystem>();
            MapCoordinates At(float x, float y) => transform.ToMapCoordinates(new EntityCoordinates(target, x, y));
            var near = transform.ToCoordinates(own, At(51.75f, 8.5f));
            Assert.That(shuttles.CanDetectGrid(shuttles.GetRadarRange(near), target, out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(34.75f).Within(0.001f));
            Assert.That(shuttles.CanDetectGrid(new(At(52.1f, 8.5f), own, 35), target), Is.False);
            Assert.That(shuttles.CanDetectGrid(new(At(42, 42), own, 35), target), Is.False);
            Assert.That(shuttles.CanDetectGrid(new(At(41, 41), own, 35), target), Is.True);

            // The shuttle must lose the ping even while the target is still in handheld range.
            beyondHelmRange = transform.ToCoordinates(own, At(57, 8.5f));
            screen = new MapScreen();
            screen.SetShuttle(near);
            screen.Visible = true;
            Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.AddChild(screen);
            screen.PingMap();
        });
        await RunSeconds(0.5f);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HasContact(screen), Is.True);
            screen.SetShuttle(beyondHelmRange);
        });
        await RunTicksSync(3);
        await Client.WaitAssertion(() =>
        {
            Assert.That(HasContact(screen), Is.False);
            screen.Orphan();
        });

        // The same displays retain their usual range on maps without the SpaceBlock limit.
        await Server.WaitPost(() => SEntMan.RemoveComponent<RadarRangeLimitComponent>(
            SComp<TransformComponent>(home).MapUid!.Value));
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var shuttles = Client.System<ShuttleSystem>();
            var range = shuttles.GetRadarRange(helm);
            Assert.That(range, Is.Null);
            Assert.That(shuttles.CanDetectGrid(range, ToClientUid(other)), Is.True);
            using var radar = new ShuttleNavControl();
            radar.UpdateState(new NavInterfaceState(256, CEntMan.GetNetCoordinates(helm), Angle.Zero, new()));
            Assert.That(radar.WorldRange, Is.EqualTo(256));
        });
    }

    [Test]
    public async Task MassScannerRanges()
    {
        EntityUid handheld = default, computer = default, other = default;
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var home = Match.Base(Local.Team).Grid;
            other = home == Match.Red.Grid ? Match.Blue.Grid : Match.Red.Grid;
            var position = new EntityCoordinates(home, 8.5f, 9.5f);
            SSpawnAtPosition("CableApcExtension", position);
            computer = SSpawnAtPosition("ComputerRadar", position);
            var player = Local.Body!.Value;
            var userPosition = position.Offset(Vector2.UnitY);
            Server.System<SharedTransformSystem>().SetCoordinates(player, userPosition);
            handheld = SSpawnAtPosition("HandHeldMassScanner", userPosition);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(player, handheld), Is.True);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SharedPowerReceiverSystem>().IsPowered(computer), Is.True);
            var ui = Server.System<SharedUserInterfaceSystem>();
            foreach (var scanner in new[] { handheld, computer })
                Assert.That(ui.TryOpenUi(scanner, RadarConsoleUiKey.Key, Local.Body!.Value), Is.True);
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var screens = ui.WindowRoot.Children.OfType<RadarConsoleWindow>()
                .Select(window => window.FindControl<ShuttleNavControl>("RadarScreen"))
                .ToDictionary(screen => screen.MassScanner!.Value);
            var portable = ToClientUid(handheld);
            var stationary = ToClientUid(computer);
            Assert.That(screens[portable].WorldRange, Is.EqualTo(60));
            Assert.That(screens[stationary].WorldRange, Is.EqualTo(256));

            var shuttles = Client.System<ShuttleSystem>();
            var transform = Client.System<SharedTransformSystem>();
            var target = ToClientUid(other);
            var origin = CComp<TransformComponent>(stationary).Coordinates;
            Assert.That(shuttles.GetRadarRange(origin, stationary), Is.Null);
            Assert.That(shuttles.GetRadarRange(origin)?.Radius, Is.EqualTo(35));
            EntityCoordinates At(float offset) => transform.ToCoordinates(origin.EntityId,
                transform.ToMapCoordinates(new EntityCoordinates(target, 17 + offset, 8.5f)));
            var near = shuttles.GetRadarRange(At(59.9f), portable);
            Assert.That(near?.Radius, Is.EqualTo(60));
            Assert.That(shuttles.CanDetectGrid(near, target, out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(59.9f).Within(0.001f));
            Assert.That(shuttles.CanDetectGrid(shuttles.GetRadarRange(At(60.1f), portable), target), Is.False);
        });
    }

    [Test]
    public async Task GhostRadar()
    {
        var ticker = Server.System<ServerGameTicker>();
        var teams = await Server.AddDummySessions(2);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            foreach (var session in teams)
                ticker.ToggleReady(session, true);
            ticker.StartRound();
        });
        await RunTicksSync(10);
        await Server.WaitPost(() => ticker.JoinAsObserver(Pair.Player!));
        foreach (var admin in new[] { false, true })
        {
            if (admin)
                await Server.WaitPost(() => Server.ResolveDependency<IServerConsoleHost>().ExecuteCommand(Pair.Player!, "aghost"));
            await RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                var ghost = Client.AttachedEntity!.Value;
                Assert.That(CComp<GhostComponent>(ghost).CanGhostInteract, Is.EqualTo(admin));
                var shuttles = Client.System<ShuttleSystem>();
                Assert.That(shuttles.GetRadarRange(new EntityCoordinates(ghost, Vector2.Zero), ghost), Is.Null);
                // A console's origin is grid-relative, not the viewer entity.
                var origin = CComp<TransformComponent>(ghost).Coordinates;
                Assert.That(shuttles.GetRadarRange(origin), Is.Null);
                using var radar = new ShuttleNavControl();
                radar.UpdateState(new NavInterfaceState(256, CEntMan.GetNetCoordinates(origin), Angle.Zero, new()));
                Assert.That(radar.WorldRange, Is.EqualTo(256));
            });
        }
    }

    [Test]
    public async Task RadarTileGeometry()
    {
        EntityUid single = default, elbow = default;
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            // Keep the isolated test tiles at exact coordinates for the inclusive 35 m checks.
            Sites.Field.ArenaRadius = 3000;
            var map = SComp<TransformComponent>(Match.Red.Grid).MapID;
            var maps = Server.System<SharedMapSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Lattice"].TileId);
            var small = maps.CreateGridEntity(map);
            single = small.Owner;
            transform.SetWorldPosition(single, new Vector2(1024, 1024));
            maps.SetTile(small, Vector2i.Zero, tile);
            var corner = maps.CreateGridEntity(map);
            elbow = corner.Owner;
            transform.SetWorldPositionRotation(elbow, new Vector2(-1024, 1024), Angle.FromDegrees(37));
            maps.SetTile(corner, Vector2i.Zero, tile);
            for (var i = 1; i < 5; i++)
            {
                maps.SetTile(corner, new Vector2i(i, 0), tile);
                maps.SetTile(corner, new Vector2i(0, i), tile);
            }
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var shuttles = Client.System<ShuttleSystem>();
            var transform = Client.System<SharedTransformSystem>();
            ShuttleSystem.RadarRange At(EntityUid grid, float x, float y) =>
                new(transform.ToMapCoordinates(new EntityCoordinates(grid, x, y)), null, 35);
            var small = ToClientUid(single);
            Assert.That(shuttles.CanDraw(small), Is.True);
            Assert.That(shuttles.CanDetectGrid(At(small, 36, 0.5f), small, out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(35));
            Assert.That(shuttles.CanDetectGrid(At(small, -35, 0.5f), small), Is.True);
            Assert.That(shuttles.CanDetectGrid(At(small, 36.01f, 0.5f), small), Is.False);

            // The empty corner of the rotated L is inside the circle, but both arms are outside.
            var corner = ToClientUid(elbow);
            Assert.That(shuttles.CanDetectGrid(At(corner, 28, 28), corner), Is.False);
            Assert.That(shuttles.CanDetectGrid(At(corner, 29, 25), corner, out distance), Is.True);
            Assert.That(distance, Is.EqualTo(MathF.Sqrt(24 * 24 + 24 * 24)).Within(0.001f));
        });
        await Server.WaitPost(() => Server.System<Content.Server.Shuttles.Systems.ShuttleSystem>()
            .AddIFFFlag(single, IFFFlags.Hide));
        await RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(Client.System<ShuttleSystem>().CanDraw(ToClientUid(single)), Is.False));
        await Server.WaitPost(() => SEntMan.RemoveComponent<RadarRangeLimitComponent>(
            SComp<TransformComponent>(single).MapUid!.Value));
        await RunTicksSync(10);
        await Client.WaitAssertion(() => Assert.That(Client.System<ShuttleSystem>().CanDraw(ToClientUid(elbow)), Is.False));
    }
}
