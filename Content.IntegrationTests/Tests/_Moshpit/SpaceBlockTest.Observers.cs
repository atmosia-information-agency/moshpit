#nullable enable
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.Ghost.Components;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestCase(true)]
    [TestCase(false)]
    public async Task SpawnAfterObserverRespawn(bool adminGhost)
    {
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
            Assert.That(Match.Cameras.ContainsKey(player.UserId), Is.False);
            Assert.That(SEntMan.EntityExists(camera), Is.False);
        });
        await Client.WaitAssertion(() =>
        {
            var body = Client.AttachedEntity!.Value;
            Assert.That(CComp<SpaceBlockPlayerComponent>(body).Watching, Is.False);
            Assert.That(CComp<TransformComponent>(body).MapID, Is.Not.EqualTo(MapId.Nullspace));
        });
    }
}
