#nullable enable
using Content.Server.Explosion.Components;
using Content.Server.GameTicking;
using Content.Shared.Damage.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    // Explosion prototypes can't inherit. Catch upstream damage changes and new damage paths separately.
    [Test]
    public async Task LauncherDamageOnlyInSpaceBlock()
    {
        string[] types = ["Blast", "Frag", "Baton", "EMP", "Flash", "Cleanade"];
        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var outside = maps.CreateMap(out var id);
            foreach (var type in types)
            {
                var cartridge = SSpawnAtPosition("Grenade" + type, new EntityCoordinates(outside, 1, 1));
                Assert.That(SComp<CartridgeAmmoComponent>(cartridge).Prototype.Id, Is.EqualTo("BulletGrenade" + type));
            }
            maps.DeleteMap(id);

            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var pos = SComp<TransformComponent>(Local.Body!.Value).Coordinates;
            foreach (var type in types)
            {
                var cartridge = SSpawnAtPosition("Grenade" + type, pos);
                var projectile = SSpawnAtPosition(SComp<CartridgeAmmoComponent>(cartridge).Prototype.Id, pos);
                var original = SSpawnAtPosition("BulletGrenade" + type, pos);
                Assert.That(SComp<ProjectileComponent>(projectile).Damage,
                    Is.EqualTo(SComp<ProjectileComponent>(original).Damage / 5f), type);
                if (SEntMan.TryGetComponent<StaminaDamageOnCollideComponent>(original, out var stamina))
                    Assert.That(SComp<StaminaDamageOnCollideComponent>(projectile).Damage, Is.EqualTo(stamina.Damage / 5f));
                if (SEntMan.TryGetComponent<ProjectileGrenadeComponent>(original, out var payload))
                {
                    var frag = SComp<ProjectileGrenadeComponent>(projectile);
                    Assert.That(frag.Capacity, Is.EqualTo(payload.Capacity));
                    var pellet = SSpawnAtPosition(frag.FillPrototype!.Value.Id, pos);
                    var stockPellet = SSpawnAtPosition(payload.FillPrototype!.Value.Id, pos);
                    Assert.That(SComp<ProjectileComponent>(pellet).Damage,
                        Is.EqualTo(SComp<ProjectileComponent>(stockPellet).Damage / 5f));
                }
                if (!SEntMan.TryGetComponent<ExplosiveComponent>(original, out var stock))
                    continue;

                var scaled = SComp<ExplosiveComponent>(projectile);
                Assert.That(scaled.TotalIntensity, Is.EqualTo(stock.TotalIntensity));
                Assert.That(scaled.MaxIntensity, Is.EqualTo(stock.MaxIntensity));
                Assert.That(scaled.IntensitySlope, Is.EqualTo(stock.IntensitySlope));
                Assert.That(SProtoMan.Index(scaled.ExplosionType).DamagePerIntensity,
                    Is.EqualTo(SProtoMan.Index(stock.ExplosionType).DamagePerIntensity / 5f), type);
            }

            var rocket = SSpawnAtPosition("CartridgeRocket", pos);
            Assert.That(SComp<CartridgeAmmoComponent>(rocket).Prototype.Id, Is.EqualTo("BulletRocket"));
        });
    }
}
