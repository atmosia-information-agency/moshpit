#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.Spectating;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpectatorCameraTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [Test]
    public async Task WatchAndRetargetOutsideSpaceBlock()
    {
        var ticker = Server.System<ServerGameTicker>();
        var cameras = Server.System<SpectatorCameraSystem>();
        var minds = Server.System<MindSystem>();
        var ghosts = Server.System<GhostSystem>();
        var player = Pair.Player!;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitButtonRace");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        var body = player.AttachedEntity!.Value;
        EntityUid camera = default;
        await Server.WaitAssertion(() =>
        {
            var mind = minds.GetOrCreateMind(player.UserId);
            mind.Comp.PreventGhosting = false;
            camera = cameras.Watch(mind, new EntityCoordinates(body, Vector2.Zero), "MoshpitSpectatorCamera");
            Assert.That(player.AttachedEntity, Is.EqualTo(camera));
            Assert.That(ghosts.CanGhostWarp(player, out _), Is.False);
            Assert.That(ghosts.OnGhostAttempt(mind.Owner, false), Is.False);
            Assert.That(mind.Comp.PreventGhosting, Is.False);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var mind = minds.GetOrCreateMind(player.UserId);
            var point = SComp<TransformComponent>(body).Coordinates;
            Assert.That(cameras.Watch(mind, point, "MoshpitSpectatorCamera"), Is.EqualTo(camera));
            var moved = new EntityCoordinates(point.EntityId, point.Position + Vector2.UnitX);
            Assert.That(cameras.Watch(mind, moved, "MoshpitSpectatorCamera"), Is.EqualTo(camera));
            Assert.That(SComp<TransformComponent>(camera).Coordinates, Is.EqualTo(moved));
            minds.TransferTo(mind.Owner, body);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
            Assert.That(SEntMan.EntityExists(camera), Is.False);
        });
    }
}
