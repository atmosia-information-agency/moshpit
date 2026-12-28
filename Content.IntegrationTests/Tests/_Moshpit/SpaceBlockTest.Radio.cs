#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Helpers;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private sealed class HeadsetListenerSystem : TestListenerSystem<HeadsetRadioReceiveRelayEvent>;

    [Test]
    public async Task TeamHeadsetsWorkWithoutTelecomms()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.AddDummySessions(3);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Match.RespawnDelay = TimeSpan.FromSeconds(1);
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.AllEntities<TelecomServerComponent>(), Is.Empty);
            var chat = Server.System<ChatSystem>();
            var listener = Server.System<HeadsetListenerSystem>();
            foreach (var member in Match.Members.Values)
            {
                var body = member.Body!.Value;
                SEntMan.EnsureComponent<TestListenerComponent>(body);
                var headset = SComp<WearingHeadsetComponent>(body).Headset;
                var expected = member.Team == SpaceBlockTeam.Red ? "SpaceBlockRedTeam" : "SpaceBlockBlueTeam";
                Assert.That(SComp<ActiveRadioComponent>(headset).Channels.Select(c => c.Id), Is.EquivalentTo(new[] { expected, "Common" }));
            }

            foreach (var team in new[] { SpaceBlockTeam.Red, SpaceBlockTeam.Blue })
            {
                // Keep the connected client's camera at home to receive the scout's report.
                var sender = Match.Members.Values.First(m => m.Team == team && m != Local).Body!.Value;
                // Put the scout in vacuum on the opposite side of the arena from their teammate.
                var grid = team == SpaceBlockTeam.Red ? Match.Blue.Grid : Match.Red.Grid;
                var transform = Server.System<SharedTransformSystem>();
                transform.SetMapCoordinates(sender, transform.ToMapCoordinates(new EntityCoordinates(grid, 25f, 8f)));
                Assert.That(SComp<TransformComponent>(sender).GridUid, Is.Null);
                chat.TrySendInGameICMessage(sender, ":h Radio check", InGameICChatType.Speak, hideChat: false);
                foreach (var member in Match.Members.Values)
                {
                    var received = listener.Count(member.Body!.Value, e => e.RelayedEvent.MessageSource == sender);
                    Assert.That(received, Is.EqualTo(member.Team == team ? 1 : 0));
                    listener.Clear(member.Body.Value);
                }
                chat.TrySendInGameICMessage(sender, "; Common check", InGameICChatType.Speak, hideChat: false);
                foreach (var member in Match.Members.Values)
                {
                    var received = listener.GetEvents(member.Body!.Value, e => e.RelayedEvent.MessageSource == sender);
                    Assert.That(received.Single().RelayedEvent.Channel.ID, Is.EqualTo("Common"));
                }
            }
        });

        await Pair.WaitClientCommand("suicide");
        await RunSeconds(2);
        await Client.WaitAssertion(() =>
        {
            var player = Client.AttachedEntity!.Value;
            var team = CComp<SpaceBlockPlayerComponent>(player).Team;
            var chat = Client.System<Content.Client.Chat.ChatSystem>();
            Assert.That(chat.TryProcessRadioMessage(player, ":h Radio check", out _, out var channel), Is.True);
            Assert.That(channel?.ID, Is.EqualTo(team == SpaceBlockTeam.Red ? "SpaceBlockRedTeam" : "SpaceBlockBlueTeam"));
            Assert.That(chat.TryProcessRadioMessage(player, "; Common check", out _, out channel), Is.True);
            Assert.That(channel?.ID, Is.EqualTo("Common"));
        });
    }
}
