using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Destructible.Thresholds;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockMusicComponent : Component
{
    [DataField(required: true)] public ProtoId<SpaceBlockSongPrototype>[] RegularSongs = [];
    [DataField] public ProtoId<SpaceBlockSongPrototype>[] QuietSongs = [];
    [DataField(required: true)] public ProtoId<SpaceBlockSongPrototype> LastStandSong;
    [DataField(required: true)] public ProtoId<SpaceBlockSongPrototype> SuddenDeathSong;
    [DataField(required: true)] public TimeSpan StartDelay;
    [DataField(required: true)] public MinMax GapSeconds;
    [DataField(required: true)] public TimeSpan MinimumBeforeFinale;
    [DataField(required: true)] public float NearbyRange;
    [DataField(required: true)] public float NearbyQuietChance;
    [DataField(required: true)] public float DistantQuietChance;

    public SpaceBlockMusic Current;
    public TimeSpan NextSong;
    public SpaceBlockMusic? Finale;
    public TimeSpan? FinaleDeadline;
}

public sealed partial class SpaceBlockMusicSystem : GameRuleSystem<SpaceBlockMusicComponent>
{
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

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
        var music = rule.Comp1;
        if (music.RegularSongs.Length == 0)
            throw new InvalidOperationException("SpaceBlockMusic requires at least one regular song.");

        StartSong(music, RobustRandom.Pick(music.RegularSongs), Timing.CurTime + music.StartDelay);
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
            var song = match.Red.Lost && match.Blue.Lost ? music.SuddenDeathSong : music.LastStandSong;
            if (music.Finale?.Song != song || music.FinaleDeadline != deadline)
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

    private TimeSpan SongLength(ProtoId<SpaceBlockSongPrototype> song) =>
        _audio.GetAudioLength(new ResolvedPathSpecifier(ProtoMan.Index(song).Path));

    private void StartSong(SpaceBlockMusicComponent music, ProtoId<SpaceBlockSongPrototype> song, TimeSpan start)
    {
        music.Current = new SpaceBlockMusic(song, start);
        music.NextSong = start + SongLength(song) + TimeSpan.FromSeconds(music.GapSeconds.Next(RobustRandom));
    }

    private void ScheduleFinale(SpaceBlockMusicComponent music, ProtoId<SpaceBlockSongPrototype> song, TimeSpan deadline)
    {
        // A second loss supersedes the first countdown, even halfway through its song.
        if (music.Current == music.Finale)
            music.NextSong = Timing.CurTime;

        music.FinaleDeadline = deadline;
        music.Finale = new SpaceBlockMusic(song, deadline - SongLength(song));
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
        if (now < music.NextSong || music.Finale is { } pending && pending.Start - now < music.MinimumBeforeFinale)
            return false;

        var song = RobustRandom.Prob(QuietSongChance(music, match))
            ? RobustRandom.Pick(music.QuietSongs)
            : NextRegularSong(music);
        StartSong(music, song, now);
        return true;
    }

    private ProtoId<SpaceBlockSongPrototype> NextRegularSong(SpaceBlockMusicComponent music)
    {
        var songs = music.RegularSongs;
        var current = Array.IndexOf(songs, music.Current.Song);
        return current < 0 ? RobustRandom.Pick(songs) : songs[(current + 1) % songs.Length];
    }

    /// <summary>Sample only at song boundaries. Either result is possible at any distance, even in a duel.</summary>
    public float QuietSongChance(SpaceBlockMusicComponent music, SpaceBlockRuleComponent match)
    {
        if (match.JoiningClosed || music.QuietSongs.Length == 0 ||
            Array.IndexOf(music.RegularSongs, music.Current.Song) < 0)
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
                if (position.InRange(other, music.NearbyRange))
                    return music.NearbyQuietChance;
            }
            (isRed ? red : blue).Add(position);
        }
        return music.DistantQuietChance;
    }
}
