#nullable enable
using System.Linq;
using System.Numerics;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Construction.Components;
using Content.Server.GameTicking;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Construction.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private async Task StartDefenseRound()
    {
        await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
    }

    [Test]
    public async Task StarterProductionIsFixedAndIndestructible()
    {
        await StartDefenseRound();
        await Server.WaitAssertion(() =>
        {
            foreach (var member in Match.Members.Values)
            {
                var home = Match.Base(member.Team);
                var machines = SEntMan.AllEntities<SpaceBlockLatheComponent>().Select(e => e.Owner)
                    .Concat(SEntMan.AllEntities<OreSiloComponent>().Select(e => e.Owner))
                    .Where(uid => SComp<TransformComponent>(uid).GridUid == home.Grid).ToArray();
                Assert.That(machines, Has.Length.EqualTo(9));
                foreach (var machine in machines)
                {
                    var name = Prototype(machine);
                    Assert.That(SComp<TransformComponent>(machine).Anchored, Is.True, name);
                    Assert.That(SEntMan.HasComponent<AnchorableComponent>(machine), Is.False, name);
                    Assert.That(SEntMan.HasComponent<ConstructionComponent>(machine), Is.False, name);
                    Assert.That(Hit(machine, Local.Body!.Value, 5000), Is.False, name);
                    Assert.That(Hit(machine, Enemy.Body!.Value, 5000), Is.False, name);
                }
            }

            // A replacement built from an ordinary board must still behave like a regular machine.
            var lathe = SSpawnAtPosition("Autolathe", new EntityCoordinates(Match.Red.Grid, 4.5f, 4.5f));
            Assert.That(SEntMan.HasComponent<AnchorableComponent>(lathe), Is.True);
            Assert.That(SEntMan.HasComponent<ConstructionComponent>(lathe), Is.True);
            Assert.That(Hit(lathe, Local.Body!.Value, 50), Is.True);
        });
    }

    [Test]
    public async Task DestroySentryBeforeHub()
    {
        await StartDefenseRound();
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            var raider = Enemy.Body!.Value;
            var target = SComp<TransformComponent>(home.Sentry).Coordinates;
            var position = target.Offset(Vector2.UnitX * 2);
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(Local.Body!.Value, target.Offset(-Vector2.UnitX * 3));
            transform.SetCoordinates(raider, position);

            // Leave one point of health and verify a boarder's bullet can hit the powered sentry.
            Assert.That(Hit(home.Sentry, raider, 299), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(home.Sentry), Is.False);
            var pistol = SSpawnAtPosition("WeaponPistolMk58", position);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(raider, pistol), Is.True);
            Server.System<SharedGunSystem>().UseChambered(pistol, SComp<ChamberMagazineAmmoProviderComponent>(pistol), raider);
            Server.System<SharedCombatModeSystem>().SetInCombatMode(raider, true);
        });
        await RunSeconds(0.5f); // Drawing a pistol starts its firing cooldown.
        await Server.WaitAssertion(() =>
        {
            var raider = Enemy.Body!.Value;
            var sentry = Match.Base(Local.Team).Sentry;
            var guns = Server.System<SharedGunSystem>();
            Assert.That(guns.TryGetGun(raider, out var gun), Is.True);
            Assert.That(guns.AttemptShoot(raider, gun, SComp<TransformComponent>(sentry).Coordinates, sentry), Is.True);
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            Assert.That(SEntMan.Deleted(home.Sentry), Is.True);
            Assert.That(SEntMan.Deleted(home.Hub), Is.False);
            Assert.That(home.Lost, Is.False);
            Assert.That(Match.Deadline, Is.Null);
            Assert.That(Server.System<MobStateSystem>().IsAlive(Enemy.Body!.Value), Is.True);
        });
    }

    [Test]
    public async Task SentryTracksMovingBoarder()
    {
        await StartDefenseRound();
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            var sentry = Match.Base(Local.Team).Sentry;
            var origin = SComp<TransformComponent>(sentry).Coordinates;
            var raider = Enemy.Body!.Value;
            var transform = Server.System<SharedTransformSystem>();
            transform.SetCoordinates(Local.Body!.Value, origin.Offset(-2 * Vector2.UnitX));
            transform.SetCoordinates(raider, origin.Offset(5 * Vector2.UnitX));

            // Fire in this frame, before movement friction or steering changes the target's velocity.
            // Leading a 6 m/s target by 0.25 s would miss by 1.5 m.
            Server.System<SharedPhysicsSystem>().SetLinearVelocity(raider, 6 * Vector2.UnitY);
            var combat = SEntMan.EnsureComponent<NPCRangedCombatComponent>(sentry);
            combat.Target = raider;
            combat.ShootDelay = 0;
            Server.System<NPCCombatSystem>().Update(1f / 60);
            var damage = Server.System<DamageableSystem>().GetPositiveDamage(SEntity<DamageableComponent>(raider));
            Assert.That(damage.DamageDict.ContainsKey("Heat"), Is.True, "Instant beams should hit a strafing target");
        });
    }

    [TestCase("MobCarp")]
    [TestCase("MoshpitWreckGuard")]
    public async Task SentryFiresVisibleBeamThroughBreach(string hostile)
    {
        await StartDefenseRound();
        var transform = Server.System<SharedTransformSystem>();
        var hitscanEffects = 0;
        void CountEffects(Entity<MetaDataComponent> entity)
        {
            if (entity.Comp.EntityPrototype?.ID == "HitscanEffect")
                hitscanEffects++;
        }
        await Client.WaitPost(() => CEntMan.EntityInitialized += CountEffects);
        EntityUid carp = default;
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            Assert.That(SComp<HTNComponent>(home.Sentry).Enabled, Is.True);
            var origin = SComp<TransformComponent>(home.Sentry).Coordinates;
            var wall = SEntMan.AllEntities<TransformComponent>().Single(e => e.Comp.ParentUid == home.Grid &&
                e.Comp.LocalPosition == origin.Position + 7 * Vector2.UnitX && Prototype(e.Owner) == "WallReinforced");
            SEntMan.DeleteEntity(wall.Owner);
            transform.SetCoordinates(Local.Body!.Value, origin.Offset(2 * Vector2.UnitX));
            carp = SSpawnAtPosition(hostile, origin.Offset(8 * Vector2.UnitX));
            // Hold the carp on the outer walkway while a friendly player stands in the line of fire.
            Server.System<HTNSystem>().SetHTNEnabled((carp, SComp<HTNComponent>(carp)), false);
        });
        await RunSeconds(2);
        await Client.WaitAssertion(() => Assert.That(hitscanEffects, Is.Zero, "Friendly player in the beam path"));
        await Server.WaitAssertion(() =>
        {
            var defender = Local.Body!.Value;
            var damage = Server.System<DamageableSystem>();
            Assert.That(damage.GetPositiveDamage(SEntity<DamageableComponent>(defender)).Empty, Is.True);
            Assert.That(damage.GetPositiveDamage(SEntity<DamageableComponent>(carp)).Empty, Is.True);
            var origin = SComp<TransformComponent>(Match.Base(Local.Team).Sentry).Coordinates;
            transform.SetCoordinates(defender, origin.Offset(-2 * Vector2.UnitX));
        });
        await RunSeconds(3);
        await Client.WaitAssertion(() =>
        {
            CEntMan.EntityInitialized -= CountEffects;
            Assert.That(hitscanEffects, Is.GreaterThanOrEqualTo(3), "Muzzle, beam and impact");
        });
        await Server.WaitAssertion(() => Assert.That(Server.System<MobStateSystem>().IsDead(carp), Is.True));
    }

    [Test]
    public async Task SpaceBlockDefense()
    {
        await Server.AddDummySession();
        await RunUntilSynced();
        var transform = Server.System<SharedTransformSystem>();
        var doors = Server.System<SharedDoorSystem>();
        var damage = Server.System<DamageableSystem>();
        float Injuries(EntityUid body) => damage.GetPositiveDamage(SEntity<DamageableComponent>(body)).GetTotal().Float();
        EntityUid raider = default, defender = default, grid = default, cover = default;
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            raider = Enemy.Body!.Value;
            defender = Local.Body!.Value;
            grid = Match.Base(Local.Team).Grid;
            transform.SetCoordinates(defender, new EntityCoordinates(grid, 4.5f, 7.5f));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            foreach (var member in Match.Members.Values)
            {
                var home = Match.Base(member.Team);
                var enemy = member == Local ? raider : defender;
                var fixtures = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == home.Grid)
                    .Where(e => Prototype(e.Owner) is "WallReinforced" or "MoshpitSpaceBlockAirlockRed" or "MoshpitSpaceBlockAirlockBlue")
                    .ToArray();
                Assert.That(fixtures.Length, Is.EqualTo(56));
                Assert.That(fixtures.Select(f => f.Comp.LocalPosition), Is.Unique);
                foreach (var fixture in fixtures)
                {
                    var offset = Vector2.Abs(fixture.Comp.LocalPosition - home.HubPosition);
                    Assert.That(Math.Max(offset.X, offset.Y), Is.EqualTo(7));
                    if (Math.Min(offset.X, offset.Y) != 0)
                    {
                        Assert.That(Prototype(fixture.Owner), Is.EqualTo("WallReinforced"));
                        continue;
                    }
                    Assert.That(SComp<DoorComponent>(fixture.Owner).BumpOpen, Is.True);
                    Assert.That(doors.CanOpen(fixture.Owner, user: member.Body), Is.True);
                    Assert.That(doors.CanOpen(fixture.Owner, user: enemy), Is.False);
                }
            }
            cover = SSpawnAtPosition("WallSolid", new EntityCoordinates(grid, 11.5f, 7.5f));
            transform.SetCoordinates(raider, new EntityCoordinates(grid, 13.5f, 7.5f));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Injuries(raider), Is.Zero, "Cover");
            Assert.That(Injuries(defender), Is.Zero, "Friendly player");
            transform.SetCoordinates(raider, new EntityCoordinates(grid, 16.5f, 7.5f));
            SEntMan.DeleteEntity(cover);
        });
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Injuries(raider), Is.Zero, "Intact perimeter wall");
            var other = Match.Base(Enemy.Team);
            SEntMan.DeleteEntity(other.Hub);
            transform.SetCoordinates(defender, new EntityCoordinates(other.Grid, 13.5f, 7.5f));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Result, Is.Null);
            Assert.That(Match.Base(Enemy.Team).Lost, Is.True);
            Assert.That(SComp<HTNComponent>(Match.Base(Enemy.Team).Sentry).Enabled, Is.False);
            Assert.That(Injuries(defender), Is.Zero, "Hub offline");
            Hit(Match.Base(Enemy.Team).Sentry, defender, 300);
            transform.SetCoordinates(raider, new EntityCoordinates(grid, 13.5f, 7.5f));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<MobStateSystem>().IsAlive(raider), Is.False, "Exposed boarder");
            Assert.That(Injuries(defender), Is.Zero);
            Assert.That(SEntMan.Deleted(Match.Base(Enemy.Team).Sentry), Is.True);
        });
    }
}
