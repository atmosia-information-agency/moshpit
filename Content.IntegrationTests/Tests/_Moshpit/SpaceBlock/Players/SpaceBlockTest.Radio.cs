#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Helpers;
using Content.Moshpit.Shared.Radio;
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
        var implants = SComp<ImplantedComponent>(body).ImplantContainer;
        var radio = implants.ContainedEntities.Single(uid => SEntMan.HasComponent<RadioImplantComponent>(uid));
        Assert.That(Prototype(radio), Is.EqualTo(Match.Base(team).RadioImplant?.Id));
        Assert.That(Server.System<SharedContainerSystem>().Remove(radio, implants), Is.False);
        Assert.That(SEntMan.HasComponent<IntrinsicRadioReceiverComponent>(body), Is.True);
        Assert.That(SEntMan.HasComponent<TelecomExemptComponent>(body), Is.True);
        var channels = SComp<RadioImplantComponent>(radio).RadioChannels;
        Assert.That(SComp<ActiveRadioComponent>(body).Channels, Is.EquivalentTo(channels));
        Assert.That(SComp<IntrinsicRadioTransmitterComponent>(body).Channels, Is.EquivalentTo(channels));
    }

    [Test]
    public async Task TeamRadioImplantsWorkWithoutTelecomms()
    {
        var ticker = Server.System<ServerGameTicker>();
        string localChannel = default!;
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
            foreach (var server in SEntMan.AllEntities<TelecomServerComponent>().ToArray())
                SEntMan.DeleteEntity(server.Owner);
            var chat = Server.System<ChatSystem>();
            var listener = Server.System<RadioListenerSystem>();
            foreach (var member in Match.Members.Values)
            {
                var body = member.Body!.Value;
                SEntMan.EnsureComponent<TestListenerComponent>(body);
                CheckTeamRadio(body, member.Team);
            }

            localChannel = SComp<PrimaryRadioComponent>(Local.Body!.Value).Channel.Id;

            // Give one scout a different default channel and a second route to Common.
            var scout = Match.Members.Values.First(m => m.Team == SpaceBlockTeam.Red && m != Local).Body!.Value;
            var other = SProtoMan.EnumeratePrototypes<RadioChannelPrototype>().First(channel =>
                Match.Members.Values.All(m => !SComp<ActiveRadioComponent>(m.Body!.Value).Channels.Contains(channel.ID)));
            var position = SComp<TransformComponent>(scout).Coordinates;
            var headset = SSpawnAtPosition(null, position);
            SEntMan.AddComponent<HeadsetComponent>(headset);
            var holder = SEntMan.AddComponent<EncryptionKeyHolderComponent>(headset);
            var key = SSpawnAtPosition(null, position);
            var encryption = SEntMan.AddComponent<EncryptionKeyComponent>(key);
            encryption.Channels = [SharedChatSystem.CommonChannel, other.ID];
            encryption.DefaultChannel = other.ID;
            Assert.That(Server.System<SharedContainerSystem>().Insert(key, holder.KeyContainer), Is.True);
            var inventory = Server.System<InventorySystem>();
            if (inventory.TryGetSlotEntity(scout, "ears", out var worn))
                SEntMan.DeleteEntity(worn.Value);
            Assert.That(inventory.TryEquip(scout, headset, "ears", force: true), Is.True);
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
                    var received = listener.GetEvents(member.Body!.Value, e => e.MessageSource == sender);
                    if (member.Team == team)
                    {
                        var primary = SComp<PrimaryRadioComponent>(member.Body.Value).Channel;
                        Assert.That(received.Single().Channel.ID, Is.EqualTo(primary.Id));
                    }
                    else
                    {
                        Assert.That(received, Is.Empty);
                    }
                    listener.Clear(member.Body.Value);
                }
                chat.TrySendInGameICMessage(sender, "; Common check", InGameICChatType.Speak, hideChat: false);
                foreach (var member in Match.Members.Values)
                {
                    var received = listener.GetEvents(member.Body!.Value, e => e.MessageSource == sender);
                    Assert.That(received.Single().Channel.ID, Is.EqualTo(SharedChatSystem.CommonChannel.Id));
                }
            }

            Assert.That(listener.Count(headset), Is.Zero, "The headset must not duplicate Common.");
            Server.System<RadioSystem>().SendRadioMessage(scout, "Headset check", other, scout);
            Assert.That(listener.GetEvents(headset).Single().Channel.ID, Is.EqualTo(other.ID));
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
            var chat = Client.System<Content.Client.Chat.ChatSystem>();
            Assert.That(chat.TryProcessRadioMessage(player, ":h Radio check", out _, out var channel), Is.True);
            Assert.That(channel?.ID, Is.EqualTo(localChannel));
            Assert.That(chat.TryProcessRadioMessage(player, "; Common check", out _, out channel), Is.True);
            Assert.That(channel?.ID, Is.EqualTo(SharedChatSystem.CommonChannel.Id));
        });
    }
}
