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
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestPrototypes]
    private const string MusicPrototypes = """
        - type: spaceBlockSong
          id: TestSpaceBlockRegularA
          path: /Audio/Lobby/title2.ogg
          decibels: -8
          fadeIn: 6
        - type: spaceBlockSong
          id: TestSpaceBlockRegularB
          path: /Audio/Lobby/title3.ogg
          decibels: -14
          fadeIn: 6
        - type: spaceBlockSong
          id: TestSpaceBlockLastStand
          path: /Audio/Lobby/absconditus.ogg
          decibels: -12
          fadeIn: 1
        - type: spaceBlockSong
          id: TestSpaceBlockSuddenDeath
          path: /Audio/Lobby/comet_haley.ogg
          decibels: -10
          fadeIn: 1
        """;

    private static ProtoId<SpaceBlockSongPrototype> RegularA => "TestSpaceBlockRegularA";
    private static ProtoId<SpaceBlockSongPrototype> RegularB => "TestSpaceBlockRegularB";
    private static ProtoId<SpaceBlockSongPrototype> LastStandSong => "TestSpaceBlockLastStand";
    private static ProtoId<SpaceBlockSongPrototype> SuddenDeathSong => "TestSpaceBlockSuddenDeath";
    private SpaceBlockMusicComponent Schedule => SEntMan.AllEntities<SpaceBlockMusicComponent>().Single().Comp;

    private AudioComponent[] PlayingSongs()
    {
        var files = new[] { RegularA, RegularB, LastStandSong, SuddenDeathSong }
            .Select(song => CProtoMan.Index(song).Path.ToString()).ToHashSet();
        return CEntMan.AllEntities<AudioComponent>()
            .Where(e => files.Contains(e.Comp.FileName)).Select(e => e.Comp).ToArray();
    }

    private TimeSpan SongLength(ProtoId<SpaceBlockSongPrototype> song) =>
        Server.System<SharedAudioSystem>().GetAudioLength(new ResolvedPathSpecifier(SProtoMan.Index(song).Path));

    private async Task StartMusicRound()
    {
        // The scoreboard can start a separate lobby playlist that shares these audio files.
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.LobbyMusicEnabled, false));

        // The rule schedules the opening song before players spawn.
        void ConfigureMusic(Entity<MetaDataComponent> entity)
        {
            if (!SEntMan.HasComponent<SpaceBlockRuleComponent>(entity.Owner))
                return;

            var music = SEntMan.EnsureComponent<SpaceBlockMusicComponent>(entity.Owner);
            music.RegularSongs = [RegularA, RegularB];
            music.QuietSongs = [];
            music.LastStandSong = LastStandSong;
            music.SuddenDeathSong = SuddenDeathSong;
            music.StartDelay = TimeSpan.FromSeconds(2);
            music.GapSeconds = (3, 7);
            music.MinimumBeforeFinale = TimeSpan.FromSeconds(1);
        }

        var ticker = Server.System<ServerGameTicker>();
        await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            SEntMan.EntityInitialized += ConfigureMusic;
            try
            {
                ticker.StartRound();
            }
            finally
            {
                SEntMan.EntityInitialized -= ConfigureMusic;
            }
        });
    }

    [Test]
    public async Task SpaceMusicOnPlatform()
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.AmbientMusicVolume, 1f));
        await StartMusicRound();
        await RunSeconds(1);
        await Client.WaitAssertion(() => Assert.That(PlayingSongs(), Is.Empty));
        await RunSeconds(2);
        SpaceBlockMusic first = default;
        await Server.WaitAssertion(() =>
        {
            first = Schedule.Current;
            Assert.That(first.Song, Is.AnyOf(RegularA, RegularB));
            var gap = Schedule.NextSong - first.Start - SongLength(first.Song);
            Assert.That(gap.TotalSeconds, Is.InRange(3d, 7d));
            Assert.That(SComp<SpaceBlockStatusComponent>(Enemy.Body!.Value).Music, Is.EqualTo(first));
            Match.RespawnDelay = TimeSpan.FromSeconds(10);
        });
        float fadingVolume = default;
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<TransformComponent>(Client.AttachedEntity!.Value).GridUid, Is.Not.Null);
            var stream = PlayingSongs().Single();
            Assert.That(stream.FileName, Is.EqualTo(CProtoMan.Index(first.Song).Path.ToString()));
            fadingVolume = stream.Params.Volume;
        });
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            var volume = PlayingSongs().Single().Params.Volume;
            Assert.That(volume, Is.GreaterThan(fadingVolume).And.LessThan(CProtoMan.Index(first.Song).Decibels / 2f));
            Client.CfgMan.SetCVar(CCVars.AmbientMusicVolume, 0f);
        });
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            var stream = PlayingSongs().Single();
            Assert.That(float.IsNegativeInfinity(stream.Params.Volume));
            Client.CfgMan.SetCVar(CCVars.AmbientMusicVolume, 1f);
            Assert.That(stream.Params.Volume, Is.EqualTo(CProtoMan.Index(first.Song).Decibels / 2f).Within(0.01));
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
            var current = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value).Music!.Value;
            Assert.That(current.Song, Is.EqualTo(first.Song == RegularA ? RegularB : RegularA));
            Assert.That(PlayingSongs().Single().FileName, Is.EqualTo(CProtoMan.Index(current.Song).Path.ToString()));
        });
    }

    [Test]
    public async Task SpaceMusicProximity()
    {
        await StartMusicRound();
        await RunSeconds(3);
        SpaceBlockMusic first = default;
        await Server.WaitAssertion(() =>
        {
            var music = Server.System<SpaceBlockMusicSystem>();
            var transform = Server.System<SharedTransformSystem>();
            var origin = transform.GetWorldPosition(Local.Body!.Value);
            var enemy = Enemy.Body!.Value;
            first = Schedule.Current;
            Schedule.QuietSongs = [LastStandSong];
            Schedule.NearbyQuietChance = 0.2f;
            Schedule.DistantQuietChance = 0.8f;
            Schedule.NearbyRange = 40;
            transform.SetWorldPosition(enemy, origin + Vector2.UnitX * 41);
            Assert.That(music.QuietSongChance(Schedule, Match), Is.EqualTo(0.8f));
            transform.SetWorldPosition(enemy, origin + Vector2.UnitX * 39);
            Assert.That(music.QuietSongChance(Schedule, Match), Is.EqualTo(0.2f));
            Enemy.ReconnectUntil = TimeSpan.MaxValue;
            Assert.That(music.QuietSongChance(Schedule, Match), Is.EqualTo(0.8f));
            Enemy.ReconnectUntil = null;
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Schedule.Current, Is.EqualTo(first));
            Schedule.NearbyQuietChance = Schedule.DistantQuietChance = 1f;
            Schedule.NextSong = TimeSpan.Zero;
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Schedule.Current.Song, Is.EqualTo(LastStandSong));
            Assert.That(Server.System<SpaceBlockMusicSystem>().QuietSongChance(Schedule, Match), Is.Zero);
        });
    }

    [Test]
    public async Task SpaceMusicCountdowns()
    {
        await StartMusicRound();
        await RunSeconds(3);
        await Server.WaitPost(() =>
        {
            // Leave room for regular music before each cue, including after the first finale starts.
            var lead = TimeSpan.FromSeconds(2);
            Match.LastStand = SongLength(LastStandSong) + lead;
            Match.SuddenDeath = SongLength(SuddenDeathSong) + lead;
            SEntMan.DeleteEntity(Match.Red.Hub);
        });
        await CheckCountdown(LastStandSong);
        await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Blue.Hub));
        await CheckCountdown(SuddenDeathSong);
        await Server.WaitPost(() => Match.Deadline = TimeSpan.Zero);
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Server.System<ServerGameTicker>().RunLevel, Is.EqualTo(GameRunLevel.PostRound)));
        await Client.WaitAssertion(() => Assert.That(PlayingSongs(), Is.Empty));
    }

    private async Task CheckCountdown(ProtoId<SpaceBlockSongPrototype> song)
    {
        await RunSeconds(1);
        SpaceBlockMusic regular = default;
        await Server.WaitAssertion(() =>
        {
            var expected = new SpaceBlockMusic(song, Match.Deadline!.Value - SongLength(song));
            Assert.That(Schedule.Finale, Is.EqualTo(expected));
            regular = Schedule.Current;
            Assert.That(regular.Song, Is.AnyOf(RegularA, RegularB));
        });
        await Client.WaitAssertion(() => Assert.That(PlayingSongs().Single().FileName,
            Is.EqualTo(CProtoMan.Index(regular.Song).Path.ToString())));
        await RunSeconds(2);
        await Client.WaitAssertion(() => CheckFinale(song));
    }

    [Test]
    public async Task SpaceMusicLateCountdown()
    {
        await StartMusicRound();
        await RunSeconds(1);
        await Server.WaitPost(() =>
        {
            // Receiving a song whose start is in the past should seek to the deadline-aligned offset.
            Match.SuddenDeath = SongLength(SuddenDeathSong) / 2;
            SEntMan.DeleteEntity(Match.Red.Hub);
            SEntMan.DeleteEntity(Match.Blue.Hub);
        });
        await RunSeconds(1);
        await Client.WaitAssertion(() => CheckFinale(SuddenDeathSong));
    }

    private void CheckFinale(ProtoId<SpaceBlockSongPrototype> song)
    {
        var stream = PlayingSongs().Single();
        var status = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
        var path = CProtoMan.Index(song).Path;
        var duration = Client.System<SharedAudioSystem>().GetAudioLength(new ResolvedPathSpecifier(path));
        Assert.That(stream.FileName, Is.EqualTo(path.ToString()));
        Assert.That((status.Deadline!.Value - stream.AudioStart).TotalSeconds, Is.EqualTo(duration.TotalSeconds).Within(0.1));
    }
}
