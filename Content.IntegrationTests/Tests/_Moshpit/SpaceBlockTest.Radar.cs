#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Shuttles.Systems;
using Content.Client.Shuttles.UI;
using Content.Server.GameTicking;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
        EntityCoordinates helm = default;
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
            var handheld = new EntityCoordinates(ToClientUid(player), Vector2.Zero);
            helm = CComp<TransformComponent>(ToClientUid(player)).Coordinates;
            using var radar = new ShuttleNavControl();
            foreach (var origin in new[] { handheld, helm })
            {
                var range = shuttles.GetRadarRange(origin);
                Assert.That(range?.Radius, Is.EqualTo(35));
                Assert.That(shuttles.CanDetectGrid(range, own), Is.True);
                Assert.That(shuttles.CanDetectGrid(range, target), Is.False);
                radar.UpdateState(new NavInterfaceState(256, CEntMan.GetNetCoordinates(origin), Angle.Zero, new()));
                Assert.That(radar.WorldRange, Is.EqualTo(35));
            }

            var map = CComp<TransformComponent>(target).MapUid!.Value;
            var center = Client.System<SharedMapSystem>().GetGridPosition(target);
            bool Detected(Vector2 offset) => shuttles.CanDetectGrid(
                shuttles.GetRadarRange(new EntityCoordinates(map, center + offset)), target);
            Assert.That(Detected(new Vector2(35, 0)), Is.True);
            Assert.That(Detected(new Vector2(25, 25)), Is.False);
            Assert.That(Detected(new Vector2(24, 24)), Is.True);

            // Move the sensor close to the target, ping, then return to the helm without pinging again.
            var near = Client.System<SharedTransformSystem>().ToCoordinates(own,
                new MapCoordinates(center, CComp<TransformComponent>(target).MapID));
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
            screen.SetShuttle(helm);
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
}
