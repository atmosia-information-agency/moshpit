#nullable enable
using System.Linq;
using Content.Client.Audio;
using Content.Client.Lobby;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class MoshpitAudioTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [Test]
    public async Task EnableMusicAfterJoiningMuted()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var net = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() =>
        {
            cfg.SetCVar(CCVars.LobbyMusicEnabled, false);
            net.ClientDisconnect("Testing music preferences");
        });
        await RunTicksSync(20);
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, "MutedJoin"));
        await RunTicksSync(20);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.ResolveDependency<IStateManager>().CurrentState, Is.TypeOf<LobbyState>());
            var audio = Client.System<ContentAudioSystem>();
            string? title = null;
            void Changed(LobbySoundtrackChangedEvent ev) => title = ev.SoundtrackFilename;
            audio.LobbySoundtrackChanged += Changed;
            Assert.That(title, Is.Null);
            cfg.SetCVar(CCVars.LobbyMusicEnabled, true);
            audio.LobbySoundtrackChanged -= Changed;
            Assert.That(title, Is.Not.Null.And.Not.Empty);
            Assert.That(CEntMan.AllEntities<AudioComponent>().Count(e => e.Comp.FileName == title), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task LobbyPlayback()
    {
        var cfg = Client.ResolveDependency<IConfigurationManager>();
        var audio = Client.System<ContentAudioSystem>();
        string? title = null;
        void Changed(LobbySoundtrackChangedEvent ev) => title = ev.SoundtrackFilename;
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.ResolveDependency<IStateManager>().CurrentState, Is.TypeOf<LobbyState>());
            audio.LobbySoundtrackChanged += Changed;
            Assert.That(title, Is.Not.Null.And.Not.Empty);
            var stream = CEntMan.AllEntities<AudioComponent>().Single(e => e.Comp.FileName == title);
            var volume = cfg.GetCVar(CCVars.LobbyMusicVolume);
            var initial = stream.Comp.Params.Volume;
            cfg.SetCVar(CCVars.LobbyMusicVolume, volume / 2);
            cfg.SetCVar(CCVars.LobbyMusicVolume, volume);
            Assert.That(initial, Is.EqualTo(stream.Comp.Params.Volume).Within(0.01f));
            cfg.SetCVar(CCVars.LobbyMusicEnabled, false);
            Assert.That(title, Is.Null);
            cfg.SetCVar(CCVars.LobbyMusicEnabled, true);
            Assert.That(title, Is.Not.Null.And.Not.Empty);
        });
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            audio.LobbySoundtrackChanged -= Changed;
            Assert.That(title, Is.Null);
        });
    }
}
