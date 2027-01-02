using System;
using System.Numerics;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.LongMarch;

[Serializable, NetSerializable]
public enum MarchPointKind : byte
{
    Explorer, Critical, Fallen, Extraction, Portal, Start,
    Rally, Base, Danger, Supplies, Machinery, Medical, Explore,
}

[Serializable, NetSerializable]
public readonly record struct MarchMapPoint(int Id, MarchPointKind Kind, Vector2 Position, string Name,
    int ActiveSeconds = 0, int CooldownSeconds = 0, bool CanRemove = false);

[Serializable, NetSerializable]
public enum MarchMapOperation : byte
{
    Add, Remove, Rename, Respawn, Link,
}

/// <summary>Zero clears the preferred spawn. Link requires both endpoint IDs.</summary>
[Serializable, NetSerializable]
public sealed class MarchMapCommand(MarchMapOperation operation, int id = 0, string name = "",
    Vector2 position = default, MarchPointKind kind = MarchPointKind.Rally, int source = 0) : EntityEventArgs
{
    public const int MaxNameLength = 32;
    public readonly MarchMapOperation Operation = operation;
    public readonly int Id = id;
    public readonly string Name = name;
    public readonly Vector2 Position = position;
    public readonly MarchPointKind Kind = kind;
    public readonly int Source = source;
}

[Serializable, NetSerializable]
public readonly record struct MarchMapChunk(Vector2i Index, byte[] Cells)
{
    public const int Size = 16;

    // Keep a single byte per tile. The high bit marks plans the team has yet to see firsthand.
    public const byte Charted = 0x80;
    public static MarchMapTile Terrain(byte cell) => (MarchMapTile) (cell & ~Charted);
    public static bool IsCharted(byte cell) => (cell & Charted) != 0;
}

/// <summary>Only sent to the explorer reading this map. A null source opens the ordinary map.</summary>
[Serializable, NetSerializable]
public sealed class MarchMapFrame(NetEntity viewer, NetEntity grid, int self, int? spawn, int? source,
    int? target, Vector2 waypoint, MarchMapPoint[] points, MarchMapChunk[] chunks, bool open) : EntityEventArgs
{
    public readonly NetEntity Viewer = viewer;
    public readonly NetEntity Grid = grid;
    public readonly int Self = self;
    public readonly int? Spawn = spawn;
    public readonly int? Source = source;
    public readonly int? Target = target;
    public readonly Vector2 Waypoint = waypoint;
    public readonly MarchMapPoint[] Points = points;
    public readonly MarchMapChunk[] Chunks = chunks;
    public readonly bool Open = open;
}

[Serializable, NetSerializable]
public sealed class MarchMapClose : EntityEventArgs;

[Serializable, NetSerializable]
public sealed class MarchMapTrack(int? id, Vector2 position) : EntityEventArgs
{
    public readonly int? Id = id;
    public readonly Vector2 Position = position;
}
