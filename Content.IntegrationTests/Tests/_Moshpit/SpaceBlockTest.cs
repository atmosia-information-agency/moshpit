#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private SpaceBlockMember Local => Match.Members[Pair.Player!.UserId];
    private SpaceBlockMember Enemy => Match.Members.Values.Single(m => m.Team != Local.Team);

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    private bool Hit(EntityUid target, EntityUid player, int amount)
    {
        var damage = new DamageSpecifier(SProtoMan.Index(Blunt), amount);
        return Server.System<DamageableSystem>().TryChangeDamage(target, damage, origin: player);
    }

    [Test]
    public async Task JoiningAndReconnecting()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        var late = await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => ticker.MakeJoinGame(late, EntityUid.Invalid));
        await Pair.RunTicksSync(5);
        var body = late.AttachedEntity!.Value;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members, Has.Count.EqualTo(2));
            Assert.That(Enemy.Body, Is.EqualTo(body));
            Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
            Assert.That(Hit(body, Local.Body!.Value, 1), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(body, new AttackAttemptEvent(body));
            Assert.That(Hit(body, Local.Body.Value, 1), Is.True);
            SEntMan.DeleteEntity(Match.Base(Enemy.Team).Hub);
        });
        await Pair.RunTicksSync(5);
        await Server.RemoveDummySession(late);
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.DisallowLateJoin, Is.True);
            Assert.That(Enemy.Body, Is.EqualTo(body));
        });
        await Client.WaitAssertion(() =>
        {
            var status = CEntMan.GetComponent<SpaceBlockPlayerComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.Deadline, Is.Not.Null);
            Assert.That(status.BlueLost, Is.Not.EqualTo(status.RedLost));
        });

        var returning = await Server.AddDummySession(late.Name);
        var observer = await Server.AddDummySession("spectator");
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => ticker.MakeJoinGame(observer, EntityUid.Invalid));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members, Has.Count.EqualTo(2));
            Assert.That(returning.AttachedEntity, Is.EqualTo(body));
            var view = SComp<SpaceBlockPlayerComponent>(observer.AttachedEntity!.Value);
            Assert.That(view.Watching, Is.True);
            Assert.That(view.Team, Is.Null);
            Server.System<MobStateSystem>().ChangeMobState(body, MobState.Critical);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Enemy.Body, Is.EqualTo(body));
        });
    }

    [Test]
    public async Task ConsecutiveMatches()
    {
        var ticker = Server.System<ServerGameTicker>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.RoundRestartTime, 1f);
            Server.CfgMan.SetCVar(CCVars.RestrictedNames, false);
            Server.CfgMan.SetCVar(CCVars.ICNameCase, false);
            Server.CfgMan.SetCVar(CCVars.ICRandomCharacters, false);
            var id = Pair.Player!.UserId;
            prefs.SetProfile(id, 0, prefs.GetPreferences(id).SelectedCharacter.WithName("iLya_246")).Wait();
            ticker.SetGamePreset("MoshpitSpaceBlock");
        });

        for (var round = 0; round < 4; round++)
        {
            await Server.WaitPost(() =>
            {
                ticker.ToggleReadyAll(true);
                ticker.StartRound();
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ticker.DisallowLateJoin, Is.False);
                Assert.That(Match.Members, Has.Count.EqualTo(2));
                Assert.That(Match.Red.Members, Is.EqualTo(1));
                Assert.That(Match.Blue.Members, Is.EqualTo(1));
                Assert.That(Match.Deadline, Is.Null);
                Assert.That(Match.Result, Is.Null);
                var distance = Vector2.Distance(SComp<TransformComponent>(Match.Red.Grid).LocalPosition,
                    SComp<TransformComponent>(Match.Blue.Grid).LocalPosition);
                Assert.That(distance, Is.InRange(Match.MinSeparation, Match.MaxSeparation));
                foreach (var member in Match.Members.Values)
                {
                    var body = member.Body!.Value;
                    var home = Match.Base(member.Team);
                    Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(home.Grid));
                    Assert.That(SComp<PhysicsComponent>(home.Grid).BodyType, Is.EqualTo(BodyType.Static));
                    Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<BarotraumaComponent>(body), Is.False);
                    Assert.That(SComp<TemperatureDamageComponent>(body).ColdDamageThreshold, Is.Zero);
                    Assert.That(Hit(home.Hub, body, 2400), Is.False);
                }
                Assert.That(SComp<MetaDataComponent>(Local.Body!.Value).EntityName, Is.EqualTo("iLya_246"));
            });
            await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<SpaceBlockPlayerComponent>(Client.AttachedEntity), Is.True));

            switch (round)
            {
                case 0:
                    // A wipe while the hub stands is recoverable. The old body stays behind.
                    var previous = Pair.Player!.AttachedEntity!.Value;
                    await Server.WaitPost(() =>
                    {
                        Match.RespawnDelay = TimeSpan.FromSeconds(1);
                        Server.System<MobStateSystem>().ChangeMobState(previous, MobState.Dead);
                    });
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Local.Body, Is.Null);
                        Assert.That(Local.RespawnAt, Is.Not.Null);
                        Assert.That(SComp<SpaceBlockPlayerComponent>(Pair.Player!.AttachedEntity!.Value).Watching, Is.True);
                    });
                    await Pair.RunTicksSync(65);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SEntMan.EntityExists(previous), Is.True);
                        Assert.That(Local.Body, Is.Not.Null.And.Not.EqualTo(previous));
                        Assert.That(Local.Body, Is.EqualTo(Pair.Player!.AttachedEntity));
                        Assert.That(SEntMan.HasComponent<RespiratorComponent>(Local.Body), Is.False);
                        SEntMan.DeleteEntity(Local.Body!.Value);
                    });
                    await Pair.RunTicksSync(4);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Local.RespawnAt, Is.Not.Null);
                        var hub = Match.Base(Local.Team).Hub;
                        Assert.That(Hit(hub, Enemy.Body!.Value, 2399), Is.True);
                        Assert.That(SEntMan.IsQueuedForDeletion(hub), Is.False);
                        Assert.That(Hit(hub, Enemy.Body.Value, 1), Is.True);
                    });
                    break;
                case 1:
                    await Server.WaitPost(() =>
                    {
                        Match.LastStand = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    break;
                case 2:
                    await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Blue.Hub));
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(ticker.DisallowLateJoin, Is.True);
                        Assert.That(Match.Deadline, Is.Not.Null);
                        // Both changes are visible to the same rules tick. Sudden death wins the tie.
                        Match.Deadline = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Match.Deadline, Is.Null);
                        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                        SEntMan.DeleteEntity(Match.Members.Values.Single(m => m.Team == SpaceBlockTeam.Blue).Body!.Value);
                    });
                    break;
                case 3:
                    await Server.WaitPost(() =>
                    {
                        SEntMan.DeleteEntity(Match.Red.Hub);
                        SEntMan.DeleteEntity(Match.Blue.Hub);
                        SEntMan.DeleteEntity(Local.Body!.Value);
                        SEntMan.DeleteEntity(Enemy.Body!.Value);
                    });
                    break;
            }

            await Pair.RunTicksSync(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
                Assert.That(Match.Result, Is.EqualTo(round switch
                {
                    0 => Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Red : SpaceBlockResult.Blue,
                    1 => SpaceBlockResult.Blue,
                    2 => SpaceBlockResult.Red,
                    _ => SpaceBlockResult.Draw,
                }));
            });
            await Pair.RunTicksSync(90);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(SEntMan.Count<SpaceBlockRuleComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<SpaceBlockPlayerComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<SpaceBlockHubComponent>(), Is.Zero);
            });
        }
    }
}
