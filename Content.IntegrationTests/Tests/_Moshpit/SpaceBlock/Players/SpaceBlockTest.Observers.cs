#nullable enable
using System.Linq;
using Content.Client.Actions;
using Content.Client.Gameplay;
using Content.Client.GameTicking;
using Content.Client.Guidebook.Controls;
using Content.Client.UserInterface.Systems.Viewport;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Moshpit.Shared.Spectating;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Ghost.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Station.Components;
using Content.Shared.Verbs;
using Content.Shared.Warps;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task GhostAndSuccumbGiveUpLife(bool succumb, bool hubLost)
    {
        var ticker = Server.System<ServerGameTicker>();
        var mobs = Server.System<MobStateSystem>();
        var player = Pair.Player!;
        await Server.AddDummySessions(3);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        var body = player.AttachedEntity!.Value;
        await Server.WaitAssertion(() =>
        {
            if (hubLost)
                SEntMan.DeleteEntity(Match.Base(Local.Team).Hub);
            if (!succumb)
                return;

            Hit(body, body, 120);
            Assert.That(mobs.IsCritical(body), Is.True);
            var actions = Server.System<SharedActionsSystem>();
            var action = actions.GetActions(body).Single(a => Prototype(a.Owner) == "ActionCritSuccumb");
            actions.ClearCooldown(action.Owner);
        });
        await RunTicksSync(10);
        if (succumb)
        {
            await Client.WaitPost(() =>
            {
                var actions = Client.System<ActionsSystem>();
                var action = actions.GetClientActions().Single(a =>
                    CComp<MetaDataComponent>(a.Owner).EntityPrototype?.ID == "ActionCritSuccumb");
                actions.TriggerAction(action);
            });
        }
        else
            await Pair.WaitClientCommand("ghost");

        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(mobs.IsDead(body), Is.True);
            Assert.That(Local.Body, Is.Null);
            var view = player.AttachedEntity!.Value;
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(view), Is.True);
            Assert.That(SComp<GhostComponent>(view).CanReturnToBody, Is.False);
            var teammate = Match.Members.Values.Single(member => member.Team == Local.Team && member.Body != null);
            Assert.That(SComp<FollowerComponent>(view).Following, Is.EqualTo(teammate.Body));
            Assert.That(Local.RespawnAt.HasValue, Is.EqualTo(!hubLost));
        });
    }

    [Test]
    public async Task LockedGhostChoosesLivingTeammatesOnly()
    {
        var ticker = Server.System<ServerGameTicker>();
        var ghosts = Client.System<Content.Client.Ghost.GhostSystem>();
        var player = Pair.Player!;
        await Server.AddDummySessions(5);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Match.RespawnDelay = TimeSpan.FromMinutes(1);
            SEntMan.DeleteEntity(Local.Body!.Value);
        });
        await RunUntilSynced();
        var ghost = player.AttachedEntity!.Value;
        EntityUid first = default, second = default;
        NetEntity enemy = default, location = default;
        await Server.WaitAssertion(() =>
        {
            var teammates = Match.Members.Values.Where(m => m.Team == Local.Team && m.Body != null).ToArray();
            first = teammates[0].Body!.Value;
            second = teammates[1].Body!.Value;
            var opponent = Match.Members.Values.First(m => m.Team != Local.Team);
            var body = opponent.Body!.Value;
            enemy = SEntMan.GetNetEntity(body);
            var point = Match.Base(opponent.Team).Hub;
            SEntMan.EnsureComponent<WarpPointComponent>(point);
            location = SEntMan.GetNetEntity(point);
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(first));
            var verbs = Server.System<SharedVerbSystem>();
            var follow = Loc.GetString("verb-follow-text");
            Assert.That(verbs.GetLocalVerbs(second, ghost, typeof(AlternativeVerb)).Any(v => v.Text == follow), Is.True);
            Assert.That(verbs.GetLocalVerbs(body, ghost, typeof(AlternativeVerb)).Any(v => v.Text == follow), Is.False);
            Server.System<FollowerSystem>().StartFollowingEntity(ghost, body);
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(first));
        });

        var firstNet = SEntMan.GetNetEntity(first);
        var secondNet = SEntMan.GetNetEntity(second);
        GhostWarpsResponseEvent? menu = null;
        void Capture(GhostWarpsResponseEvent response) => menu = response;
        await Client.WaitPost(() =>
        {
            ghosts.GhostWarpsResponse += Capture;
            ghosts.RequestWarps();
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            ghosts.GhostWarpsResponse -= Capture;
            Assert.That(menu!.Warps.Select(w => w.Entity), Is.EquivalentTo(new[] { firstNet, secondNet }));
            var view = Client.AttachedEntity!.Value;
            var followers = Client.System<FollowerSystem>();
            Assert.That(followers.CanFollow(view, CEntMan.GetEntity(secondNet)), Is.True);
            Assert.That(followers.CanFollow(view, CComp<TransformComponent>(view).GridUid!.Value), Is.False);
            var net = Client.ResolveDependency<IEntityNetworkManager>();
            net.SendSystemNetworkMessage(new GhostWarpToTargetRequestEvent(secondNet));
            net.SendSystemNetworkMessage(new GhostWarpToTargetRequestEvent(location));
            net.SendSystemNetworkMessage(new GhostWarpToTargetRequestEvent(enemy));
            net.SendSystemNetworkMessage(new GhostChatWarpRequest(enemy));
            net.SendSystemNetworkMessage(new GhostnadoRequestEvent(warp: true));
            net.SendSystemNetworkMessage(new WarpToRandomFollowedRequestEvent(warp: true));
        });
        await RunTicksSync(5);
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var view = Client.AttachedEntity!.Value;
            Assert.That(CComp<InputMoverComponent>(view).CanMove, Is.False);
            Assert.That(CComp<TransformComponent>(view).ParentUid, Is.EqualTo(CEntMan.GetEntity(secondNet)));
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TransformComponent>(ghost).ParentUid, Is.EqualTo(second));
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(second));
            Server.ResolveDependency<IServerConsoleHost>().ExecuteCommand(player, "aghost");
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var admin = player.AttachedEntity!.Value;
            Assert.That(SComp<GhostComponent>(admin).CanGhostInteract, Is.True);
            Assert.That(SComp<InputMoverComponent>(admin).CanMove, Is.True);
            var opponent = SEntMan.GetEntity(enemy);
            Server.System<FollowerSystem>().StartFollowingEntity(admin, opponent);
            Assert.That(SComp<FollowerComponent>(admin).Following, Is.EqualTo(opponent));
            var console = Server.ResolveDependency<IServerConsoleHost>();
            console.ExecuteCommand(player, "ghost");
            Assert.That(player.AttachedEntity, Is.EqualTo(admin));
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(second));
            console.ExecuteCommand(player, "aghost");
            Assert.That(player.AttachedEntity, Is.EqualTo(ghost));
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(second));
            SEntMan.DeleteEntity(second);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(first));
            Server.System<MobStateSystem>().ChangeMobState(first, MobState.Critical);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<FollowerComponent>(ghost), Is.False);
            var home = Match.Base(Local.Team);
            Assert.That(SComp<TransformComponent>(ghost).Coordinates, Is.EqualTo(new EntityCoordinates(home.Grid, home.HubPosition)));
            Server.System<MobStateSystem>().ChangeMobState(first, MobState.Alive);
        });
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(first));
            Local.RespawnAt = TimeSpan.Zero;
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(ghost), Is.False);
            Assert.That(player.AttachedEntity, Is.EqualTo(Local.Body).And.Not.Null);
        });
    }

    [Test]
    public async Task AutomaticAndAdminGhostingPreserveLife()
    {
        var ticker = Server.System<ServerGameTicker>();
        var player = Pair.Player!;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            var mind = Server.System<MindSystem>().GetMind(player.UserId)!.Value;
            var ghosts = Server.System<GhostSystem>();
            Assert.That(ghosts.OnGhostAttempt(mind, true), Is.False);
            Assert.That(player.AttachedEntity, Is.EqualTo(body));

            var console = Server.ResolveDependency<IServerConsoleHost>();
            console.ExecuteCommand(player, "aghost");
            var visit = player.AttachedEntity!.Value;
            Assert.That(SComp<GhostComponent>(visit).CanGhostInteract, Is.True);
            console.ExecuteCommand(player, "ghost");
            Assert.That(player.AttachedEntity, Is.EqualTo(visit));
            console.ExecuteCommand(player, "aghost");
            Assert.That(player.AttachedEntity, Is.EqualTo(body));

            Assert.That(ghosts.OnGhostAttempt(mind, false, viaCommand: true, forced: true), Is.True);
            Assert.That(SEntMan.HasComponent<GhostComponent>(player.AttachedEntity), Is.True);
            Assert.That(Server.System<MobStateSystem>().IsAlive(body), Is.True);
        });
    }

    [Test]
    public async Task ObserverCanFlyAndWarpToEitherTeam()
    {
        var ticker = Server.System<ServerGameTicker>();
        var player = Pair.Player!;
        var teams = await Server.AddDummySessions(2);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            foreach (var session in teams)
                ticker.ToggleReady(session, true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        await Server.WaitPost(() => Server.ResolveDependency<IServerConsoleHost>().ExecuteCommand(player, "observe"));
        var ghost = player.AttachedEntity!.Value;
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(player, out var view), Is.True);
            Assert.That(view, Is.EqualTo(ghost));
            Assert.That(SComp<GhostComponent>(ghost).CanGhostInteract, Is.False);
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.Null);
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Music, Is.EqualTo(Schedule.Current));
            Assert.That(SComp<TransformComponent>(ghost).ParentUid, Is.AnyOf(Match.Red.Grid, Match.Blue.Grid));
            Assert.That(Match.Members.ContainsKey(player.UserId), Is.False);
            ticker.MakeJoinGame(player, EntityUid.Invalid);
            Assert.That(player.AttachedEntity, Is.EqualTo(ghost));
            Assert.That(Match.Members.ContainsKey(player.UserId), Is.False);
        });

        foreach (var session in teams)
        {
            var target = session.AttachedEntity!.Value;
            var net = SEntMan.GetNetEntity(target);
            await Client.WaitPost(() => Client.ResolveDependency<IEntityNetworkManager>()
                .SendSystemNetworkMessage(new GhostWarpToTargetRequestEvent(net)));
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() => Assert.That(SComp<TransformComponent>(ghost).ParentUid, Is.EqualTo(target)));
        }

        var transform = Server.System<SharedTransformSystem>();
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Down);
        await Pair.RunTicksSync(15);
        await MovementKey(EngineKeyFunctions.MoveRight, BoundKeyState.Up);
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var target = teams[1].AttachedEntity!.Value;
            Assert.That(transform.GetMapCoordinates(ghost).InRange(transform.GetMapCoordinates(target), 1f), Is.False);
            foreach (var session in teams)
                SEntMan.DeleteEntity(session.AttachedEntity!.Value);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(ghost));
            foreach (var member in Match.Members.Values)
                member.RespawnAt = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(ghost));
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
            SEntMan.DeleteEntity(Match.Red.Hub);
        });
        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var status = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.RedLost, Is.True);
            Assert.That(status.Deadline, Is.Not.Null);
        });
    }

    private void AdminRespawn(bool lobby)
    {
        var previous = Server.CfgMan.GetCVar(CCVars.GameLobbyEnabled);
        try
        {
            Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, lobby);
            Server.ResolveDependency<IServerConsoleHost>().ExecuteCommand(Pair.Player!, "respawn");
        }
        finally
        {
            Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, previous);
        }
    }

    private async Task RespawnAndJoin(bool lobby = true)
    {
        var player = Pair.Player!;
        var console = Server.ResolveDependency<IServerConsoleHost>();
        await Server.WaitPost(() => AdminRespawn(lobby));
        if (lobby)
        {
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() =>
            {
                Assert.That(player.AttachedEntity, Is.Null);
                Assert.That(Match.Members.ContainsKey(player.UserId), Is.False);
                Assert.That(Server.System<MindSystem>().GetMind(player.UserId), Is.Null);
                Assert.That(Match.Red.Members + Match.Blue.Members, Is.EqualTo(1));
                var station = SEntMan.AllEntities<StationJobsComponent>().Single().Owner;
                console.ExecuteCommand(player, $"joingame Passenger {SEntMan.GetNetEntity(station)}");
            });
        }
        await Pair.RunTicksSync(10);
        NetEntity spawned = default;
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.EqualTo(PlayerGameStatus.JoinedGame));
            Assert.That(player.AttachedEntity, Is.Not.Null);
            Assert.That(player.AttachedEntity, Is.EqualTo(Local.Body));
            spawned = SEntMan.GetNetEntity(Local.Body!.Value);
            var minds = Server.System<MindSystem>();
            Assert.That(minds.TryGetMind(player.UserId, out _, out var mind), Is.True);
            Assert.That(mind!.OwnedEntity, Is.EqualTo(Local.Body));
        });
        await Client.WaitAssertion(() =>
        {
            var state = Client.ResolveDependency<IStateManager>().CurrentState;
            Assert.That(state, Is.InstanceOf<GameplayState>());
            var body = Client.AttachedEntity!.Value;
            Assert.That(CEntMan.GetNetEntity(body), Is.EqualTo(spawned));
            Assert.That(CComp<SpaceBlockPlayerComponent>(body).Watching, Is.False);
            var eyes = Client.ResolveDependency<IEyeManager>();
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            ui.GetUIController<ViewportUIController>().FrameUpdate(new FrameEventArgs(0));
            var viewport = ((GameplayState) state).Viewport.Viewport;
            Assert.That(eyes.MainViewport, Is.SameAs(viewport));
            Assert.That(viewport.Eye, Is.SameAs(CComp<EyeComponent>(body).Eye));
            Assert.That(eyes.CurrentEye.Position.MapId, Is.Not.EqualTo(MapId.Nullspace));
            Assert.That(eyes.CurrentEye.Position.MapId, Is.EqualTo(CComp<TransformComponent>(body).MapID));
        });
    }

    [TestCase(false, true)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(true, false)]
    public async Task SpawnAfterMemberRespawn(bool waiting, bool lobby)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        var oldBody = Pair.Player!.AttachedEntity!.Value;
        if (waiting)
        {
            await Server.WaitPost(() => SEntMan.DeleteEntity(oldBody));
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() => Assert.That(Local.RespawnAt, Is.Not.Null));
        }
        await RespawnAndJoin(lobby);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Local.Body, Is.Not.EqualTo(oldBody));
            Assert.That(Local.RespawnAt, Is.Null);
            Assert.That(Match.Red.Members, Is.EqualTo(1));
            Assert.That(Match.Blue.Members, Is.EqualTo(1));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task EraseRemovesMemberWithoutTeamRespawn(bool disconnected, bool waiting)
    {
        var ticker = Server.System<ServerGameTicker>();
        var target = await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        var id = target.UserId;
        if (waiting)
        {
            await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Members[id].Body!.Value));
            await RunTicksSync(5);
            await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(target.AttachedEntity), Is.True));
        }
        if (disconnected)
            await Server.RemoveDummySession(target);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members[id].ReconnectUntil.HasValue, Is.EqualTo(disconnected));
            Match.RespawnDelay = TimeSpan.Zero;
            Server.System<AdminSystem>().Erase(id);
        });
        await RunTicksSync(5);
        if (disconnected)
        {
            target = await Server.AddDummySession(target.Name);
            await RunUntilSynced();
        }
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(target.UserId, Is.EqualTo(id));
            Assert.That(Match.Members.ContainsKey(id), Is.False);
            Assert.That(Match.Red.Members + Match.Blue.Members, Is.EqualTo(1));
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
            if (!disconnected)
            {
                Assert.That(Server.System<GhostSystem>().CanGhostWarp(target, out var ghost), Is.True);
                Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Watching, Is.True);
                Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.Null);
                Assert.That(SComp<SpaceBlockStatusComponent>(ghost).RespawnAt, Is.Null);
                return;
            }

            Assert.That(ticker.PlayerGameStatuses[id], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
            Assert.That(target.AttachedEntity, Is.Null);
            Assert.That(Server.System<MindSystem>().GetMind(id), Is.Null);
            ticker.MakeJoinGame(target, EntityUid.Invalid);
            Assert.That(ticker.PlayerGameStatuses[id], Is.EqualTo(PlayerGameStatus.JoinedGame));
            Assert.That(target.AttachedEntity, Is.EqualTo(Enemy.Body).And.Not.Null);
            Assert.That(Match.Red.Members, Is.EqualTo(1));
            Assert.That(Match.Blue.Members, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task RoundRegistrationSkipsTemporaryGuests()
    {
        var ticker = Server.System<ServerGameTicker>();
        var db = Server.ResolveDependency<IServerDbManager>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunUntilSynced();
        var assigned = await Server.AddDummySession();
        await RunUntilSynced();

        // The integration host always creates assigned guests. Use its sink channel for a guest with no player row.
        var temporary = new NetUserId(Guid.NewGuid());
        var guest = new Moq.Mock<ICommonSession>();
        guest.SetupGet(s => s.UserId).Returns(temporary);
        guest.SetupGet(s => s.AuthType).Returns(LoginType.Guest);
        guest.SetupGet(s => s.Channel).Returns(assigned.Channel);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RoundId, Is.Positive);
            ticker.PlayerJoinGame(guest.Object, silent: true);
            Assert.That(ticker.PlayerGameStatuses[temporary], Is.EqualTo(PlayerGameStatus.JoinedGame));
        });
        await RunTicksSync(5);
        var round = await db.GetRound(ticker.RoundId);
        var ids = round.Players.Select(p => p.UserId).ToArray();
        Assert.That(ids, Does.Contain(assigned.UserId.UserId));
        Assert.That(ids, Does.Not.Contain(temporary.UserId));
    }

    private async Task StartClosedMatch(bool waiting)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(10);
        await Server.WaitPost(() =>
        {
            Match.RespawnDelay = TimeSpan.FromMinutes(1);
            Match.LastStand = TimeSpan.FromMinutes(1);
            SEntMan.DeleteEntity(Match.Base(Enemy.Team).Hub);
            if (waiting)
                SEntMan.DeleteEntity(Local.Body!.Value);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.DisallowLateJoin, Is.True);
            Assert.That(Local.RespawnAt.HasValue, Is.EqualTo(waiting));
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(Pair.Player!.AttachedEntity), Is.EqualTo(waiting));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RespawnWithoutLobbyAfterHubLossJoinsAsObserver(bool waiting)
    {
        await StartClosedMatch(waiting);
        var player = Pair.Player!;
        await Server.WaitPost(() =>
        {
            if (waiting)
                Local.RespawnAt = TimeSpan.Zero;
            AdminRespawn(lobby: false);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members.ContainsKey(player.UserId), Is.False);
            Assert.That(Match.Red.Members + Match.Blue.Members, Is.EqualTo(1));
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(player, out var ghost), Is.True);
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.Null);
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            Assert.That(SEntMan.Count<SpectatorLockComponent>(), Is.Zero);
        });
    }

    [Test]
    public async Task OperatorAndRuleCanEachPreventLateJoining()
    {
        await StartClosedMatch(waiting: false);
        var ticker = Server.System<ServerGameTicker>();
        var previous = Server.CfgMan.GetCVar(CCVars.GameDisallowLateJoins);
        try
        {
            await Server.WaitAssertion(() =>
            {
                Server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, true);
                Server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, false);
                Assert.That(ticker.DisallowLateJoin, Is.True);

                Server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, true);
                var rule = ticker.GetActiveGameRules<SpaceBlockRuleComponent>().Single();
                Assert.That(ticker.EndGameRule(rule.Owner), Is.True);
                Assert.That(ticker.DisallowLateJoin, Is.True);
            });
            await RunTicksSync(5);
            await Client.WaitAssertion(() => Assert.That(Client.System<ClientGameTicker>().DisallowedLateJoin, Is.True));
            await Server.WaitAssertion(() =>
            {
                Server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, false);
                Assert.That(ticker.DisallowLateJoin, Is.False);
            });
            await RunTicksSync(5);
            await Client.WaitAssertion(() => Assert.That(Client.System<ClientGameTicker>().DisallowedLateJoin, Is.False));
        }
        finally
        {
            await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.GameDisallowLateJoins, previous));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task EndingRuleReleasesGhostAndClearsPlayerState(bool visiting)
    {
        await StartClosedMatch(waiting: true);
        var player = Pair.Player!;
        var lockedGhost = player.AttachedEntity!.Value;
        var observer = await Server.AddDummySession("spectator");
        await RunUntilSynced();
        var ticker = Server.System<ServerGameTicker>();
        var console = Server.ResolveDependency<IServerConsoleHost>();
        await Server.WaitPost(() => ticker.JoinAsObserver(observer));
        await RunTicksSync(5);
        var existingGhost = observer.AttachedEntity!.Value;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<SpaceBlockStatusComponent>(existingGhost), Is.True);
            if (visiting)
                console.ExecuteCommand(player, "aghost");
            var view = player.AttachedEntity;
            Assert.That(view != lockedGhost, Is.EqualTo(visiting));
            var rule = ticker.GetActiveGameRules<SpaceBlockRuleComponent>().Single();
            Assert.That(ticker.EndGameRule(rule.Owner), Is.True);
            if (visiting)
            {
                Assert.That(player.AttachedEntity, Is.EqualTo(view));
                console.ExecuteCommand(player, "aghost");
            }
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.DisallowLateJoin, Is.False);
            Assert.That(Local.RespawnAt, Is.Null);
            Assert.That(player.AttachedEntity, Is.EqualTo(lockedGhost));
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(lockedGhost), Is.False);
            Assert.That(SComp<InputMoverComponent>(lockedGhost).CanMove, Is.True);
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(player, out var ghost), Is.True);
            Assert.That(SComp<GhostComponent>(ghost).CanGhostInteract, Is.False);
            Assert.That(observer.AttachedEntity, Is.EqualTo(existingGhost));
            Assert.That(SEntMan.HasComponent<SpaceBlockPlayerComponent>(existingGhost), Is.False);
            Assert.That(SEntMan.HasComponent<SpaceBlockPlayerComponent>(ghost), Is.False);
            Assert.That(SEntMan.Count<SpaceBlockStatusComponent>(), Is.Zero);

            var survivor = Enemy.Body!.Value;
            var team = SComp<SpaceBlockPlayerComponent>(survivor);
            Assert.That(team.Team, Is.EqualTo(Enemy.Team));
            Assert.That(team.Access, Is.EqualTo(Match.Base(Enemy.Team).Access));
            Assert.That(team.Watching, Is.False);

            // The stock suicide path can ghost the survivor again, despite the retained team component.
            var session = SComp<ActorComponent>(survivor).PlayerSession;
            SEntMan.EventBus.RaiseLocalEvent(survivor, new SuicideGhostEvent(survivor));
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(session, out _), Is.True);
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<GhostComponent>(Client.AttachedEntity), Is.True);
            Assert.That(CEntMan.HasComponent<SpectatorLockComponent>(Client.AttachedEntity), Is.False);
            Assert.That(CComp<InputMoverComponent>(Client.AttachedEntity!.Value).CanMove, Is.True);
            Assert.That(CEntMan.HasComponent<SpaceBlockPlayerComponent>(Client.AttachedEntity), Is.False);
            Assert.That(CEntMan.HasComponent<SpaceBlockStatusComponent>(Client.AttachedEntity), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task SpawnAfterObserverRespawn(bool adminGhost)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(SpaceBlockClientCVars.GuideSeen, false));
        var ticker = Server.System<ServerGameTicker>();
        var console = Server.ResolveDependency<IServerConsoleHost>();
        var player = Pair.Player!;
        var other = await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReady(other, true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        await Server.WaitPost(() => ticker.JoinAsObserver(player));
        await Pair.RunTicksSync(10);
        var observer = player.AttachedEntity!.Value;
        await Server.WaitAssertion(() => Assert.That(SComp<SpaceBlockPlayerComponent>(observer).Watching, Is.True));
        await Client.WaitAssertion(() =>
        {
            Client.System<SpaceBlockHudSystem>().FrameUpdate(0);
            Assert.That(Client.CfgMan.GetCVar(SpaceBlockClientCVars.GuideSeen), Is.False);
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.WindowRoot.Children.OfType<GuidebookWindow>(), Is.Empty);
        });
        if (adminGhost)
        {
            await Server.WaitPost(() => console.ExecuteCommand(player, "aghost"));
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() =>
                Assert.That(SComp<GhostComponent>(player.AttachedEntity!.Value).CanGhostInteract, Is.True));
        }
        await RespawnAndJoin();
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(observer), Is.False));
        await Client.WaitAssertion(() =>
        {
            Client.System<SpaceBlockHudSystem>().FrameUpdate(0);
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var guide = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value).Guide;
            var windows = ui.WindowRoot.Children.OfType<GuidebookWindow>();
            if (guide == null)
                Assert.That(windows, Is.Empty);
            else
                Assert.That(windows.Single().Selected, Is.EqualTo(guide));
        });
    }
}
