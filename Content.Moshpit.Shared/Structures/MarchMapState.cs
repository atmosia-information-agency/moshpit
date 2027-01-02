using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Structures;

[Serializable, NetSerializable]
public enum MarchMapTile : byte
{
    Unknown,
    Wall,
    Passage,
    Door,
    Window,
    General,
    Medical,
    Industrial,
    Security,
    Electronics,
    Crew,
    Machine,
}

[Serializable, NetSerializable]
public sealed class MarchMapState(NetEntity grid, Vector2i origin, int radius, byte[] cells)
    : BoundUserInterfaceState
{
    public readonly NetEntity Grid = grid;
    public readonly Vector2i Origin = origin;
    public readonly int Radius = radius;

    // MarchMapTile bytes, west to east in rows from south to north. Origin is the center of the survey.
    public readonly byte[] Cells = cells;
}
