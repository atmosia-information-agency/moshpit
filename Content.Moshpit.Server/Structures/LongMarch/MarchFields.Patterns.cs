using System;
using Content.Moshpit.Shared.Structures;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal sealed partial class MarchFields
{
    // Propose only the next piece. Even preferred faces must still fit and sample their own site.
    private MarchProposal Pattern(int x, int y, int dir, MarchPiece parent, MarchLocal local)
    {
        var extrapolate = _settings.Mix!.Extrapolate;
        int Size(double value, int low, int high) => extrapolate
            ? Round(Math.Clamp(value, 1, MarchArchitecture.MaxSpan))
            : Math.Clamp(Round(value), low, high);

        var min = local.MinRoom;
        var scale = Math.Max(0, local[MarchParameter.RoomScale]) / 100;
        var bay = Math.Max(min, Size((5 + Math.Sqrt(scale)) / Math.Sqrt(local.Density), 4, 10));
        var lanes = Size(local[MarchParameter.HallWidth] / 2, 1, 3);
        var normalX = dir is 0 or 2;
        var along = normalX ? parent.Height : parent.Width;
        var role = parent.Style == local.Style ? parent.Role : MarchRole.None;
        var draw = SpatialRandom(_seed ^ 0x372afe56, x, y);

        MarchProposal Room(MarchRole next, int width, int depth) =>
            new(false, width, depth, -width / 2, local.Connection, local.PickTheme, local.Style, next, 0, min);
        MarchProposal Hall(MarchRole next, int width, int depth, int pitch = 0) =>
            new(true, width, depth, -width / 2, local.Connection, null, local.Style, next, pitch, min);

        switch (local.Style)
        {
            case MarchStyle.Clusters:
                if (role == MarchRole.None || role == MarchRole.Bridge && along <= 3)
                    return Room(MarchRole.Hub, bay + 3, bay + 3);
                if (role == MarchRole.Suite && draw.Next() < 0.6 / local.Density)
                    return Hall(MarchRole.Bridge, Math.Min(lanes, 2), Size((15 + draw.Next() * 12) * local.Reach, 9, 48));
                return Room(MarchRole.Suite, bay, Math.Max(min, bay - 1));

            case MarchStyle.Wings:
                if (role == MarchRole.Spine && along >= 10)
                    return Hall(MarchRole.Branch, lanes, Size(17 * local.Reach, 8, 36));
                if (role == MarchRole.Branch && along >= 6)
                    return Room(MarchRole.Bay, bay, Math.Max(min, bay - 1));
                if (role == MarchRole.Bay && draw.Next() < 0.55)
                    return Room(MarchRole.Bay, bay, bay);

                var horizontal = role == MarchRole.Spine ? parent.Width > parent.Height : local[MarchParameter.Bias] >= 0;
                var length = Size(41 * local.Reach, 20, 72);
                var width = Math.Max(3, lanes + 1);
                var pitch = 2 * bay + lanes + 3;
                return horizontal == normalX
                    ? Hall(MarchRole.Spine, width, length, pitch)
                    : Hall(MarchRole.Spine, length, width, pitch);

            case MarchStyle.Courts:
                if (role == MarchRole.Court)
                    return Room(MarchRole.Frontage, bay, Math.Max(min, bay - 1));
                if (role == MarchRole.Frontage && draw.Next() < 0.25)
                    return Hall(MarchRole.Arcade, lanes + 1, bay);
                return Hall(MarchRole.Court, Size(18 * local.Reach, 10, 34), Size(14 * local.Reach, 9, 28), bay + 1);

            default:
                throw new ArgumentOutOfRangeException(nameof(local));
        }
    }
}
