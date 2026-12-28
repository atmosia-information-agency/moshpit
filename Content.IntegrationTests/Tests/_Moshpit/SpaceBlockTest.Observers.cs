#nullable enable
using System.Linq;
using Content.Client.Actions;
using Content.Client.Gameplay;
using Content.Client.Guidebook.Controls;
using Content.Client.UserInterface.Systems.Viewport;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Ghost.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Station.Components;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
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
            Assert.That(SEntMan.HasComponent<SpectatorCameraComponent>(view), Is.EqualTo(!hubLost));
            Assert.That(SEntMan.HasComponent<GhostComponent>(view), Is.EqualTo(hubLost));
            Assert.That(Local.RespawnAt.HasValue, Is.EqualTo(!hubLost));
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
            Assert.That(SEntMan.Count<SpectatorCameraComponent>(), Is.Zero);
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

    private async Task RespawnAndJoin(bool lobby = true)
    {
        var player = Pair.Player!;
        var console = Server.ResolveDependency<IServerConsoleHost>();
        await Server.WaitPost(() =>
        {
            if (!lobby)
                Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, false);
            console.ExecuteCommand(player, "respawn");
        });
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
            Assert.That(ui.WindowRoot.Children.OfType<GuidebookWindow>().Single().Selected?.ToString(), Is.EqualTo("SpaceBlock"));
        });
    }
}
