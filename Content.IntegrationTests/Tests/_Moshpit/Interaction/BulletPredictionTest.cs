#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.GameTicking;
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
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class BulletPredictionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const int SpreadCount = 4;

    [TestPrototypes]
    private static readonly string PredictionPrototypes = $$"""
        - type: entity
          id: TestPredictionShotgun
          parent: WeaponShotgunSawn
          components:
          - type: BallisticAmmoProvider
            proto: TestPredictionShell

        - type: entity
          id: TestPredictionShell
          parent: ShellShotgun
          components:
          - type: CartridgeAmmo
            proto: TestPredictionSpread

        - type: entity
          id: TestPredictionSpread
          parent: PelletShotgunSpread
          components:
          - type: ProjectileSpread
            proto: PelletShotgun
            count: {{SpreadCount}}
            spread: 10

        - type: entity
          id: TestPredictionPair
          parent: TestPredictionSpread
          components:
          - type: ProjectileSpread
            count: 2

        - type: entity
          id: TestPredictionFallback
          parent: BaseGameRule
          components:
          - type: CartridgeProjectilesRule
            replacements:
              TestPredictionSpread: TestPredictionPair
              BulletPistol: TestPredictionPair

        - type: entity
          id: TestPredictionSubstitution
          parent: BaseGameRule
          components:
          - type: CartridgeProjectilesRule
            priority: 1
            replacements:
              TestPredictionSpread: BulletPistol

        - type: entity
          id: TestPredictionTiedSubstitution
          parent: TestPredictionFallback
          components:
          - type: CartridgeProjectilesRule
            priority: 1

        - type: entity
          id: TestPredictionSweep
          parent: BulletPistol
          components:
          - type: Projectile
            damage:
              types:
                Piercing: 8
        """;

    [TestCase("WeaponPistolMk58", 1, false)]
    [TestCase("TestPredictionShotgun", SpreadCount, false)]
    [TestCase("WeaponPistolMk58", 1, true)]
    public async Task Reconcile(string weapon, int count, bool reject)
    {
        await AddAtmosphere();
        var gun = await PlaceInHands(weapon);
        if (weapon == "WeaponPistolMk58")
            await UseInHand(); // Chamber the first cartridge.
        await ReconcileShot(gun, count, reject);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CountedAmmoUsesRuleAtShotTime(bool endBeforeShot)
    {
        await AddAtmosphere();
        var previous = Server.CfgMan.GetCVar(CVars.NetPVS);
        try
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, true));
            var ticker = Server.System<ServerGameTicker>();
            EntProtoId fallback = "TestPredictionFallback";
            EntProtoId substitution = "TestPredictionSubstitution";
            await Server.WaitAssertion(() => Assert.That(ticker.StartGameRule(fallback), Is.True));

            // Change the higher priority rule after obtaining the gun, before its counted shell exists.
            EntityUid rule = default;
            if (endBeforeShot)
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(ticker.StartGameRule(substitution, out var started), Is.True);
                    rule = started!.Value.Owner;
                });
            }

            var gun = await PlaceInHands("TestPredictionShotgun");
            if (endBeforeShot)
            {
                await Pair.RunTicksSync(10);
                await Server.WaitAssertion(() => Assert.That(ticker.EndGameRule(rule), Is.True));
            }
            else
            {
                await Server.WaitAssertion(() =>
                {
                    Assert.That(ticker.StartGameRule(substitution), Is.True);
                    // A later rule with the same priority loses the network ID tie-break.
                    EntProtoId tied = "TestPredictionTiedSubstitution";
                    Assert.That(ticker.StartGameRule(tied), Is.True);
                });
            }

            // The fallback also maps BulletPistol. A second substitution would give two shots instead of one.
            await ReconcileShot(gun, endBeforeShot ? 2 : 1, false);
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CVars.NetPVS, previous));
        }
    }

    private async Task ReconcileShot(NetEntity gun, int count, bool reject)
    {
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
        Assert.That(damage.GetPositiveDamage(victim).GetTotal().Float(), Is.Positive);
        Assert.That(Shots(CEntMan, CPlayer), Is.Empty);
        Assert.That(Shots(SEntMan, SPlayer), Is.Empty);
    }

    [Test]
#if MOSHPIT_STOCK_SERVER
    [Ignore("Stock server comparison explicitly disables projectile sweeps.")]
#endif
    public async Task FastShotHitsFirstEligibleTarget()
    {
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
            var bullet = SEntMan.SpawnAtPosition("TestPredictionSweep", from);
            // Four tiles per 60 Hz substep. Discrete collision alone hits the rear target.
            SGun.ShootProjectile(bullet, Vector2.UnitX, Vector2.Zero, null, SPlayer, 240f);
        });
        await Pair.RunTicksSync(3);
        // Unrelated environmental damage can already be present on the shooter.
        float Damage(EntityUid uid) => damage.GetPositiveDamage((uid, SEntMan.GetComponent<DamageableComponent>(uid)))
            .DamageDict.GetValueOrDefault("Piercing").Float();
        Assert.That(Damage(SPlayer), Is.Zero);
        Assert.That(Damage(ignored), Is.Zero);
        Assert.That(Damage(first), Is.Positive);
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
