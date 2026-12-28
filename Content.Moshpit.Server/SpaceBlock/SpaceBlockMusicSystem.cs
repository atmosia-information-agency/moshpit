using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockMusicComponent : Component
{
    public SpaceBlockMusic Current;
    public TimeSpan NextSong;
    public SpaceBlockMusic? Finale;
}

public sealed partial class SpaceBlockMusicSystem : GameRuleSystem<SpaceBlockMusicComponent>
{
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly SpaceBlockSong[] QuietSongs =
        [SpaceBlockSong.Starlight, SpaceBlockSong.Drifting, SpaceBlockSong.Constellations];

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SpaceBlockRuleSystem));
        // A body gets its status before attachment. A returning ghost can already be attached.
        SubscribeLocalEvent<SpaceBlockStatusComponent, ComponentInit>((uid, status, _) => Sync(uid, status));
        SubscribeLocalEvent<SpaceBlockStatusComponent, PlayerAttachedEvent>((uid, status, _) => Sync(uid, status));
    }

    protected override void Started(Entity<SpaceBlockMusicComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        StartSong(rule.Comp1, RobustRandom.Prob(0.5f) ? SpaceBlockSong.EndlessSpace : SpaceBlockSong.VoyageNeverending,
            Timing.CurTime + TimeSpan.FromSeconds(4));
    }

    private void Sync(EntityUid uid, SpaceBlockStatusComponent status)
    {
        var rules = QueryActiveRules();
        if (!rules.MoveNext(out _, out var music, out _, out _) || status.Music == music.Current)
            return;

        status.Music = music.Current;
        Dirty(uid, status);
    }

    protected override void ActiveTick(EntityUid uid, SpaceBlockMusicComponent music, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound)
            return;

        var match = Comp<SpaceBlockRuleComponent>(uid);
        if (match.Deadline is { } deadline)
        {
            var song = match.Red.Lost && match.Blue.Lost ? SpaceBlockSong.BlatantlyNuclear : SpaceBlockSong.SoundStation14;
            if (music.Finale?.Song != song)
                ScheduleFinale(music, song, deadline);
        }

        if (!UpdateMusic(music, match))
            return;

        var listeners = EntityQueryEnumerator<SpaceBlockStatusComponent, ActorComponent>();
        while (listeners.MoveNext(out var listener, out var status, out _))
        {
            status.Music = music.Current;
            Dirty(listener, status);
        }
    }

    private TimeSpan SongLength(SpaceBlockMusic music) =>
        _audio.GetAudioLength(new ResolvedPathSpecifier(music.Recording.Path));

    private void StartSong(SpaceBlockMusicComponent music, SpaceBlockSong song, TimeSpan start)
    {
        music.Current = new SpaceBlockMusic(song, start);
        music.NextSong = start + SongLength(music.Current) + TimeSpan.FromSeconds(RobustRandom.Next(10, 21));
    }

    private void ScheduleFinale(SpaceBlockMusicComponent music, SpaceBlockSong song, TimeSpan deadline)
    {
        var finale = new SpaceBlockMusic(song, deadline);
        music.Finale = finale with { Start = deadline - SongLength(finale) };
        // A second loss supersedes the first countdown, even halfway through its song.
        if (music.Current.Finale)
            music.NextSong = Timing.CurTime;
    }

    private bool UpdateMusic(SpaceBlockMusicComponent music, SpaceBlockRuleComponent match)
    {
        var now = Timing.CurTime;
        if (music.Finale is { } finale && now >= finale.Start)
        {
            if (music.Current == finale)
                return false;

            music.Current = finale;
            return true;
        }

        // Don't start a song just for the last few seconds before a countdown cue.
        if (now < music.NextSong || music.Finale is { } pending && pending.Start - now < TimeSpan.FromSeconds(20))
            return false;

        var song = RobustRandom.Prob(QuietSongChance(music, match))
            ? RobustRandom.Pick(QuietSongs)
            : music.Current.Song switch
            {
                SpaceBlockSong.EndlessSpace => SpaceBlockSong.VoyageNeverending,
                SpaceBlockSong.VoyageNeverending => SpaceBlockSong.EndlessSpace,
                _ => RobustRandom.Prob(0.5f) ? SpaceBlockSong.EndlessSpace : SpaceBlockSong.VoyageNeverending,
            };
        StartSong(music, song, now);
        return true;
    }

    /// <summary>Sample only at song boundaries. Either result is possible at any distance, even in a duel.</summary>
    public float QuietSongChance(SpaceBlockMusicComponent music, SpaceBlockRuleComponent match)
    {
        if (match.JoiningClosed || music.Current.Song is not (SpaceBlockSong.EndlessSpace or SpaceBlockSong.VoyageNeverending))
            return 0f;

        var red = new List<MapCoordinates>();
        var blue = new List<MapCoordinates>();
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || member.ReconnectUntil != null ||
                TerminatingOrDeleted(body) || EntityManager.IsQueuedForDeletion(body) || !_mobs.IsAlive(body))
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
