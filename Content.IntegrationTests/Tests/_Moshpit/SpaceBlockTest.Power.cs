#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task HubPower()
    {
        EntityUid hub = default, console = default;
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            foreach (var team in new[] { Match.Red, Match.Blue })
                Assert.That(SComp<PowerSupplierComponent>(team.Hub).MaxSupply, Is.EqualTo(50_000));

            var home = Match.Base(Local.Team);
            hub = home.Hub;
            var user = Local.Body!.Value;
            var start = new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX);
            var position = start.Offset(Vector2.UnitY);
            Server.System<SharedTransformSystem>().SetCoordinates(user, position);
            var coil = SSpawnAtPosition("CableApcStack", position);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(user, coil));
            Server.System<SharedInteractionSystem>().UserInteraction(user, start, null);
            var cable = SEntMan.AllEntities<CableComponent>().Single(e =>
                SComp<TransformComponent>(e.Owner).GridUid == home.Grid).Owner;
            Assert.That(Server.System<ActionBlockerSystem>().CanInteract(user, cable), Is.True);

            console = SSpawnAtPosition("ComputerShuttle", start.Offset(Vector2.UnitX));
            Server.System<SharedPowerReceiverSystem>().SetLoad(console, 50_000);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<PowerSupplierComponent>(hub).CurrentSupply, Is.EqualTo(50_000));
            Assert.That(SComp<ApcPowerReceiverComponent>(console).PowerReceived, Is.EqualTo(50_000));
            Assert.That(Server.System<SharedPowerReceiverSystem>().IsPowered(console), Is.True);
            SEntMan.DeleteEntity(hub);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(console).PowerReceived, Is.Zero);
            Assert.That(Server.System<SharedPowerReceiverSystem>().IsPowered(console), Is.False);
        });
    }
}
