#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Storage.Components;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class LockerAtmosphereTest : GameTest
{
    [TestPrototypes]
    private const string Lockers = """
        - type: entity
          id: TestAirtightLocker
          components:
          - type: EntityStorage
          - type: ContainerAir
            airVolume: 300
            airtight: true

        - type: entity
          id: TestLeakyLocker
          parent: TestAirtightLocker
          components:
          - type: ContainerAir
            airtight: false
        """;

    [TestCase(false, true)]
    [TestCase(false, false)]
    [TestCase(true, true)]
    [TestCase(true, false)]
    public async Task OccupantAir(bool simulatedTile, bool airtight)
    {
        var map = await CreateTestMap();
        var atmos = Server.System<AtmosphereSystem>();
        var storage = Server.System<EntityStorageSystem>();
        var containers = Server.System<ContainerAirSystem>();
        if (simulatedTile)
        {
            await Server.WaitPost(() => SEntMan.AddComponent<GridAtmosphereComponent>(map.Grid));
            await RunSeconds(2 * atmos.AtmosTime);
        }

        await Server.WaitAssertion(() =>
        {
            var coords = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
            var occupant = SSpawnAtPosition("MobHuman", coords);
            var planet = new GasMixture(Atmospherics.CellVolume) { Temperature = 295 };
            planet.AdjustMoles(Gas.Oxygen, 22);
            planet.AdjustMoles(Gas.Nitrogen, 78);
            atmos.SetMapAtmosphere(map.MapUid, false, planet);

            var outside = atmos.GetContainingMixture(occupant)!;
            Assert.That(outside.Immutable, Is.EqualTo(!simulatedTile));
            if (simulatedTile)
            {
                // The station tile must take precedence over the different planetary mixture.
                outside.Temperature = 285;
                outside.AdjustMoles(Gas.Oxygen, 17);
                outside.AdjustMoles(Gas.Nitrogen, 67);
            }

            var pressure = outside.Pressure;
            var oxygen = outside.GetMoles(Gas.Oxygen);
            Assert.That(oxygen, Is.Positive);

            var locker = SSpawnAtPosition(airtight ? "TestAirtightLocker" : "TestLeakyLocker", coords);
            Assert.That(containers.TryGetAir(locker, out var stored), Is.True);
            Assert.That(stored!.Pressure, Is.EqualTo(airtight ? pressure : 0).Within(0.01f));
            storage.OpenStorage(locker);
            storage.CloseStorage(locker);
            Assert.That(SComp<EntityStorageComponent>(locker).Contents.ContainedEntities, Does.Contain(occupant));
            var inside = atmos.GetContainingMixture(occupant)!;
            Assert.That(inside, Is.SameAs(airtight ? stored : outside));
            Assert.That(inside.Pressure, Is.EqualTo(pressure).Within(0.01f));
            Assert.That(inside.GetMoles(Gas.Oxygen) / inside.Volume,
                Is.EqualTo(oxygen / outside.Volume).Within(0.00001f));
            var taken = simulatedTile && airtight ? stored.GetMoles(Gas.Oxygen) : 0;
            Assert.That(outside.GetMoles(Gas.Oxygen), Is.EqualTo(oxygen - taken).Within(0.001f));

            storage.OpenStorage(locker);
            Assert.That(stored.TotalMoles, Is.Zero);
            Assert.That(outside.GetMoles(Gas.Oxygen), Is.EqualTo(oxygen).Within(0.001f));
        });
    }
}
