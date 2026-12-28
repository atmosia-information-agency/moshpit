#nullable enable
using System.Linq;
using Content.Client.Guidebook.Controls;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Ghost;
using Content.Server.GameTicking;
using Content.Shared.Ghost.Components;
using Robust.Client.UserInterface;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task ObserverRecoversAfterTargetDeletion()
    {
        var ticker = Server.System<ServerGameTicker>();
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
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var camera = player.AttachedEntity!.Value;
            var target = Match.Members[other.UserId].Body!.Value;
            Assert.That(SComp<TransformComponent>(camera).ParentUid, Is.EqualTo(target));
            Assert.That(SComp<SpaceBlockStatusComponent>(camera).Music, Is.EqualTo(Schedule.Current));
            SEntMan.DeleteEntity(target);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var camera = player.AttachedEntity!.Value;
            Assert.That(SEntMan.HasComponent<SpectatorCameraComponent>(camera), Is.True);
            Assert.That(SComp<TransformComponent>(camera).ParentUid, Is.EqualTo(Match.Red.Grid));
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(player, out _), Is.False);
            Match.Members[other.UserId].RespawnAt = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var camera = player.AttachedEntity!.Value;
            Assert.That(SComp<TransformComponent>(camera).ParentUid, Is.EqualTo(Match.Members[other.UserId].Body));
            Assert.That(SEntMan.Count<SpectatorCameraComponent>(), Is.EqualTo(1));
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
        var camera = player.AttachedEntity!.Value;
        await Server.WaitAssertion(() => Assert.That(SComp<SpaceBlockPlayerComponent>(camera).Watching, Is.True));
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
        await Server.WaitPost(() => ticker.Respawn(player));
        await Pair.RunTicksSync(5);
        await Server.WaitPost(() => ticker.MakeJoinGame(player, EntityUid.Invalid));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Not.Null);
            Assert.That(player.AttachedEntity, Is.EqualTo(Local.Body));
            Assert.That(Spectators.Cameras.ContainsKey(player.UserId), Is.False);
            Assert.That(SEntMan.EntityExists(camera), Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            var body = Client.AttachedEntity!.Value;
            Assert.That(CComp<SpaceBlockPlayerComponent>(body).Watching, Is.False);
            Assert.That(CComp<TransformComponent>(body).MapID, Is.Not.EqualTo(MapId.Nullspace));
            Client.System<SpaceBlockHudSystem>().FrameUpdate(0);
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.WindowRoot.Children.OfType<GuidebookWindow>().Single().Selected?.ToString(), Is.EqualTo("SpaceBlock"));
        });
    }
}
