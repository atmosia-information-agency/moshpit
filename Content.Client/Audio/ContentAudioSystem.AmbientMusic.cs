using System.Linq;
using Content.Client.Gameplay;
using Content.Shared.Audio;
using Content.Shared.CCVar;
using Content.Shared.EntityConditions;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Audio;

/// <summary>Adjust the wait for this listener without replacing the ambient player or its volume controls.</summary>
[ByRefEvent]
public record struct AmbientMusicDelayEvent(bool FirstTrack, TimeSpan Delay);

public sealed partial class ContentAudioSystem
{
    [Dependency] private IConfigurationManager _configManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;

    private readonly TimeSpan _minAmbienceTime = TimeSpan.FromSeconds(40);
    private readonly TimeSpan _maxAmbienceTime = TimeSpan.FromSeconds(100);

    private const float AmbientMusicFadeTime = 10f;
    private float _volumeSlider;

    // Don't need to worry about this being serializable or pauseable as it doesn't affect the sim.
    private TimeSpan _nextAudio;
    private bool _waitingForPlayer;

    private EntityUid? _ambientMusicStream;
    private AmbientMusicPrototype? _musicProto;
    private AmbientMusicPrototype? _lastMusicProto;

    /// <summary>
    /// If we find a better ambient music proto can we interrupt this one.
    /// </summary>
    private bool _interruptable;

    /// <summary>
    /// Track what ambient sounds we've played. This is so they all get played an even
    /// number of times.
    /// When we get to the end of the list we'll re-shuffle
    /// </summary>
    private readonly Dictionary<string, List<ResPath>> _ambientSounds = new();

    private ISawmill _sawmill = default!;

