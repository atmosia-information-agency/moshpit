using System;
using Content.Moshpit.Shared.Structures;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>Same 32-bit stream as Room Lab's sequence(), including wrapping multiplication.</summary>
internal sealed class MarchRandom(int seed)
{
    private uint _state = unchecked((uint)seed);

    public double Next()
    {
        unchecked
        {
            var t = _state += 0x6d2b79f5;
            t = (t ^ (t >> 15)) * (t | 1);
            t ^= t + (t ^ (t >> 7)) * (t | 61);
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }
}

internal enum MarchRole : byte
{
    None,
    Hub,
    Suite,
    Bridge,
    Spine,
    Branch,
    Bay,
    Court,
    Frontage,
    Arcade,
}

internal readonly record struct MarchPiece(int X, int Y, int Width, int Height, int Theme,
    MarchStyle Style = MarchStyle.Continuous, MarchRole Role = MarchRole.None, int Pitch = 0);
internal readonly record struct MarchConnection(double MergeChance, double LoopChance, double WideChance,
    double WindowChance, double OpenHalls = 0, int CrossingSpacing = 0);
internal readonly record struct MarchProposal(bool Hall, int Across, int Depth, int Start,
    MarchConnection Connection, Func<int, int, int?>? PickTheme, MarchStyle Style = MarchStyle.Continuous,
    MarchRole Role = MarchRole.None, int Pitch = 0, int MinRoom = 0);
