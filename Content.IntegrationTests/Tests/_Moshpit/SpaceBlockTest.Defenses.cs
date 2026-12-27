#nullable enable
using System.Linq;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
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
            transform.SetCoordinates(raider, new EntityCoordinates(grid, 13.5f, 7.5f));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            foreach (var member in Match.Members.Values)
            {
                var home = Match.Base(member.Team);
                var enemy = member == Local ? raider : defender;
                var fixtures = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == home.Grid)
                    .Where(e => Prototype(e.Owner) is "WallSolid" or "MoshpitSpaceBlockAirlockRed" or "MoshpitSpaceBlockAirlockBlue")
                    .ToArray();
                Assert.That(fixtures.Length, Is.EqualTo(56));
                Assert.That(fixtures.Select(f => f.Comp.LocalPosition), Is.Unique);
                foreach (var fixture in fixtures)
                {
                    var offset = Vector2.Abs(fixture.Comp.LocalPosition - home.HubPosition);
                    Assert.That(Math.Max(offset.X, offset.Y), Is.EqualTo(7));
                    if (Math.Min(offset.X, offset.Y) != 0)
                    {
                        Assert.That(Prototype(fixture.Owner), Is.EqualTo("WallSolid"));
                        continue;
                    }
                    Assert.That(SComp<DoorComponent>(fixture.Owner).BumpOpen, Is.True);
                    Assert.That(doors.CanOpen(fixture.Owner, user: member.Body), Is.True);
                    Assert.That(doors.CanOpen(fixture.Owner, user: enemy), Is.False);
                }
            }
            Assert.That(Injuries(raider), Is.Zero, "Spawn protection");
            cover = SSpawnAtPosition("WallSolid", new EntityCoordinates(grid, 11.5f, 7.5f));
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
            Assert.That(Injuries(raider), Is.Zero, "Walkway");
            var other = Match.Base(Enemy.Team);
            SEntMan.DeleteEntity(other.Hub);
            transform.SetCoordinates(defender, new EntityCoordinates(other.Grid, 13.5f, 7.5f));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Result, Is.Null);
            Assert.That(Match.Base(Enemy.Team).Lost, Is.True);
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
