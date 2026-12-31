using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal sealed class MarchHallways(int seed, MarchHallwayClosets settings, MarchGrowth growth)
{
    private readonly Dictionary<Vector2i, (Vector2i Back, int Lanes, double Roll)> _sites = new();

    // The light scan already found a solid backing wall on an original hall tile. Keep a
    // three-tile stretch of unbroken wall and two bypass lanes where the width permits.
    public void Consider(Vector2i at, Vector2i back, MarchPiece piece)
    {
        var width = back.X == 0 ? piece.Height : piece.Width;
        if (at == Vector2i.Zero || width < 2 || width > (back.X == 0 ? piece.Width : piece.Height))
            return;
        var roll = new MarchRandom(unchecked(seed ^ at.X * 73856093 ^ at.Y * 63826361 ^ 0x89341)).Next();
        if (roll >= settings.Chance)
            return;

        var along = new Vector2i(back.Y, back.X);
        var hall = new Box2i(piece.X, piece.Y, piece.X + piece.Width - 1, piece.Y + piece.Height - 1);
        var lanes = width == 2 ? 1 : 2;
        if (!hall.Contains(at - back * lanes - along) || !hall.Contains(at - back * lanes + along) ||
            growth.Tiles.GetValueOrDefault(at + back - along, -1) != 0 ||
            growth.Tiles.GetValueOrDefault(at + back + along, -1) != 0)
            return;
        _sites.Add(at, (back, lanes, roll));
    }

    public void Place(Vector2i center, Box2i bounds, StructurePlan plan, HashSet<Vector2i> occupied)
    {
        foreach (var (at, (back, lanes, roll)) in _sites)
        {
            if (bounds.Contains(at) && Clear(at, back, lanes, roll))
                plan.Fixtures.Add(at - center, Pick(at));
        }

        EntProtoId Pick(Vector2i at)
        {
            // Competing sites favor low rolls. Use an independent draw for the contents.
            var total = 0.0;
            foreach (var weight in settings.Fixtures.Values)
                total += weight;
            var roll = new MarchRandom(unchecked(seed ^ at.X * 83492791 ^ at.Y * 19349663 ^ 0x9de56)).Next() * total;
            foreach (var (fixture, weight) in settings.Fixtures)
            {
                roll -= weight;
                if (roll < 0)
                    return fixture;
            }
            throw new System.InvalidOperationException("Empty hallway closet pool.");
        }

        bool Clear(Vector2i at, Vector2i back, int lanes, double roll)
        {
            // The light scan extends at least two tiles beyond every section. Compare rolls,
            // not already placed fixtures, so even opposite edges agree on the winner.
            for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
            {
                var other = at + new Vector2i(x, y);
                if (other != at && _sites.TryGetValue(other, out var neighbor) && neighbor.Roll <= roll)
                    return false;
            }
            var along = new Vector2i(back.Y, back.X);
            for (var i = -1; i <= 1; i++)
            for (var depth = 0; depth <= lanes; depth++)
            {
                if (occupied.Contains(at + along * i - back * depth))
                    return false;
            }
            return true;
        }
    }
}
