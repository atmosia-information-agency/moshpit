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
    [TestPrototypes]
    private const string HubPowerPrototypes = """
        - type: entity
          id: TestSpaceBlockPowerHub
          parent: BaseStructure
          components:
          - type: SpaceBlockHub
            team: Red
            capacity: 1
            products: []
          - type: NodeContainer
            nodes:
              output: !type:CableNode
                nodeGroupID: Apc
          - type: PowerSupplier
            voltage: Apc
            supplyRate: 4200
            supplyRampTolerance: 4200

        - type: entity
          id: TestSpaceBlockLoad
          parent: BaseStructure
          components:
          - type: ApcPowerReceiver
          - type: ExtensionCableReceiver
            receptionRange: 1
        """;

    [TestCase(1300f)]
    [TestCase(4200f)]
    public async Task HubPower(float load)
    {
        EntityUid hub = default, receiver = default;
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var deck = CreateIsolatedDeck(3, 2);
            var user = Local.Body!.Value;
            var start = new EntityCoordinates(deck.Owner, 1.5f, 0.5f);
            hub = SSpawnAtPosition("TestSpaceBlockPowerHub", start.Offset(-Vector2.UnitX));
            var position = start.Offset(Vector2.UnitY);
            Server.System<SharedTransformSystem>().SetCoordinates(user, position);
            var coil = SSpawnAtPosition("CableApcStack", position);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(user, coil));
            Server.System<SharedInteractionSystem>().UserInteraction(user, start, null);
            var cable = SEntMan.AllEntities<CableComponent>().Single(e =>
                SComp<TransformComponent>(e.Owner).GridUid == deck.Owner).Owner;
            Assert.That(Server.System<ActionBlockerSystem>().CanInteract(user, cable), Is.True);

            receiver = SSpawnAtPosition("TestSpaceBlockLoad", start.Offset(Vector2.UnitX));
            Server.System<SharedPowerReceiverSystem>().SetLoad(receiver, load);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<PowerSupplierComponent>(hub).CurrentSupply, Is.EqualTo(load));
            Assert.That(SComp<ApcPowerReceiverComponent>(receiver).PowerReceived, Is.EqualTo(load));
            Assert.That(Server.System<SharedPowerReceiverSystem>().IsPowered(receiver), Is.True);
            SEntMan.DeleteEntity(hub);
        });
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(receiver).PowerReceived, Is.Zero);
            Assert.That(Server.System<SharedPowerReceiverSystem>().IsPowered(receiver), Is.False);
        });
    }
}
