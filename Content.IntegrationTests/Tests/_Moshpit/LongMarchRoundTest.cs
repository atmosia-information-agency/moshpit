#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Moshpit.Server.LongMarch;
using Content.Moshpit.Server.NPC.Hunting;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Spectating;
using Content.Server.GameTicking;
using Content.Server.Interaction;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Prototypes;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pinpointer;
using Robust.Shared;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Moshpit;

[EnsureCVar(Side.Server, typeof(LongMarchCVars), nameof(LongMarchCVars.Seed), 42)]
public sealed class LongMarchRoundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private LongMarchRuleComponent Match => SEntMan.AllEntities<LongMarchRuleComponent>().Single().Comp;
    private LongMarchMember Local => Match.Members[Pair.Player!.UserId];

    private void StartMarch(ServerGameTicker ticker, bool readyAll = false)
    {
        var preset = SProtoMan.EnumeratePrototypes<GamePresetPrototype>().First(p =>
            p.Rules.Any(id => SProtoMan.Index(id).HasComp<LongMarchRuleComponent>(SEntMan.ComponentFactory)));
        ticker.SetGamePreset(preset);
        if (readyAll)
            ticker.ToggleReadyAll(true);
        else
            ticker.ToggleReady(Pair.Player!, true);
        ticker.StartRound();
    }

    [Test]
    [EnsureCVar(Side.Server, typeof(CVars), nameof(CVars.NetPVS), true)]
    public async Task RulePauseAndLiveRemoval()
    {
        await Server.AddDummySessions(1);
        await Pair.RunUntilSynced();
        var ticker = Server.System<ServerGameTicker>();
        var metadata = Server.System<MetaDataSystem>();
        EntityUid rule = default, beacon = default, grid = default;
        NetEntity other = default;
        TimeSpan remaining = default;
        await Server.WaitPost(() =>
        {
            StartMarch(ticker, readyAll: true);
            rule = SEntMan.AllEntities<LongMarchRuleComponent>().Single().Owner;
            beacon = Match.Beacon;
            grid = Match.Grid;
            other = SEntMan.GetNetEntity(Match.Members.Values.Single(m => m != Local).Body!.Value);
            remaining = Match.NextNight - Server.Timing.CurTime;
            metadata.SetEntityPaused(rule, true);
        });
        await Pair.RunTicksSync(16);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<LongMarchStatusComponent>(Client.AttachedEntity), Is.True);
            Assert.That(CEntMan.TryGetEntity(other, out var teammate), Is.True);
            Assert.That(CEntMan.HasComponent<LongMarchStatusComponent>(teammate), Is.False);
        });
        await Server.WaitAssertion(() =>
        {
            metadata.SetEntityPaused(rule, false);
            Assert.That(Match.NextNight - Server.Timing.CurTime, Is.EqualTo(remaining));
            Server.System<MobStateSystem>().ChangeMobState(Local.Body!.Value, MobState.Dead);
        });
        await Pair.RunTicksSync(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(Pair.Player!.AttachedEntity), Is.True);
            var trackers = SEntMan.AllEntities<LongMarchPinpointerComponent>()
                .Where(device => device.Comp.Beacon == beacon).ToArray();
            SEntMan.RemoveComponent<LongMarchRuleComponent>(rule);
            foreach (var tracker in trackers)
            {
                Assert.That(tracker.Comp.Beacon, Is.EqualTo(EntityUid.Invalid));
                Assert.That(SComp<PinpointerComponent>(tracker.Owner).Target, Is.Null);
            }
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
            Assert.That(SEntMan.Count<LongMarchStatusComponent>(), Is.Zero);
            Assert.That(SEntMan.HasComponent<InfiniteBuildingComponent>(grid), Is.False);
        });
        await Pair.RunTicksSync(4);
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(beacon), Is.True));
        await Client.WaitAssertion(() => Assert.That(CEntMan.Count<LongMarchStatusComponent>(), Is.Zero));
    }

    [Test]
    public async Task LateJoinsRespectTheLastSurvivor()
    {
        var players = await Server.AddDummySessions(2);
        await Pair.RunUntilSynced();
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        await Server.WaitAssertion(() =>
        {
            StartMarch(ticker);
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

    [Test]
    [EnsureCVar(Side.Server, typeof(LongMarchCVars), nameof(LongMarchCVars.Day), 43)]
    [EnsureCVar(Side.Server, typeof(LongMarchCVars), nameof(LongMarchCVars.Night), 60)]
    public async Task NightPacksAndDawn()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitAssertion(() =>
        {
            StartMarch(ticker);
            Assert.That(Match.NextWarning, Is.EqualTo(Match.Waves.Warnings.Count(w => w >= TimeSpan.FromSeconds(43))));
        });
        await Pair.RunTicksSync(48);
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.AllEntities<LongMarchRuleComponent>().Single().Owner;
            var prototype = SComp<MetaDataComponent>(rule).EntityPrototype!;
            Assert.That(prototype.TryComp<LongMarchRuleComponent>(out var preset, SEntMan.ComponentFactory));
            var night = preset!.Waves.Night;
            Assert.That(Match.NextDawn - Match.NextNight, Is.EqualTo(TimeSpan.FromSeconds(60)));
            // The new day length applies to the next round, even when this round reaches dawn.
            Server.CfgMan.SetCVar(LongMarchCVars.Day, 99);
            Match.Waves.Nights = [new MarchWave { PerExplorer = 7, Groups = 2, Runners = 1 }];
            Match.Waves.LightDivisor = 6;
            Match.Waves.MainAt = night / 4;
            Match.Waves.GroupSpacing = night / 8;
            Match.Waves.ClosingAt = night / 2;
            Match.Waves.MinRange = 18;
            Match.Waves.MaxRange = 36;
            Match.Waves.Clearance = 10;
            Match.Waves.RetryWindow = TimeSpan.FromSeconds(4);
            Match.Waves.RetryInterval = TimeSpan.FromMilliseconds(20);
            Match.NextNight = Server.Timing.CurTime;
        });
        await Pair.RunTicksSync(20);
        EntityUid first = default;
        await Server.WaitAssertion(() =>
        {
            var attack = Match.NightAttack;
            Assert.That(attack.Hunters, Has.Count.EqualTo(1));
            first = attack.Hunters.Single();
            Assert.That(SComp<MarchHunterComponent>(first).Relentless, Is.True);
            Assert.That(attack.Pending.Select(pack => pack.Size), Is.EqualTo(new[] { 3, 2, 1 }));
            Assert.That(attack.Pending.Peek().Runners, Is.EqualTo(1));
            Assert.That(attack.Pending.Select(pack => pack.At.TotalSeconds),
                Is.EqualTo(new[] { 15, 22.5, 30 }).Within(0.001));
            Server.System<MobStateSystem>().ChangeMobState(first, MobState.Dead);
            Match.NextNight = Server.Timing.CurTime - attack.Pending.Peek().At;
        });
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.NightAttack.Hunters.Count, Is.GreaterThan(1));
            Assert.That(Match.NightAttack.Hunters, Does.Not.Contain(first));
            Assert.That(SComp<MarchHunterComponent>(first).Relentless, Is.False);
            first = Match.NightAttack.Hunters[0];
            Match.NextDawn = Server.Timing.CurTime;
        });
        await Pair.RunTicksSync(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Nights, Is.EqualTo(1));
            Assert.That((Match.NextNight - Server.Timing.CurTime).TotalSeconds, Is.EqualTo(43).Within(0.2));
            Assert.That(Match.NightAttack.Pending, Is.Empty);
            Assert.That(SComp<MarchHunterComponent>(first).Relentless, Is.False);
            Server.System<MobStateSystem>().ChangeMobState(Local.Body!.Value, MobState.Dead);
        });
        await Pair.RunTicksSync(4);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task DawnRequiresASurvivor(bool survives)
    {
        await Server.AddDummySessions(1);
        await Pair.RunUntilSynced();
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() => StartMarch(ticker, readyAll: true));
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
                var site = SComp<TransformComponent>(Match.Beacon).Coordinates;
                Assert.That(Server.System<MarchDefensePlacementSystem>().IsClear(site), Is.False);
                transform.SetWorldPosition(Local.Body!.Value, transform.GetWorldPosition(Match.Beacon));
            });
            await Pair.RunTicksSync(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(Match.Charged, Is.Null, "Arriving should leave time for preparation");
                Match.Waves.ChargeTime = TimeSpan.FromSeconds(1);
                Match.Waves.ChargeRange = 2;
                Match.Waves.Extraction = [new MarchWave { PerExplorer = 1 }];
                var use = Server.System<InteractionSystem>();
                Assert.That(use.InteractionActivate(teammate, Match.Beacon), Is.False);
                Assert.That(use.InteractionActivate(Local.Body!.Value, Match.Beacon), Is.True);
            });
            await Pair.RunTicksSync(6);
            await Client.WaitAssertion(() =>
            {
                var status = CEntMan.GetComponent<LongMarchStatusComponent>(Client.AttachedEntity!.Value);
                Assert.That(status.Charging, Is.True);
                Assert.That(status.ChargeSecondsLeft, Is.EqualTo(1));
                Assert.That(CEntMan.AllEntities<MarchBeaconComponent>().Single().Comp.Floor, Is.Not.Empty);
            });
            TimeSpan saved = default;
            await Server.WaitAssertion(() =>
            {
                Assert.That(Match.Charging, Is.True);
                Assert.That(Match.Charged, Is.GreaterThan(TimeSpan.Zero));
                transform.SetWorldPosition(Local.Body!.Value, transform.GetWorldPosition(teammate));
                saved = Match.Charged!.Value;
            });
            await Pair.RunTicksSync(8);
            await Client.WaitAssertion(() =>
                Assert.That(CEntMan.GetComponent<LongMarchStatusComponent>(Client.AttachedEntity!.Value).Charging, Is.False));
            await Server.WaitAssertion(() =>
            {
                Assert.That(Match.Charged, Is.EqualTo(saved));
                Assert.That(Match.Charging, Is.False);
                // A different defender can take over without interacting again.
                transform.SetWorldPosition(teammate, transform.GetWorldPosition(Match.Beacon));
                Match.Waves.ChargeTime = saved + TimeSpan.FromMilliseconds(1);
            });
            await Pair.RunTicksSync(4);
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Wiped, Is.EqualTo(!survives));
            Assert.That(Match.ExtractedBy, Is.EqualTo(survives ? Match.Members.Values.Single(m => m != Local).Profile.Name : null));
            Assert.That(Match.Respawns, Is.EqualTo(survives ? 1 : 0));
            Assert.That(SEntMan.HasComponent<InfiniteBuildingComponent>(Match.Grid), Is.False);
            Assert.That(SEntMan.Deleted(Match.Beacon), Is.True);
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
            Assert.That(SEntMan.Count<LongMarchStatusComponent>(), Is.Zero);
        });
    }
}
