#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.Spectating;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpectatorSystemTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [Test]
    public async Task WatchAndRetargetOutsideSpaceBlock()
    {
        var ticker = Server.System<ServerGameTicker>();
        var spectators = Server.System<SpectatorSystem>();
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
        EntityUid ghost = default;
        await Server.WaitAssertion(() =>
        {
            var mind = minds.GetOrCreateMind(player.UserId);
            mind.Comp.PreventGhosting = false;
            ghost = spectators.Watch(mind, SComp<TransformComponent>(body).Coordinates, [body])!.Value;
            Assert.That(player.AttachedEntity, Is.EqualTo(ghost));
            Assert.That(SComp<GhostComponent>(ghost).CanReturnToBody, Is.False);
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(body));
            Assert.That(ghosts.OnGhostAttempt(mind.Owner, false), Is.False);
            Assert.That(mind.Comp.PreventGhosting, Is.False);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var mind = minds.GetOrCreateMind(player.UserId);
            var point = SComp<TransformComponent>(body).Coordinates;
            Assert.That(spectators.Watch(mind, point, []), Is.EqualTo(ghost));
            Assert.That(SEntMan.HasComponent<FollowerComponent>(ghost), Is.False);
            Assert.That(SComp<InputMoverComponent>(ghost).CanMove, Is.False);
            var moved = new EntityCoordinates(point.EntityId, point.Position + Vector2.UnitX);
            Assert.That(spectators.Watch(mind, moved, []), Is.EqualTo(ghost));
            Assert.That(SComp<TransformComponent>(ghost).Coordinates, Is.EqualTo(moved));
            Assert.That(spectators.Watch(mind, moved, [body]), Is.EqualTo(ghost));
            Assert.That(SComp<FollowerComponent>(ghost).Following, Is.EqualTo(body));
            spectators.Release(ghost);
            Assert.That(SEntMan.HasComponent<SpectatorLockComponent>(ghost), Is.False);
            Assert.That(SEntMan.HasComponent<FollowerComponent>(ghost), Is.False);
            Assert.That(SComp<InputMoverComponent>(ghost).CanMove, Is.True);
            spectators.Watch(mind, point, [body]);
            minds.TransferTo(mind.Owner, body);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.EqualTo(body));
            Assert.That(SEntMan.EntityExists(ghost), Is.False);
        });
    }
}
