#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.LongMarch;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Spectating;
using Content.Server.GameTicking;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class LongMarchRoundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private LongMarchRuleComponent Match => SEntMan.AllEntities<LongMarchRuleComponent>().Single().Comp;
    private LongMarchMember Local => Match.Members[Pair.Player!.UserId];

    [Test]
    public async Task LateJoinsRespectTheLastSurvivor()
    {
        var players = await Server.AddDummySessions(2);
        await Pair.RunUntilSynced();
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitLongMarch");
            ticker.ToggleReady(Pair.Player!, true);
            ticker.StartRound();
            var leader = Local.Body!.Value;
            var rally = new Vector2(6.5f, 0.5f);
            transform.SetWorldPosition(leader, rally);
            Local.ReconnectUntil = TimeSpan.MaxValue;
            ticker.MakeJoinGame(players[0], EntityUid.Invalid);
            var teammate = Match.Members[players[0].UserId].Body!.Value;
            Assert.That(transform.GetWorldPosition(teammate), Is.EqualTo(rally));

            // No rule tick between grace expiry, death and the next join request.
            Local.ReconnectUntil = TimeSpan.Zero;
            Server.System<MobStateSystem>().ChangeMobState(teammate, MobState.Dead);
            ticker.MakeJoinGame(players[1], EntityUid.Invalid);
            Assert.That(Match.Members.ContainsKey(players[1].UserId), Is.False);
            Assert.That(SEntMan.HasComponent<GhostComponent>(players[1].AttachedEntity), Is.True);
        });
        await Pair.RunTicksSync(4);
        await Server.WaitAssertion(() => Assert.That(Match.Wiped, Is.True));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DawnRequiresASurvivor(bool survives)
    {
        await Server.AddDummySessions(1);
        await Pair.RunUntilSynced();
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(LongMarchCVars.Seed, 42);
            ticker.SetGamePreset("MoshpitLongMarch");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(16);
        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.GetComponent<LongMarchStatusComponent>(Client.AttachedEntity!.Value).Waiting, Is.False));

        var mobs = Server.System<MobStateSystem>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid original = default;
        EntityUid teammate = default;
        await Server.WaitAssertion(() =>
        {
            original = Local.Body!.Value;
            teammate = Match.Members.Values.Single(member => member != Local).Body!.Value;
            Assert.That(Pair.Player!.AttachedEntity, Is.EqualTo(original));
            Assert.That(SComp<TransformComponent>(original).MapUid, Is.EqualTo(Match.Grid));
            Assert.That(SEntMan.HasComponent<LongMarchStatusComponent>(teammate), Is.True);
            mobs.ChangeMobState(original, MobState.Dead);
        });
        await Pair.RunTicksSync(6);
        await Server.WaitAssertion(() =>
        {
            var ghost = Pair.Player!.AttachedEntity!.Value;
            Assert.That(Local.Body, Is.Null);
            Assert.That(SEntMan.HasComponent<GhostComponent>(ghost), Is.True);
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(ghost), Is.True);
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(teammate));
            Assert.That(SComp<LongMarchStatusComponent>(ghost).Waiting, Is.True);
            if (!survives)
                mobs.ChangeMobState(teammate, MobState.Dead);
            Match.NextDawn = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(6);
        if (survives)
        {
            await Server.WaitAssertion(() =>
            {
                var replacement = Local.Body!.Value;
                Assert.That(replacement, Is.Not.EqualTo(original));
                Assert.That(Pair.Player!.AttachedEntity, Is.EqualTo(replacement));
                Assert.That(Vector2.Distance(transform.GetWorldPosition(replacement), transform.GetWorldPosition(teammate)),
                    Is.LessThan(1));
                Assert.That(SComp<LongMarchStatusComponent>(replacement).Waiting, Is.False);
                // Bring an ungenerated destination close enough to stream during this test.
                var width = SComp<InfiniteBuildingComponent>(Match.Grid).Layout.Size.X;
                var target = new Vector2(width * 4 + 0.5f, 0.5f);
                transform.SetWorldPosition(Match.Beacon, target);
                transform.SetWorldPosition(replacement, target - Vector2.UnitX * width);
            });
            // Growth is budgeted in wall time, so the tick count depends on server load.
            var anchored = false;
            for (var batch = 0; batch < 64 && !anchored; batch++)
            {
                await Pair.RunTicksSync(4);
                await Server.WaitPost(() => anchored = SComp<TransformComponent>(Match.Beacon).Anchored);
            }
            Assert.That(anchored, Is.True);
            await Server.WaitAssertion(() =>
            {
                transform.SetWorldPosition(Local.Body!.Value, transform.GetWorldPosition(Match.Beacon));
            });
            await Pair.RunTicksSync(4);
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Wiped, Is.EqualTo(!survives));
            Assert.That(Match.ExtractedBy, Is.EqualTo(survives ? Local.Profile.Name : null));
            Assert.That(Match.Respawns, Is.EqualTo(survives ? 1 : 0));
            Assert.That(SEntMan.HasComponent<InfiniteBuildingComponent>(Match.Grid), Is.False);
            Assert.That(SEntMan.Deleted(Match.Beacon), Is.True);
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
            Assert.That(SEntMan.Count<LongMarchStatusComponent>(), Is.Zero);
        });
    }
}