    private void InitializeAmbientMusic()
    {
        Subs.CVar(_configManager, CCVars.AmbientMusicVolume, AmbienceCVarChanged, true);
        _sawmill = LogManager.GetSawmill("audio.ambience");

        // Reset audio
        _nextAudio = TimeSpan.MaxValue;

        SetupAmbientSounds();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnProtoReload);
        _state.OnStateChanged += OnStateChange;
        // On round end summary OR lobby cut audio.
        SubscribeNetworkEvent<RoundEndMessageEvent>(OnRoundEndMessage);
    }

    private void AmbienceCVarChanged(float obj)
    {
        _volumeSlider = SharedAudioSystem.GainToVolume(obj);

        if (_ambientMusicStream != null && _musicProto != null)
        {
            // The old fade target must not override a live volume change or unmute the stream.
            _fadingIn.Remove(_ambientMusicStream.Value);
            _audio.SetVolume(_ambientMusicStream, _musicProto.Sound.Params.Volume + _volumeSlider);
        }
    }

    private void ShutdownAmbientMusic()
    {
        _state.OnStateChanged -= OnStateChange;
        _ambientMusicStream = _audio.Stop(_ambientMusicStream);
    }

    private void OnProtoReload(PrototypesReloadedEventArgs obj)
    {
        if (obj.WasModified<AmbientMusicPrototype>())
            SetupAmbientSounds();
    }

    private void OnStateChange(StateChangedEventArgs obj)
    {
        if (obj.NewState is not GameplayState)
            return;

        // The local body and its mode-specific components can arrive after the state change.
        _waitingForPlayer = true;
    }

    private void ScheduleAmbience(bool firstTrack)
    {
        var delay = new AmbientMusicDelayEvent(firstTrack, _random.Next(_minAmbienceTime, _maxAmbienceTime));
        if (_player.LocalEntity is { } player)
            RaiseLocalEvent(player, ref delay);
        _nextAudio = _timing.CurTime + delay.Delay;
    }

    private void SetupAmbientSounds()
    {
        _ambientSounds.Clear();
        foreach (var ambience in ProtoMan.EnumeratePrototypes<AmbientMusicPrototype>())
        {
            var tracks = _ambientSounds.GetOrNew(ambience.ID);
            RefreshTracks(ambience.Sound, tracks, null);
        }
    }

    private void OnRoundEndMessage(RoundEndMessageEvent ev)
    {
        // If scoreboard shows then just stop the music
        _ambientMusicStream = _audio.Stop(_ambientMusicStream);
        _waitingForPlayer = false;
        _interruptable = false;
        _nextAudio = TimeSpan.MaxValue;
    }

    private void RefreshTracks(SoundSpecifier sound, List<ResPath> tracks, ResPath? lastPlayed)
    {
        DebugTools.Assert(tracks.Count == 0);

        switch (sound)
        {
            case SoundCollectionSpecifier collection:
                if (collection.Collection == null)
                    break;

                var slothCud = ProtoMan.Index<SoundCollectionPrototype>(collection.Collection);
                tracks.AddRange(slothCud.PickFiles);
                break;
            case SoundPathSpecifier path:
                tracks.Add(path.Path);
                break;
        }

        _random.Shuffle(tracks);
        // Just so the same track doesn't play twice
        if (tracks.Count > 1 && tracks[^1] == lastPlayed)
        {
            (tracks[0], tracks[^1]) = (tracks[^1], tracks[0]);
        }
    }

    private void UpdateAmbientMusic()
    {
        // Update still runs in lobby so just ignore it.
        if (_state.CurrentState is not GameplayState)
        {
            _ambientMusicStream = Audio.Stop(_ambientMusicStream);
            _musicProto = null;
            _interruptable = false;
            return;
        }

        if (_waitingForPlayer)
        {
            if (_player.LocalEntity == null)
                return;

            _waitingForPlayer = false;
            ScheduleAmbience(firstTrack: true);
        }

        // A non-looping stream is removed at the end of its audio. The driver can report
        // Playing == false during startup, while paused or when no audio device is available.
        var active = Exists(_ambientMusicStream);
        if (_interruptable)
        {
            var player = _player.LocalSession?.AttachedEntity;

            if (player == null || _musicProto == null || !_conditions.TryConditions(player.Value, _musicProto.Conditions))
            {
                FadeOut(_ambientMusicStream, duration: AmbientMusicFadeTime);
                _musicProto = null;
                _interruptable = false;
                active = false;
            }
        }

        // Still running existing ambience
        if (active)
            return;

        // Begin the gap after playback, including streams already removed by the audio system.
        if (_ambientMusicStream != null)
            ScheduleAmbience(firstTrack: false);

        _ambientMusicStream = null;

        if (_nextAudio > _timing.CurTime)
            return;

        _musicProto = GetAmbience();

        if (_musicProto == null || _musicProto == _lastMusicProto && !_musicProto.AllowRepeat)
        {
            _interruptable = false;
            ScheduleAmbience(firstTrack: false);
            return;
        }

        _interruptable = _musicProto.Interruptable;
        var tracks = _ambientSounds[_musicProto.ID];

        var track = tracks[^1];
        tracks.RemoveAt(tracks.Count - 1);

        var strim = _audio.PlayGlobal(
            track.ToString(),
            Filter.Local(),
            false,
            AudioParams.Default.AddVolume(_musicProto.Sound.Params.Volume + _volumeSlider));

        if (strim == null)
        {
            _interruptable = false;
            ScheduleAmbience(firstTrack: false);
        }
        _ambientMusicStream = strim?.Entity;

        if (_musicProto.FadeIn && strim != null)
        {
            FadeIn(_ambientMusicStream, strim.Value.Component, AmbientMusicFadeTime);
        }

        // Refresh the list
        if (tracks.Count == 0)
        {
            RefreshTracks(_musicProto.Sound, tracks, track);
        }

        _lastMusicProto = _musicProto;
    }

    private AmbientMusicPrototype? GetAmbience()
    {
        if (_player.LocalEntity is not { } player)
            return null;

        var ev = new PlayAmbientMusicEvent();
        RaiseLocalEvent(ref ev);

        if (ev.Cancelled)
            return null;

        var ambiences = ProtoMan.EnumeratePrototypes<AmbientMusicPrototype>().ToList();
        ambiences.Sort((x, y) => y.Priority.CompareTo(x.Priority));

        foreach (var amb in ambiences)
        {
            if (!_conditions.TryConditions(player, amb.Conditions))
            {
                continue;
            }

            return amb;
        }

        _sawmill.Warning($"Unable to find fallback ambience track");
        return null;
    }

    /// <summary>
    /// Fades out the current ambient music temporarily.
    /// </summary>
    public void DisableAmbientMusic()
    {
        FadeOut(_ambientMusicStream);
        _ambientMusicStream = null;
    }
}
