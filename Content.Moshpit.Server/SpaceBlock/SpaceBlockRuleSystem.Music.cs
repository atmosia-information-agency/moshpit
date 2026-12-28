using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly SpaceBlockSong[] QuietSongs =
        [SpaceBlockSong.Starlight, SpaceBlockSong.Drifting, SpaceBlockSong.Constellations];

    private TimeSpan SongLength(SpaceBlockMusic music) =>
        _audio.GetAudioLength(new ResolvedPathSpecifier(music.Recording.Path));

    private void StartSong(SpaceBlockRuleComponent match, SpaceBlockSong song, TimeSpan start)
    {
        match.Music = new SpaceBlockMusic(song, start);
        match.NextSong = start + SongLength(match.Music) + TimeSpan.FromSeconds(RobustRandom.Next(10, 21));
    }

    private void ScheduleFinale(SpaceBlockRuleComponent match, SpaceBlockSong song, TimeSpan deadline)
    {
        var finale = new SpaceBlockMusic(song, deadline);
        match.Finale = finale with { Start = deadline - SongLength(finale) };
        // A second loss supersedes the first countdown, even halfway through its song.
        if (match.Music.Finale)
            match.NextSong = Timing.CurTime;
    }

    private bool UpdateMusic(SpaceBlockRuleComponent match)
    {
        var now = Timing.CurTime;
        if (match.Finale is { } finale && now >= finale.Start)
        {
            if (match.Music == finale)
                return false;

            match.Music = finale;
            return true;
        }

        // Don't start a song just for the last few seconds before a countdown cue.
        if (now < match.NextSong || match.Finale is { } pending && pending.Start - now < TimeSpan.FromSeconds(20))
            return false;

        var song = RobustRandom.Prob(QuietSongChance(match))
            ? RobustRandom.Pick(QuietSongs)
            : match.Music.Song switch
            {
                SpaceBlockSong.EndlessSpace => SpaceBlockSong.VoyageNeverending,
                SpaceBlockSong.VoyageNeverending => SpaceBlockSong.EndlessSpace,
                _ => RobustRandom.Prob(0.5f) ? SpaceBlockSong.EndlessSpace : SpaceBlockSong.VoyageNeverending,
            };
        StartSong(match, song, now);
        return true;
    }

    /// <summary>Sample only at song boundaries. Either result is possible at any distance, even in a duel.</summary>
    public float QuietSongChance(SpaceBlockRuleComponent match)
    {
        if (match.JoiningClosed || match.Music.Song is not (SpaceBlockSong.EndlessSpace or SpaceBlockSong.VoyageNeverending))
            return 0f;

        var red = new List<MapCoordinates>();
        var blue = new List<MapCoordinates>();
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || member.ReconnectUntil != null || Gone(body) || !_mobs.IsAlive(body))
                continue;

            var position = _transform.GetMapCoordinates(body);
            var isRed = member.Team == SpaceBlockTeam.Red;
            foreach (var other in isRed ? blue : red)
            {
                if (position.InRange(other, 120f))
                    return 0.1f;
            }
            (isRed ? red : blue).Add(position);
        }
        return 0.35f;
    }
}
