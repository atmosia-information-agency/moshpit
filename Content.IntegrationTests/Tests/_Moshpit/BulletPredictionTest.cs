#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Standing;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class BulletPredictionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase("WeaponPistolMk58", 1, false)]
    [TestCase("WeaponShotgunSawn", 6, false)]
    [TestCase("WeaponPistolMk58", 1, true)]
    public async Task Reconcile(string weapon, int count, bool reject)
    {
        await AddAtmosphere();
        var gun = await PlaceInHands(weapon);
        if (weapon == "WeaponPistolMk58")
            await UseInHand(); // Chamber the first cartridge.
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks();
        await Pair.RunTicksSync(25);
        await Client.WaitRunTicks(1);

        var clientGuns = Client.System<SharedGunSystem>();
        var initial = SGun.GetAmmoCount(ToServer(gun));
        if (reject)
            await Server.WaitPost(() => SCombatMode.SetInCombatMode(SPlayer, false));

        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestShootEvent
        {
            Gun = gun,
            Coordinates = new NetCoordinates(Player, new Vector2(10, 0)),
        }));
        var predicted = Shots(CEntMan, CPlayer);
        Assert.That(predicted, Has.Count.EqualTo(count));
        Assert.That(Shots(SEntMan, SPlayer), Is.Empty);
        Assert.That(clientGuns.GetAmmoCount(ToClient(gun)), Is.EqualTo(initial - 1));
        Assert.That(predicted.TrueForAll(bullet => CEntMan.IsClientSide(bullet.Uid)), Is.True);
        var previous = predicted[0].Position.X;
        var received = false;
        for (var tick = 0; tick < 8; tick++)
        {
            await Server.WaitRunTicks(1);
            await Client.WaitRunTicks(1);
            var clientShots = Shots(CEntMan, CPlayer);
            if (reject && clientShots.Count == 0)
                continue;

            Assert.That(clientShots, Has.Count.EqualTo(count), $"Tick {tick}");
            // The first iteration can replay the request at the original tick.
            if (tick != 0)
                Assert.That(clientShots[0].Position.X, Is.GreaterThan(previous), $"Tick {tick}");
            previous = clientShots[0].Position.X;
            if (CEntMan.IsClientSide(clientShots[0].Uid))
                continue;

            received = true;
            var serverShots = Shots(SEntMan, SPlayer);
            Assert.That(serverShots, Has.Count.EqualTo(count));
            for (var i = 0; i < count; i++)
            {
                Assert.That(CEntMan.GetNetEntity(clientShots[i].Uid), Is.EqualTo(SEntMan.GetNetEntity(serverShots[i].Uid)));
                Assert.That(Vector2.Distance(predicted[i].Velocity, serverShots[i].Velocity), Is.LessThan(0.001f));
            }
        }

        Assert.That(received, Is.EqualTo(!reject));
        Assert.That(Shots(CEntMan, CPlayer), Has.Count.EqualTo(reject ? 0 : count));
        Assert.That(SGun.GetAmmoCount(ToServer(gun)), Is.EqualTo(reject ? initial : initial - 1));
        Assert.That(clientGuns.GetAmmoCount(ToClient(gun)), Is.EqualTo(reject ? initial : initial - 1));
    }

    [Test]
    public async Task TwoPendingShots()
    {
        await AddAtmosphere();
        var gun = await PlaceInHands("WeaponPistolMk58");
        await UseInHand();
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks();
        await Pair.RunTicksSync(25);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CVars.NetPredictTickBias, 10));
        await Pair.RunTicksSync(5);
        var initial = SGun.GetAmmoCount(ToServer(gun));
        for (var i = 0; i < 2; i++)
        {
            if (i != 0)
                await Pair.RunTicksSync(7);
            await Client.WaitPost(() =>
            {
                CEntMan.RaisePredictiveEvent(new RequestShootEvent
                {
                    Gun = gun,
                    Coordinates = new NetCoordinates(Player, 10, 0),
                });
                CEntMan.RaisePredictiveEvent(new RequestStopShootEvent { Gun = gun });
            });
        }
        var local = Shots(CEntMan, CPlayer);
        Assert.That(local, Has.Count.EqualTo(2));
        Assert.That(Shots(SEntMan, SPlayer), Is.Empty);
        await Pair.RunTicksSync(12);
        var server = Shots(SEntMan, SPlayer);
        Assert.That(server, Has.Count.EqualTo(2));
        Assert.That(SGun.GetAmmoCount(ToServer(gun)), Is.EqualTo(initial - 2));
        for (var i = 0; i < 2; i++)
            Assert.That(Vector2.Distance(local[i].Velocity, server[i].Velocity), Is.LessThan(0.001f));
    }

    [Test]
    public async Task ImpactBeforeAcknowledgment()
    {
        await AddAtmosphere();
        var gun = await PlaceInHands("WeaponPistolMk58");
        await UseInHand();
        var target = await SpawnTarget("MobHuman", new NetCoordinates(PlayerCoords.NetEntity,
            PlayerCoords.Position + new Vector2(2, 0)));
        await SetCombatMode(true);
        await Pair.RunSeconds(2f);
        await Pair.SyncTicks();
        await Pair.RunTicksSync(25);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CVars.NetPredictTickBias, 5));
        await Pair.RunTicksSync(5);
        Assert.That(Client.Timing.CurTick.Value, Is.GreaterThanOrEqualTo(Server.Timing.CurTick.Value + 4));
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestShootEvent
        {
            Gun = gun,
            Target = target,
            Coordinates = new NetCoordinates(Player, 2, 0),
        }));
        Assert.That(Shots(CEntMan, CPlayer), Has.Count.EqualTo(1));
        await Pair.RunTicksSync(3);
        Assert.That(Shots(CEntMan, CPlayer), Is.Empty);
        var damage = Server.System<DamageableSystem>();
        Entity<DamageableComponent> victim = (ToServer(target), Comp<DamageableComponent>(target));
        Assert.That(damage.GetPositiveDamage(victim).GetTotal().Float(), Is.Zero);
        await Pair.RunTicksSync(10);
        Assert.That(damage.GetPositiveDamage(victim).GetTotal().Float(), Is.EqualTo(16f));
        Assert.That(Shots(CEntMan, CPlayer), Is.Empty);
        Assert.That(Shots(SEntMan, SPlayer), Is.Empty);
    }

    [Test]
    public async Task FastShotHitsFirstEligibleTarget()
    {
        if (System.Type.GetType("Robust.Server.Physics.SweptCollision`1, Robust.Server") == null)
            Assert.Ignore("The stock server has no projectile sweep helper.");

        await AddAtmosphere();
        var damage = Server.System<DamageableSystem>();
        EntityUid ignored = default, first = default, behind = default;
        await Server.WaitPost(() =>
        {
            var from = SEntMan.GetCoordinates(PlayerCoords);
            ignored = SEntMan.SpawnAtPosition("MobHuman", from.Offset(new Vector2(1, 0)));
            Server.System<StandingStateSystem>().Down(ignored);
            first = SEntMan.SpawnAtPosition("MobHuman", from.Offset(new Vector2(2, 0)));
            behind = SEntMan.SpawnAtPosition("MobHuman", from.Offset(new Vector2(4, 0)));
            var bullet = SEntMan.SpawnAtPosition("BulletPistol", from);
            // Four tiles per 60 Hz substep. Discrete collision alone hits the rear target.
            SGun.ShootProjectile(bullet, Vector2.UnitX, Vector2.Zero, null, SPlayer, 240f);
        });
        await Pair.RunTicksSync(3);
        float Damage(EntityUid uid) => damage.GetPositiveDamage((uid, SEntMan.GetComponent<DamageableComponent>(uid))).GetTotal().Float();
        Assert.That(Damage(SPlayer), Is.Zero);
        Assert.That(Damage(ignored), Is.Zero);
        Assert.That(Damage(first), Is.EqualTo(16f));
        Assert.That(Damage(behind), Is.Zero);
        Assert.That(Shots(SEntMan, SPlayer), Is.Empty);
    }

    private static List<(EntityUid Uid, Vector2 Position, Vector2 Velocity)> Shots(IEntityManager entities, EntityUid player)
    {
        var transform = entities.System<SharedTransformSystem>();
        var shots = new List<(EntityUid Uid, Vector2 Position, Vector2 Velocity)>();
        var query = entities.EntityQueryEnumerator<ProjectileComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var projectile, out var physics))
        {
            if (projectile.Shooter == player)
                shots.Add((uid, transform.GetWorldPosition(uid), physics.LinearVelocity));
        }
        shots.Sort((a, b) => a.Velocity.Y.CompareTo(b.Velocity.Y));
        return shots;
    }
}
