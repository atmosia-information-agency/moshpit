using Content.IntegrationTests.Fixtures;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.APC;
using Content.Shared.Coordinates;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class ApcBreakerTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestSustainedLoadApc
          parent: APCBasic
          components:
          - type: Battery
            maxCharge: 500000
            startingCharge: 500000
          - type: PowerNetworkBattery
            maxSupply: 40000
            supplyRampTolerance: 40000

        - type: entity
          id: TestSustainedLoadReceiver
          components:
          - type: Transform
            anchored: true
          - type: ApcPowerReceiver
            powerLoad: 30000
          - type: ExtensionCableReceiver
        """;

    [Test]
    public async Task SustainedLoadLeavesBreakerUnderPlayerControl()
    {
        EntityUid apc = default, receiver = default;
        await Server.WaitPost(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            maps.CreateMap(out var map);
            var grid = maps.CreateGridEntity(map);
            maps.SetTile(grid, Vector2i.Zero, new Tile(1));
            var at = grid.Owner.ToCoordinates();
            apc = SEntMan.SpawnAttachedTo("TestSustainedLoadApc", at);
            SEntMan.SpawnAttachedTo("CableApcExtension", at);
            receiver = SEntMan.SpawnAttachedTo("TestSustainedLoadReceiver", at);
        });

        // Keep the load connected beyond the former three-second trip delay.
        await Pair.RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcComponent>(apc).MainBreakerEnabled, Is.True);
            Assert.That(SComp<ApcPowerReceiverComponent>(receiver).Powered, Is.True);
            Server.System<ServerApcSystem>().ApcToggleBreaker(apc);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcComponent>(apc).MainBreakerEnabled, Is.False);
            Assert.That(SComp<ApcPowerReceiverComponent>(receiver).Powered, Is.False);
        });
    }
}
