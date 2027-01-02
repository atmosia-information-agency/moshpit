using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Actions.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Server.LongMarch;

[DataDefinition]
public sealed partial class MarchMapSettings : ISerializationHooks
{
    [DataField(required: true)] public EntProtoId<InstantActionComponent> Action;
    [DataField(required: true)] public int Radius;
    [DataField(required: true)] public TimeSpan Interval;
    [DataField(required: true)] public int MarkersPerExplorer;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Radius is < 1 or > MarchMapChunk.Size || Interval <= TimeSpan.Zero || MarkersPerExplorer < 0)
            throw new InvalidDataException("Invalid Long March mental map radius, update interval or marker limit.");
    }
}

/// <summary>One expedition's observations and the floor plans its members have read.</summary>
public sealed class MarchAtlas
{
    public const int ExtractionId = 1;
    public const int StartId = ExtractionId + 1;
    public int NextId = StartId + 1;
    public readonly Dictionary<EntityUid, int> Portals = new();
    public readonly Dictionary<int, (NetUserId Author, MarchMapPoint Point)> Markers = new();
    public readonly Dictionary<Vector2i, Page> Pages = new();
    public long Revision;

    public sealed class Page
    {
        public readonly byte[] Cells = new byte[MarchMapChunk.Size * MarchMapChunk.Size];
        public long Revision;
    }

    private const int Size = MarchMapChunk.Size;
    private static Vector2i Index(Vector2i cell) => ((Vector2) cell / Size).Floored();
    private static int Offset(Vector2i cell) => (cell.Y & (Size - 1)) * Size + (cell.X & (Size - 1));

    public bool Explored(Vector2 position)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
            return false;
        var cell = position.Floored();
        return Pages.TryGetValue(Index(cell), out var page) && page.Cells[Offset(cell)] != 0;
    }

    public void Import(MarchMapState chart)
    {
        var width = 2 * chart.Radius + 1;
        var corner = chart.Origin - Vector2i.One * chart.Radius;
        for (var i = 0; i < chart.Cells.Length; i++)
        {
            var cell = chart.Cells[i];
            if (cell != (byte) MarchMapTile.Unknown)
                Write(corner + new Vector2i(i % width, i / width), (byte) (cell | MarchMapChunk.Charted));
        }
    }

    public void Remember(Vector2i cell, MarchMapTile terrain) => Write(cell, (byte) terrain);

    private void Write(Vector2i cell, byte value)
    {
        var index = Index(cell);
        if (!Pages.TryGetValue(index, out var page))
            Pages.Add(index, page = new Page());
        ref var previous = ref page.Cells[Offset(cell)];
        // A chart fills gaps only. Direct observation supersedes it even for identical terrain.
        if (previous == value || previous != 0 && MarchMapChunk.IsCharted(value))
            return;

        previous = value;
        page.Revision = ++Revision;
    }

    public void Clear()
    {
        Pages.Clear();
        Markers.Clear();
        Portals.Clear();
    }
}

/// <summary>Follows an expedition member across lives. Only an open map receives terrain.</summary>
public sealed class MarchNavigator
{
    public int Id;
    public int? Spawn;
    public int? Target = MarchAtlas.ExtractionId;
    public Vector2 Waypoint;
    public Vector2 LastPosition;
    public int? Source;
    public bool Viewing;
    public long Revision { get; private set; }
    private long _sending;
    private readonly PriorityQueue<Vector2i, float> _pending = new();

    public void Close()
    {
        Viewing = false;
        Source = null;
    }

    public void Disconnect()
    {
        Close();
        Revision = 0;
        _pending.Clear();
    }

    // A late joiner should see their surroundings first, even near the end of a long march.
    // Closing the window suspends the batch. Only a reconnect discards the client's cache.
    public const int BatchSize = 48;

    public MarchMapChunk[] Changes(MarchAtlas atlas)
    {
        if (Revision == atlas.Revision)
            return [];

        if (_pending.Count == 0)
        {
            _sending = atlas.Revision;
            var center = LastPosition / MarchMapChunk.Size;
            foreach (var (index, page) in atlas.Pages)
            {
                if (page.Revision > Revision)
                    _pending.Enqueue(index, Vector2.DistanceSquared(center, (Vector2) index + new Vector2(0.5f)));
            }
        }

        var batch = new MarchMapChunk[Math.Min(BatchSize, _pending.Count)];
        for (var i = 0; i < batch.Length; i++)
        {
            var index = _pending.Dequeue();
            batch[i] = new MarchMapChunk(index, (byte[]) atlas.Pages[index].Cells.Clone());
        }
        if (_pending.Count == 0)
            Revision = _sending;
        return batch;
    }
}
