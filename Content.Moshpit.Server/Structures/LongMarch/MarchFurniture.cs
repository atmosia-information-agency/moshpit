using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Structures;
using Content.Shared.Maps;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.Structures.LongMarch;

internal sealed class MarchBay(MarchRoomUse use, Vector2i origin, Vector2i size)
{
    public readonly Dictionary<Vector2i, (EntProtoId Entity, Angle Rotation)> Props = new();
    public IReadOnlyList<(Vector2i At, EntProtoId Entity)> Utilities = [];
    public MarchCircuit? Circuit;
    public Box2i? Rug;

    public ProtoId<ContentTileDefinition> Floor(Vector2i at)
    {
        var p = at - origin;
        var edge = p.X == 0 || p.Y == 0 || p.X == size.X - 1 || p.Y == size.Y - 1;
        var accent = use.Pattern switch
        {
            MarchFloorPattern.Edge => edge,
            MarchFloorPattern.Inset => !edge,
            MarchFloorPattern.Aisle => size.X > size.Y ? p.Y == size.Y / 2 : p.X == size.X / 2,
            MarchFloorPattern.Rug => Rug?.Contains(at) == true,
            _ => false,
        };
        return accent ? use.Accent : use.Floor;
    }
}

internal sealed class MarchFurniture(
    int seed,
    MarchFurnishing settings,
    StructurePrototype layout,
    IPrototypeManager prototypes,
    IComponentFactory factory,
    MarchPowerPrototype? power)
{
    private static readonly Vector2i[] Directions = [Vector2i.Right, Vector2i.Up, Vector2i.Left, Vector2i.Down];

    private readonly Dictionary<EntProtoId, Vector2> _entryOffsets = new();

    // Both sides of an internal boundary are aisles. They share an empty result with
    // reclaimed wall tiles outside the piece.
    public Vector2i Bay(MarchPiece piece, Vector2i cell) => Bounds(piece, cell).Offset;

    private (Vector2i Offset, Vector2i Size) Bounds(MarchPiece piece, Vector2i cell)
    {
        var x = cell.X - piece.X;
        var y = cell.Y - piece.Y;
        if (piece.Theme < 0 || x < 0 || x >= piece.Width || y < 0 || y >= piece.Height)
            return (Vector2i.DownLeft, Vector2i.Zero);

        var (left, right) = Span(piece.Width, x);
        var (bottom, top) = Span(piece.Height, y);
        if (x == left && left > 0 || x == right - 1 && right < piece.Width ||
            y == bottom && bottom > 0 || y == top - 1 && top < piece.Height)
            return (Vector2i.DownLeft, Vector2i.Zero);

        return (new Vector2i(left, bottom), new Vector2i(right - left, top - bottom));
    }

    // Invert Room Lab's floor(i * size) boundaries without walking a potentially enormous room.
    private (int Start, int End) Span(int length, int offset)
    {
        var count = Math.Max(1, (int) Math.Floor((double) length / settings.BaySize + 0.5));
        var size = (double) length / count;
        var i = (int) (offset / size);
        if (i + 1 < count && (int) ((i + 1) * size) <= offset)
            i++;
        return ((int) (i * size), i + 1 == count ? length : (int) ((i + 1) * size));
    }

    // Nearby bays share a preference, but can roll the same or different uses independently.
    // Interpolate the four neighboring votes so a district never ends on a section boundary.
    private MarchRoomUse Choose(RoomTheme theme, Vector2i at)
    {
        var uses = settings.Uses[theme];
        var x = (double) at.X / settings.BiasSpan;
        var y = (double) at.Y / settings.BiasSpan;
        var left = (int) Math.Floor(x);
        var bottom = (int) Math.Floor(y);
        var u = x - left;
        var v = y - bottom;
        var salt = unchecked(seed ^ (int) theme * 83492791 ^ 0x7ab41);
        var weights = new double[uses.Length];
        var total = 0.0;
        for (var i = 0; i < uses.Length; i++)
        {
            weights[i] = uses[i].Weight;
            total += weights[i];
        }
        Vote(left, bottom, (1 - u) * (1 - v));
        Vote(left + 1, bottom, u * (1 - v));
        Vote(left, bottom + 1, (1 - u) * v);
        Vote(left + 1, bottom + 1, u * v);
        var roll = new MarchRandom(unchecked(salt ^ at.X * 19349663 ^ at.Y * 73856093 ^ 0x721)).Next() * total;
        for (var i = 0; i < uses.Length; i++)
        {
            roll -= weights[i];
            if (roll < 0)
                return uses[i];
        }
        return uses[^1];

        void Vote(int i, int j, double influence)
        {
            var rng = new MarchRandom(unchecked(salt ^ i * 73856093 ^ j * 19349663));
            var preferred = (int) (rng.Next() * uses.Length);
            var extra = uses[preferred].Weight * (settings.LocalWeight - 1) * influence;
            weights[preferred] += extra;
            total += extra;
        }
    }

    public MarchBay Furnish(MarchGrowth growth, int id, Vector2i cell)
    {
        var piece = growth.Piece(id);
        var (offset, size) = Bounds(piece, cell);
        var origin = new Vector2i(piece.X, piece.Y) + offset;
        var theme = layout.Rooms[piece.Theme].Theme;
        var use = Choose(theme, origin + size / 2);
        var bay = new MarchBay(use, origin, size);
        var cells = new List<Vector2i>(size.X * size.Y);
        for (var y = origin.Y; y < origin.Y + size.Y; y++)
        for (var x = origin.X; x < origin.X + size.X; x++)
        {
            var at = new Vector2i(x, y);
            if (growth.Tiles.TryGetValue(at, out var owner) && owner == id && !growth.IsSeam(at))
                cells.Add(at);
        }
        if (cells.Count >= 4)
            Arrange(growth, cells, use, bay);

        if (power != null && bay.Props.Count > 0)
            bay.Utilities = MarchPower.Place(power, seed, theme, bay, origin, size, use.Fabrication, growth, id);
        return bay;
    }

    private void Arrange(MarchGrowth growth, List<Vector2i> cells, MarchRoomUse use, MarchBay bay)
    {
        var props = bay.Props;
        var footprint = new HashSet<Vector2i>(cells);
        var usable = new List<Vector2i>(cells.Count);
        foreach (var at in cells)
        {
            if (at == Vector2i.Zero)
                continue;
            // Only a known solid wall lets furniture touch a bay edge. Leave door approaches,
            // seams and the undrawn part of a wing open to foot traffic.
            var clear = true;
            foreach (var dir in Directions)
            {
                var next = at + dir;
                if (footprint.Contains(next) || growth.Tiles.TryGetValue(next, out var neighbor) && neighbor == 0)
                    continue;
                clear = false;
                break;
            }
            if (clear)
                usable.Add(at);
        }
        if (usable.Count == 0)
            return;

        var random = new MarchRandom(unchecked(seed + cells[0].X * 73856093 + cells[0].Y * 19349663));
        int Pick(int count) => (int) (random.Next() * count);

        var target = (int) Math.Floor(cells.Count * use.Density + 0.5);
        var facing = Pick(4);
        var allowed = new HashSet<Vector2i>(usable);
        var added = new List<Vector2i>();
        var seen = new HashSet<Vector2i>(cells.Count);
        var pending = new Stack<Vector2i>();

        if (use.LargeLayouts is { Length: > 0 } large &&
            target >= settings.LargeThreshold && random.Next() < settings.LargeChance)
        {
            var group = prototypes.Index(large[Pick(large.Length)]);
            if (group.Props.Length <= target + 2)
                Place(group.Props, 48);
        }

        // A single helm, altar or sleeping alcove gives even a small office its identity.
        if (props.Count == 0 && use.Centerpiece is { } centerpiece)
        {
            var group = prototypes.Index(centerpiece);
            if (group.Props.Length <= target + 2)
                Place(group.Props, 48);
        }

        var layouts = use.Layouts;
        if (use.Banks && props.Count == 0 && layouts.Length > 0 &&
            target >= settings.BankThreshold && random.Next() < settings.BankChance)
        {
            var group = prototypes.Index(layouts[Pick(layouts.Length)]);
            for (var copies = Math.Min(4, target / group.Props.Length); copies >= 2; copies--)
            {
                if (Place(Bank(group, copies), 36))
                    break;
            }
        }

        while (layouts.Length > 0 && props.Count < target - 1)
        {
            var first = Pick(layouts.Length);
            var before = props.Count;
            for (var i = 0; i < layouts.Length; i++)
            {
                var group = prototypes.Index(layouts[(first + i) % layouts.Length]);
                if (props.Count + group.Props.Length > target + 1)
                    continue;
                if (Place(group.Props, 16, random.Next() < settings.AlignChance ? facing : null))
                    break;
            }
            if (props.Count == before)
                break;
        }

        while (use.Fixtures.Length > 0 && props.Count < target)
        {
            var fixture = use.Fixtures[Pick(use.Fixtures.Length)];
            if (!Place([new ArrangementProp { Entity = fixture }], 8))
                break;
        }

        bool Place(ArrangementProp[] group, int attempts, int? fixedFacing = null)
        {
            var wallTrials = random.Next() < use.WallBias ? attempts / 2 : 0;
            for (var trial = 0; trial < attempts; trial++)
            {
                var rotation = fixedFacing ?? Pick(4);
                var anchor = usable[Pick(usable.Count)];
                var right = Directions[rotation];
                var up = Directions[(rotation + 1) % 4];
                if (trial < wallTrials)
                {
                    var depth = 0;
                    foreach (var part in group)
                        depth = Math.Max(depth, part.Offset.Y);
                    var wall = anchor + up * (depth + 1);
                    while (allowed.Contains(wall))
                        wall += up;
                    if (!growth.Tiles.TryGetValue(wall, out var owner) || owner != 0)
                        continue;
                    anchor = wall - up * (depth + 1);
                }
                added.Clear();
                foreach (var part in group)
                {
                    var at = anchor + right * part.Offset.X + up * part.Offset.Y;
                    if (!allowed.Contains(at) || props.ContainsKey(at))
                        break;
                    props.Add(at, (part.Entity, Angle.FromDegrees(90 * ((part.Facing + rotation) % 4))));
                    added.Add(at);
                }
                if (added.Count == group.Length && Connected())
                {
                    if (use.Pattern == MarchFloorPattern.Rug && bay.Rug == null)
                    {
                        var min = added[0];
                        var max = min;
                        foreach (var at in added)
                        {
                            min = Vector2i.ComponentMin(min, at);
                            max = Vector2i.ComponentMax(max, at);
                        }
                        bay.Rug = new Box2i(min - Vector2i.One, max + Vector2i.One);
                    }
                    return true;
                }
                foreach (var at in added)
                    props.Remove(at);
            }
            return false;
        }

        // Treat every prop as solid. Connecting all remaining floor in each bay also connects
        // the reserved aisles and all approaches without a room-wide flood fill.
        bool Connected()
        {
            seen.Clear();
            foreach (var at in cells)
            {
                if (props.ContainsKey(at))
                    continue;
                pending.Push(at);
                break;
            }
            while (pending.TryPop(out var at))
            {
                if (!footprint.Contains(at) || props.ContainsKey(at) || !seen.Add(at))
                    continue;
                foreach (var dir in Directions)
                    pending.Push(at + dir);
            }
            if (seen.Count == 0 || seen.Count + props.Count != cells.Count)
                return false;

            // Later placements must leave earlier fixtures usable. Drawers such as a morgue
            // open onto a specific tile, rotated with the entire arrangement.
            foreach (var (at, prop) in props)
            {
                if (!_entryOffsets.TryGetValue(prop.Entity, out var offset))
                {
                    offset = prototypes.Index(prop.Entity).TryComp<EntityStorageComponent>(out var storage, factory)
                        ? storage.EnteringOffset : Vector2.Zero;
                    _entryOffsets.Add(prop.Entity, offset);
                }
                if (offset != Vector2.Zero)
                {
                    if (!seen.Contains(at + (Vector2i) prop.Rotation.RotateVec(offset).Rounded()))
                        return false;
                }
                else if (!seen.Contains(at + Vector2i.Up) && !seen.Contains(at + Vector2i.Down) &&
                         !seen.Contains(at + Vector2i.Left) && !seen.Contains(at + Vector2i.Right))
                    return false;
            }
            return true;
        }
    }

    // Four units make a square. Smaller banks repeat along their short axis with a walking lane.
    private static ArrangementProp[] Bank(RoomArrangementPrototype group, int copies)
    {
        var columns = copies == 4 ? 2 : group.Size.X <= group.Size.Y ? copies : 1;
        var bank = new ArrangementProp[group.Props.Length * copies];
        var index = 0;
        for (var i = 0; i < copies; i++)
        {
            var shift = new Vector2i(i % columns, i / columns) * (group.Size + Vector2i.One);
            foreach (var part in group.Props)
            {
                bank[index++] = new ArrangementProp
                {
                    Entity = part.Entity,
                    Facing = part.Facing,
                    Offset = part.Offset + shift,
                };
            }
        }
        return bank;
    }
}
