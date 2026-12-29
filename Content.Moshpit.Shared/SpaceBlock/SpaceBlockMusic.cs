using System;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.SpaceBlock;

[Serializable, NetSerializable]
public enum SpaceBlockSong : byte
{
    EndlessSpace,
    VoyageNeverending,
    Starlight,
    Drifting,
    Constellations,
    SoundStation14,
    BlatantlyNuclear,
}

/// <summary>Everyone receives the same song and clock, including new bodies and spectators.</summary>
[Serializable, NetSerializable]
public readonly record struct SpaceBlockMusic(SpaceBlockSong Song, TimeSpan Start)
{
    public bool Finale => Song is SpaceBlockSong.SoundStation14 or SpaceBlockSong.BlatantlyNuclear;

    // Match normal tracks near -26 LUFS and make countdowns about 3 dB louder.
    public (string Path, float Volume) Recording
    {
        get
        {
            // Robust uses 10 * log10(gain), while OpenAL applies gain to sample amplitudes (20 * log10).
            var (path, decibels) = Track;
            return (path, decibels / 2f);
        }
    }

    private (string Path, float Decibels) Track => Song switch
    {
        SpaceBlockSong.EndlessSpace => ("/Audio/Lobby/endless_space.ogg", -7f),
        SpaceBlockSong.VoyageNeverending => ("/Audio/Ambience/voyage_neverending.ogg", -11f),
        SpaceBlockSong.Starlight => ("/Audio/Ambience/starlight.ogg", -9f),
        SpaceBlockSong.Drifting => ("/Audio/Ambience/drifting.ogg", -10f),
        SpaceBlockSong.Constellations => ("/Audio/Ambience/constellations.ogg", -12f),
        SpaceBlockSong.SoundStation14 => ("/Audio/StationEvents/sound_station_14.ogg", -13f),
        SpaceBlockSong.BlatantlyNuclear => ("/Audio/StationEvents/blatantly_nuclear.ogg", -11f),
        _ => throw new ArgumentOutOfRangeException(nameof(Song)),
    };
}
