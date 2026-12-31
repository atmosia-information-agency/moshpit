#nullable enable
using System.Linq;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Moshpit.Shared.Spectating;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Destructible;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task LastDeathWithBodiesLeftBehind(bool bothHubsLost, bool disconnectWhileWaiting)
    {
        var ticker = Server.System<ServerGameTicker>();
        var mobs = Server.System<MobStateSystem>();
        var destructible = Server.System<DestructibleSystem>();
        var others = await Server.AddDummySessions(3);
        var eliminated = others[0];
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Match.RespawnDelay = TimeSpan.FromSeconds(10);
            Match.LastStand = Match.SuddenDeath = TimeSpan.FromSeconds(20);
        });
        await RunUntilSynced();
        EntityUid first = default, last = default;
        await Server.WaitPost(() =>
        {
            var enemies = Match.Members.Values.Where(m => m.Team != Local.Team).ToArray();
            first = enemies[0].Body!.Value;
            last = enemies[1].Body!.Value;
            mobs.ChangeMobState(first, MobState.Dead, origin: Local.Body);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(mobs.IsDead(first), Is.True);
            var waiting = Match.Members.Single(p => p.Value.RespawnAt != null);
            eliminated = others.Single(session => session.UserId == waiting.Key);
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(eliminated.AttachedEntity), Is.True);
        });
        var originalGhost = eliminated.AttachedEntity!.Value;
        if (disconnectWhileWaiting)
            await Server.RemoveDummySession(eliminated);
        await Server.WaitAssertion(() =>
        {
            var team = Match.Members.Values.Single(m => m.Body == last).Team;
            var enemyHub = Match.Base(team).Hub;
            var homeHub = Match.Base(Local.Team).Hub;
            Assert.That(Hit(enemyHub, Local.Body!.Value, destructible.DestroyedAt(enemyHub).Int()), Is.True);
            if (bothHubsLost)
                Assert.That(Hit(homeHub, last, destructible.DestroyedAt(homeHub).Int()), Is.True);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Match.Deadline, Is.GreaterThan(SGameTiming.CurTime));
            Assert.That(Match.Members.Values.All(m => m.RespawnAt == null), Is.True);
            if (disconnectWhileWaiting)
                return;
            var ghost = eliminated.AttachedEntity!.Value;
            Assert.That(SEntMan.HasComponent<GhostComponent>(ghost), Is.True);
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
        });
        if (!disconnectWhileWaiting)
            await Server.RemoveDummySession(eliminated);
        await RunTicksSync(5);
        var returning = await Server.AddDummySession(eliminated.Name);
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(returning, out var ghost), Is.True);
            Assert.That(ghost, Is.EqualTo(originalGhost));
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.EqualTo(Match.Members[returning.UserId].Team));
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Watching, Is.True);
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(ghost), Is.True);
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(last));
            mobs.ChangeMobState(last, MobState.Dead, origin: Local.Body);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(mobs.IsDead(last), Is.True);
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Blue : SpaceBlockResult.Red));
        });
    }

    [TestCase(true, true, SpaceBlockResult.Red)]
    [TestCase(false, true, SpaceBlockResult.Blue)]
    [TestCase(false, false, null)]
    public async Task SuddenDeathTimeout(bool downBlue, bool enrichBlue, SpaceBlockResult? expected)
    {
        var ticker = Server.System<ServerGameTicker>();
        var pricing = Server.System<PricingSystem>();
        var timeout = TimeSpan.FromSeconds(9);
        TimeSpan lostAt = default;
        await Server.AddDummySessions(3);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            // Equalize the starting appraisals across randomized characters and team uniforms.
            var startingValue = Math.Ceiling(Match.Members.Values.Max(m => pricing.GetPrice(m.Body!.Value))) + 1;
            foreach (var member in Match.Members.Values)
            {
                var body = member.Body!.Value;
                SEntMan.EnsureComponent<StaticPriceComponent>(body).Price += startingValue - pricing.GetPrice(body);
                Assert.That(pricing.GetPrice(body), Is.EqualTo(startingValue).Within(0.001));
            }
            var blue = Match.Members.Values.Where(m => m.Team == SpaceBlockTeam.Blue).ToArray();
            if (downBlue)
                Server.System<MobStateSystem>().ChangeMobState(blue[0].Body!.Value, MobState.Critical);
            if (enrichBlue)
            {
                // The carrier alone is worth more than both opponents. Survivor count still wins first.
                var carrier = blue[1].Body!.Value;
                var loot = SSpawnAtPosition(null, SComp<TransformComponent>(carrier).Coordinates);
                SEntMan.EnsureComponent<ItemComponent>(loot);
                SEntMan.EnsureComponent<StaticPriceComponent>(loot).Price = 2 * startingValue + 1;
                Assert.That(Server.System<SharedHandsSystem>().TryForcePickupAnyHand(carrier, loot), Is.True);
                Assert.That(pricing.GetPrice(carrier), Is.GreaterThan(2 * startingValue));
            }
            Match.SuddenDeath = timeout;
            lostAt = SGameTiming.CurTime;
            SEntMan.DeleteEntity(Match.Blue.Hub);
            SEntMan.DeleteEntity(Match.Red.Hub);
        });
        await RunUntilSynced();
        TimeSpan? clientDeadline = null;
        await Client.WaitAssertion(() =>
        {
            var status = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.RedLost && status.BlueLost, Is.True);
            clientDeadline = status.Deadline;
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Match.Deadline, Is.InRange(lostAt + timeout, SGameTiming.CurTime + timeout));
            Assert.That(clientDeadline, Is.EqualTo(Match.Deadline));
            Match.Deadline = TimeSpan.Zero;
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            if (expected != null)
                Assert.That(Match.Result, Is.EqualTo(expected));
            else
            {
                Assert.That(Match.Result, Is.AnyOf(SpaceBlockResult.Red, SpaceBlockResult.Blue));
                Assert.That(Match.TimeoutSummary, Is.EqualTo(Loc.GetString("spaceblock-time-random")));
            }
        });
    }

    [Test]
    public async Task SuddenDeathReconnectGrace()
    {
        var ticker = Server.System<ServerGameTicker>();
        var opponent = await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Match.SuddenDeath = TimeSpan.FromSeconds(20);
            Match.ReconnectGrace = TimeSpan.FromSeconds(3);
            SEntMan.DeleteEntity(Match.Blue.Hub);
            SEntMan.DeleteEntity(Match.Red.Hub);
        });
        await Server.RemoveDummySession(opponent);
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Enemy.ReconnectUntil, Is.GreaterThan(SGameTiming.CurTime));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Blue : SpaceBlockResult.Red));
        });
    }
}
