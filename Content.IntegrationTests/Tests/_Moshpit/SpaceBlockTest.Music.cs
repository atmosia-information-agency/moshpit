#nullable enable
using System.Linq;
using System.Numerics;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private SpaceBlockMusicComponent Schedule => SEntMan.AllEntities<SpaceBlockMusicComponent>().Single().Comp;

    private static readonly string[] MusicFiles = Enum.GetValues<SpaceBlockSong>()
        .Select(song => new SpaceBlockMusic(song, default).Recording.Path).ToArray();

    private AudioComponent[] PlayingSongs() => CEntMan.AllEntities<AudioComponent>()
        .Where(e => MusicFiles.Contains(e.Comp.FileName)).Select(e => e.Comp).ToArray();

    private async Task StartMusicRound()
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
    }

    [Test]
    public async Task SpaceMusicOnPlatform()
    {
        await StartMusicRound();
        await RunSeconds(2);
        await Client.WaitAssertion(() => Assert.That(PlayingSongs(), Is.Empty));
        await RunSeconds(4);
        SpaceBlockMusic first = default;
        await Server.WaitAssertion(() =>
        {
            first = Schedule.Current;
            Assert.That(first.Song, Is.AnyOf(SpaceBlockSong.EndlessSpace, SpaceBlockSong.VoyageNeverending));
            var length = Server.System<SharedAudioSystem>().GetAudioLength(new ResolvedPathSpecifier(first.Recording.Path));
            Assert.That((Schedule.NextSong - first.Start - length).TotalSeconds, Is.InRange(10d, 20d));
            Assert.That(SComp<SpaceBlockStatusComponent>(Enemy.Body!.Value).Music, Is.EqualTo(first));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<TransformComponent>(Client.AttachedEntity!.Value).GridUid, Is.Not.Null);
            var stream = PlayingSongs().Single();
            Assert.That(stream.FileName, Is.EqualTo(first.Recording.Path));
            Assert.That(stream.Params.Volume, Is.InRange(-31f, -21f), "The track should still be fading in");
            Client.CfgMan.SetCVar(CCVars.AmbientMusicVolume, 0f);
        });
        await RunSeconds(2);
        await Client.WaitAssertion(() =>
        {
            var stream = PlayingSongs().Single();
            Assert.That(float.IsNegativeInfinity(stream.Params.Volume));
            Client.CfgMan.SetCVar(CCVars.AmbientMusicVolume, 1f);
            Assert.That(stream.Params.Volume, Is.EqualTo(first.Recording.Volume).Within(0.01));
        });
        // Force a song boundary while spectating. Death must neither reroll nor restart the song.
        await Server.WaitPost(() => SEntMan.DeleteEntity(Local.Body!.Value));
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<SpaceBlockPlayerComponent>(Client.AttachedEntity!.Value).Watching, Is.True);
            Assert.That(PlayingSongs().Single().AudioStart.TotalSeconds, Is.EqualTo(first.Start.TotalSeconds).Within(0.05));
        });
        await Server.WaitPost(() => Schedule.NextSong = TimeSpan.Zero);
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            var current = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value).Music;
            Assert.That(current.Song, Is.Not.EqualTo(first.Song));
            Assert.That(PlayingSongs().Single().FileName, Is.EqualTo(current.Recording.Path));
        });
    }

    [Test]
    public async Task SpaceMusicProximity()
    {
        await StartMusicRound();
        await RunSeconds(1);
        SpaceBlockMusic first = default;
        await Server.WaitAssertion(() =>
        {
            var music = Server.System<SpaceBlockMusicSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var origin = transform.GetWorldPosition(Local.Body!.Value);
            var enemy = Enemy.Body!.Value;
            first = Schedule.Current;
            transform.SetWorldPosition(enemy, origin + Vector2.UnitX * 121);
            Assert.That(music.QuietSongChance(Schedule, Match), Is.EqualTo(0.35f));
            transform.SetWorldPosition(enemy, origin + Vector2.UnitX * 119);
            Assert.That(music.QuietSongChance(Schedule, Match), Is.EqualTo(0.1f));
            Enemy.ReconnectUntil = TimeSpan.MaxValue;
            Assert.That(music.QuietSongChance(Schedule, Match), Is.EqualTo(0.35f));
            Enemy.ReconnectUntil = null;
            Schedule.Current = first with { Song = SpaceBlockSong.Drifting };
            Assert.That(music.QuietSongChance(Schedule, Match), Is.Zero);
            Schedule.Current = first;
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Schedule.Current, Is.EqualTo(first)));
    }

    [Test]
    public async Task SpaceMusicCountdowns()
    {
        await StartMusicRound();
        await RunSeconds(6);
        await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Red.Hub));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Schedule.Finale!.Value.Song, Is.EqualTo(SpaceBlockSong.SoundStation14));
            Assert.That((Match.Deadline!.Value - Schedule.Finale.Value.Start).TotalSeconds, Is.EqualTo(103.36).Within(0.1));
            Assert.That(Schedule.Current.Finale, Is.False);
        });
        await RunSeconds(17);
        await Client.WaitAssertion(() => CheckFinale("/Audio/StationEvents/sound_station_14.ogg", 103.36));
        await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Blue.Hub));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Schedule.Finale!.Value.Song, Is.EqualTo(SpaceBlockSong.BlatantlyNuclear));
            Assert.That((Match.Deadline!.Value - Schedule.Finale.Value.Start).TotalSeconds, Is.EqualTo(196.29).Within(0.1));
            Assert.That(Schedule.Current.Finale, Is.False);
        });
        await Client.WaitAssertion(() => Assert.That(PlayingSongs().Single().FileName,
            Is.AnyOf("/Audio/Lobby/endless_space.ogg", "/Audio/Ambience/voyage_neverending.ogg")));
        await RunSeconds(104);
        await Client.WaitAssertion(() => CheckFinale("/Audio/StationEvents/blatantly_nuclear.ogg", 196.29));
        await Server.WaitPost(() => Match.Deadline = TimeSpan.Zero);
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Server.System<ServerGameTicker>().RunLevel, Is.EqualTo(GameRunLevel.PostRound)));
        await Client.WaitAssertion(() => Assert.That(PlayingSongs(), Is.Empty));
    }

    [Test]
    public async Task SpaceMusicLateCountdown()
    {
        await StartMusicRound();
        await RunSeconds(1);
        await Server.WaitPost(() =>
        {
            // Receiving a song whose start is in the past should seek to the deadline-aligned offset.
            Match.SuddenDeath = TimeSpan.FromSeconds(30);
            SEntMan.DeleteEntity(Match.Red.Hub);
            SEntMan.DeleteEntity(Match.Blue.Hub);
        });
        await RunSeconds(2);
        await Client.WaitAssertion(() => CheckFinale("/Audio/StationEvents/blatantly_nuclear.ogg", 196.29));
    }

    private void CheckFinale(string path, double duration)
    {
        var stream = PlayingSongs().Single();
        var status = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
        Assert.That(stream.FileName, Is.EqualTo(path));
        Assert.That((status.Deadline!.Value - stream.AudioStart).TotalSeconds, Is.EqualTo(duration).Within(0.1));
    }
}
