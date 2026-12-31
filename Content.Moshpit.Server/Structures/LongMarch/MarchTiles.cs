using System;
using System.Collections.Generic;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>Dense blocks of tile owners. Growing a long route never recopies the entire floor plan.</summary>
public sealed class MarchTiles
{
    private const int Missing = -1; // Zero is a wall and -2 is an opening.
    private const int Shift = 6;
    private const int Size = 1 << Shift;
    private const int Mask = Size - 1;
    private readonly Dictionary<Vector2i, int[]> _blocks = new();
    private Vector2i _last;
    private int[]? _block;

    public int this[Vector2i at]
    {
        get => Block(at, false) is { } block ? block[Index(at)] : Missing;
        set => Block(at, true)![Index(at)] = value;
    }

    public bool ContainsKey(Vector2i at) => this[at] != Missing;

    public bool TryGetValue(Vector2i at, out int owner)
    {
        owner = this[at];
        return owner != Missing;
    }

    public bool TryAdd(Vector2i at, int owner)
    {
        ref var slot = ref Block(at, true)![Index(at)];
        if (slot != Missing)
            return false;
        slot = owner;
        return true;
    }

    // Arithmetic shift and masking also give floor division and a positive offset west and south.
    private static int Index(Vector2i at) => (at.Y & Mask) * Size + (at.X & Mask);

    private int[]? Block(Vector2i at, bool create)
    {
        var key = new Vector2i(at.X >> Shift, at.Y >> Shift);
        if (key == _last && _block != null)
            return _block;
        if (!_blocks.TryGetValue(key, out var block))
        {
            if (!create)
                return null;
            block = new int[Size * Size];
            Array.Fill(block, Missing);
            _blocks.Add(key, block);
        }
        _last = key;
        return _block = block;
    }
}
