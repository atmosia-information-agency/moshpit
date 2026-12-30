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
using Content.Shared.Shuttles.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private const float HelmRange = 23;
    private const float PortableRange = 47;

    private void SetRadarLimits()
    {
        var map = SComp<TransformComponent>(Match.Red.Grid).MapUid!.Value;
        var limit = SEntMan.EnsureComponent<RadarRangeLimitComponent>(map);
        limit.Range = HelmRange;
        limit.HandheldRange = PortableRange;
        limit.UnlimitedPoweredConsoles = true;
        SEntMan.Dirty(map, limit);
    }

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
            SetRadarLimits();
            home = Match.Base(Local.Team).Grid;
            other = CreateIsolatedDeck(3, 2).Owner;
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
            Assert.That(range?.Radius, Is.EqualTo(HelmRange));
            Assert.That(shuttles.CanDetectGrid(range, own), Is.True);
            Assert.That(shuttles.CanDetectGrid(range, target), Is.False);
            radar.UpdateState(new NavInterfaceState(SharedRadarConsoleSystem.DefaultMaxRange,
                CEntMan.GetNetCoordinates(helm), Angle.Zero, new()));
            Assert.That(radar.WorldRange, Is.EqualTo(HelmRange));

            // Only the last 25 cm of the test deck are visible, not its center.
            var transform = Client.System<SharedTransformSystem>();
            MapCoordinates At(float x, float y) => transform.ToMapCoordinates(new EntityCoordinates(target, x, y));
            var near = transform.ToCoordinates(own, At(3 + HelmRange - 0.25f, 1));
            Assert.That(shuttles.CanDetectGrid(shuttles.GetRadarRange(near), target, out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(HelmRange - 0.25f).Within(0.001f));
            Assert.That(shuttles.CanDetectGrid(new(At(3 + HelmRange + 0.1f, 1), own, HelmRange), target), Is.False);
            Assert.That(shuttles.CanDetectGrid(new(At(3 + 17, 2 + 17), own, HelmRange), target), Is.False);
            Assert.That(shuttles.CanDetectGrid(new(At(3 + 16, 2 + 16), own, HelmRange), target), Is.True);

            // The shuttle must lose the ping even while the target is still in handheld range.
            beyondHelmRange = transform.ToCoordinates(own, At(3 + HelmRange + 1, 1));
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
            radar.UpdateState(new NavInterfaceState(SharedRadarConsoleSystem.DefaultMaxRange,
                CEntMan.GetNetCoordinates(helm), Angle.Zero, new()));
            Assert.That(radar.WorldRange, Is.EqualTo(SharedRadarConsoleSystem.DefaultMaxRange));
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
            SetRadarLimits();
            other = CreateIsolatedDeck(3, 2).Owner;
            var deck = CreateIsolatedDeck(2, 1);
            var player = Local.Body!.Value;
            var userPosition = new EntityCoordinates(deck.Owner, 0.5f, 0.5f);
            Server.System<SharedTransformSystem>().SetCoordinates(player, userPosition);
            computer = SSpawnAtPosition("ComputerRadar", userPosition.Offset(Vector2.UnitX));
            Server.System<SharedPowerReceiverSystem>().SetNeedsPower(computer, false);
            handheld = SSpawnAtPosition("HandHeldMassScanner", userPosition);
            foreach (var scanner in new[] { handheld, computer })
            {
                Server.System<SharedRadarConsoleSystem>().SetRange(scanner, SharedRadarConsoleSystem.DefaultMaxRange,
                    SComp<RadarConsoleComponent>(scanner));
            }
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
            Assert.That(screens[portable].WorldRange, Is.EqualTo(PortableRange));
            Assert.That(screens[stationary].WorldRange, Is.EqualTo(SharedRadarConsoleSystem.DefaultMaxRange));

            var shuttles = Client.System<ShuttleSystem>();
            var transform = Client.System<SharedTransformSystem>();
            var target = ToClientUid(other);
            var origin = CComp<TransformComponent>(stationary).Coordinates;
            Assert.That(shuttles.GetRadarRange(origin, stationary), Is.Null);
            Assert.That(shuttles.GetRadarRange(origin)?.Radius, Is.EqualTo(HelmRange));
            EntityCoordinates At(float offset) => transform.ToCoordinates(origin.EntityId,
                transform.ToMapCoordinates(new EntityCoordinates(target, 3 + offset, 1)));
            var near = shuttles.GetRadarRange(At(PortableRange - 0.1f), portable);
            Assert.That(near?.Radius, Is.EqualTo(PortableRange));
            Assert.That(shuttles.CanDetectGrid(near, target, out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(PortableRange - 0.1f).Within(0.001f));
            Assert.That(shuttles.CanDetectGrid(shuttles.GetRadarRange(At(PortableRange + 0.1f), portable), target), Is.False);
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
            SetRadarLimits();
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
                var map = CComp<TransformComponent>(ghost).MapUid!.Value;
                Assert.That(CComp<RadarRangeLimitComponent>(map).Range, Is.EqualTo(HelmRange));
                var shuttles = Client.System<ShuttleSystem>();
                Assert.That(shuttles.GetRadarRange(new EntityCoordinates(ghost, Vector2.Zero), ghost), Is.Null);
                // A console's origin is grid-relative, not the viewer entity.
                var origin = CComp<TransformComponent>(ghost).Coordinates;
                Assert.That(shuttles.GetRadarRange(origin), Is.Null);
                using var radar = new ShuttleNavControl();
                radar.UpdateState(new NavInterfaceState(SharedRadarConsoleSystem.DefaultMaxRange,
                    CEntMan.GetNetCoordinates(origin), Angle.Zero, new()));
                Assert.That(radar.WorldRange, Is.EqualTo(SharedRadarConsoleSystem.DefaultMaxRange));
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
            SetRadarLimits();
            single = CreateIsolatedDeck(1, 1).Owner;
            var maps = Server.System<SharedMapSystem>();
            var corner = CreateIsolatedDeck(1, 1);
            elbow = corner.Owner;
            Server.System<SharedTransformSystem>().SetWorldRotation(elbow, Angle.FromDegrees(37));
            var tile = maps.GetTileRef(corner, Vector2i.Zero).Tile;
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
                new(transform.ToMapCoordinates(new EntityCoordinates(grid, x, y)), null, HelmRange);
            var small = ToClientUid(single);
            Assert.That(shuttles.CanDraw(small), Is.True);
            Assert.That(shuttles.CanDetectGrid(At(small, 1 + HelmRange, 0.5f), small, out var distance), Is.True);
            Assert.That(distance, Is.EqualTo(HelmRange));
            Assert.That(shuttles.CanDetectGrid(At(small, -HelmRange, 0.5f), small), Is.True);
            Assert.That(shuttles.CanDetectGrid(At(small, 1 + HelmRange + 0.01f, 0.5f), small), Is.False);

            // The empty corner of the rotated L is inside the circle, but both arms are outside.
            var corner = ToClientUid(elbow);
            Assert.That(shuttles.CanDetectGrid(At(corner, 20, 20), corner), Is.False);
            Assert.That(shuttles.CanDetectGrid(At(corner, 21, 17), corner, out distance), Is.True);
            Assert.That(distance, Is.EqualTo(MathF.Sqrt(16 * 16 + 16 * 16)).Within(0.001f));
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
