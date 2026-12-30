#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Helpers;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Chat;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private sealed class RadioListenerSystem : TestListenerSystem<RadioReceiveEvent>;

    private void CheckTeamRadio(EntityUid body, SpaceBlockTeam team)
    {
        Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(body, "ears", out _), Is.False);
        var implants = SComp<ImplantedComponent>(body).ImplantContainer;
        var radio = implants.ContainedEntities.Single(uid => SEntMan.HasComponent<RadioImplantComponent>(uid));
        Assert.That(Server.System<SharedContainerSystem>().Remove(radio, implants), Is.False);
        Assert.That(SEntMan.HasComponent<IntrinsicRadioReceiverComponent>(body), Is.True);
        Assert.That(SEntMan.HasComponent<TelecomExemptComponent>(body), Is.True);
        var channels = new[] { team == SpaceBlockTeam.Red ? "SpaceBlockRedTeam" : "SpaceBlockBlueTeam", "Common" };
        Assert.That(SComp<ActiveRadioComponent>(body).Channels.Select(c => c.Id), Is.EquivalentTo(channels));
        Assert.That(SComp<IntrinsicRadioTransmitterComponent>(body).Channels.Select(c => c.Id), Is.EquivalentTo(channels));
    }

    [Test]
    public async Task TeamRadioImplantsWorkWithoutTelecomms()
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
            var listener = Server.System<RadioListenerSystem>();
            foreach (var member in Match.Members.Values)
            {
                var body = member.Body!.Value;
                SEntMan.EnsureComponent<TestListenerComponent>(body);
                CheckTeamRadio(body, member.Team);
            }

            // Give one scout a different default channel and a second route to Common.
            var scout = Match.Members.Values.First(m => m.Team == SpaceBlockTeam.Red && m != Local).Body!.Value;
            var headset = SSpawnAtPosition("ClothingHeadsetCargo", SComp<TransformComponent>(scout).Coordinates);
            Assert.That(Server.System<InventorySystem>().TryEquip(scout, headset, "ears"), Is.True);
            SEntMan.EnsureComponent<TestListenerComponent>(headset);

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
                    var received = listener.Count(member.Body!.Value, e => e.MessageSource == sender);
                    Assert.That(received, Is.EqualTo(member.Team == team ? 1 : 0));
                    listener.Clear(member.Body.Value);
                }
                chat.TrySendInGameICMessage(sender, "; Common check", InGameICChatType.Speak, hideChat: false);
                foreach (var member in Match.Members.Values)
                {
                    var received = listener.GetEvents(member.Body!.Value, e => e.MessageSource == sender);
                    Assert.That(received.Single().Channel.ID, Is.EqualTo("Common"));
                }
            }

            Assert.That(listener.Count(headset), Is.Zero, "The headset must not duplicate Common.");
            Server.System<RadioSystem>().SendRadioMessage(scout, "Supply check", "Supply", scout);
            Assert.That(listener.GetEvents(headset).Single().Channel.ID, Is.EqualTo("Supply"));
        });

        var oldBody = Pair.Player!.AttachedEntity!.Value;
        await Pair.WaitClientCommand("suicide");
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Local.Body, Is.Not.EqualTo(oldBody));
            CheckTeamRadio(oldBody, Local.Team);
            CheckTeamRadio(Local.Body!.Value, Local.Team);
        });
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
