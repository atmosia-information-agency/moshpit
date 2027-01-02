using System;
using System.Collections.Generic;
using Content.Moshpit.Shared.Structures;
using Robust.Shared.Maths;
using Robust.Shared.Physics;

namespace Content.Moshpit.Server.Structures.LongMarch;

/// <summary>
/// A single connected plan. Each piece reserves its full rectangle, but only draws tiles and
/// exposes new faces near the growth front. Positive tile IDs always refer to the original pieces.
/// </summary>
internal sealed partial class MarchGrowth
{
    private const int Wall = 0;
    private const int Opening = -2;
    private const int BranchLead = 64;
    private static readonly Vector2i[] Axes = [Vector2i.Right, Vector2i.Up, Vector2i.Left, Vector2i.Down];

    private readonly record struct Room(MarchPiece Piece, MarchConnection Connection, Vector2i Entrance, int Parent, bool District = false);
    private readonly record struct Face(Vector2i At, int Dir);
    private readonly record struct Obstacle(int Near, int Low, int High);

    private readonly int _seed;
    private readonly int _minRoom;
    private readonly StructurePrototype _layout;
    private readonly MarchArchitecture _settings;
    public MarchFields Fields { get; }
    private readonly MarchRandom _random;
    private readonly MarchRandom _deal;
    private readonly MarchRandom _links;
    private readonly int[] _deck;
    private int _remaining;

    private readonly List<Room> _rooms = [default]; // One-based IDs; zero means no parent.
    private readonly DynamicTree<int> _obstacleIndex;
    private readonly MarchTiles _tiles = new();
    private readonly HashSet<Vector2i> _seams = new();
    private readonly Dictionary<int, List<Face>> _front = new();
    private readonly List<int> _deferred = new();
    private int _extent = 96;

    // Scratch for a single fit and draw. First contact order determines the shortcut draws.
    private readonly List<Obstacle> _obstacles = new();
    private readonly OrderedDictionary<int, List<Vector2i>> _joins = new();
    private readonly List<Vector2i> _added = new();
    private readonly Queue<Vector2i> _check = new();

    public int Radius { get; private set; }
    public MarchTiles Tiles => _tiles;
    public MarchPiece Piece(int id) => _rooms[id].Piece;
    public bool IsSeam(Vector2i at) => _seams.Contains(at);

    public double HallChance(Vector2i cell) => Fields.HallChance(cell);

    public double WindowChance(Vector2i first, Vector2i along, Vector2i across)
    {
        // Both panes share the average of their neighboring floors. Openings have no owner.
        var total = 0.0;
        var count = 0;
        ReadOnlySpan<Vector2i> neighbors =
            [first - across, first + across, first + along - across, first + along + across];
        foreach (var cell in neighbors)
        {
            var owner = Tile(cell);
            if (owner <= 0)
                continue;
            total += _rooms[owner].Connection.WindowChance;
            count++;
        }
        return count == 0 ? 0 : total / count;
    }

    public MarchGrowth(int seed, MarchArchitecture settings, StructurePrototype layout)
    {
        _obstacleIndex = new DynamicTree<int>((in int id) =>
        {
            var p = Piece(id);
            return new Box2(p.X - 1, p.Y - 1, p.X + p.Width, p.Y + p.Height);
        });
        _seed = seed;
        _layout = layout;
        _settings = settings;
        _minRoom = layout.MinRoom;
        Fields = new MarchFields(seed, settings, layout);
        _random = new MarchRandom(seed);
        _deal = new MarchRandom(seed ^ 0x41873);
        _links = new MarchRandom(seed ^ 0xa2b00);
        _deck = new int[layout.Rooms.Length];

        var initial = Fields.Initial();
        var width = initial.Across;
        var height = initial.Depth;
        Build(-width / 2, -height / 2, width, height, initial, default, 0);
    }

    /// <summary>Advance through the inclusive radius, charging each popped face, even a stale one.</summary>
    public void Grow(int limit, int attempts)
    {
        while (Radius <= limit && attempts > 0)
        {
            if (Radius + BranchLead + 6 >= _extent)
            {
                var previous = _extent;
                _extent += 64;
                _deferred.RemoveAll(id => Draw(id, previous));
            }

            if (!_front.TryGetValue(Radius, out var faces) || faces.Count == 0)
            {
                _front.Remove(Radius);
                Radius++;
                continue;
            }

            var index = (int) (_random.Next() * faces.Count);
            var face = faces[index];
            faces[index] = faces[^1];
            faces.RemoveAt(faces.Count - 1);
            attempts--;
            if (!_tiles.ContainsKey(face.At))
                Extend(face);
        }
    }

    private void Expose(Vector2i at, int dir, MarchPiece piece)
    {
        if (_tiles.ContainsKey(at))
            return;

        // Occasionally give a branch a head start so long rooms can also grow across the front.
        var delay = piece.Role != MarchRole.None && PreferredFace(piece, at, dir) ? -BranchLead :
            _random.Next() < 0.2 ? -_random.Next() * BranchLead : _random.Next() * 6;
        var distance = Math.Sqrt((double) at.X * at.X + (double) at.Y * at.Y);
        var bin = Math.Max(Radius, (int) Math.Floor(distance + delay - (piece.Theme < 0 ? 3 : 0)));
        if (!_front.TryGetValue(bin, out var faces))
            _front.Add(bin, faces = new List<Face>());
        faces.Add(new Face(at, dir));
    }

    private void Extend(Face face)
    {
        var (at, dir) = face;
        var forward = Axes[dir];
        var side = Axes[(dir + 1) % 4];
        var parent = _tiles[at - forward * 2];
        var local = Fields.At(at);
        if (local.Style is MarchStyle.Walled or MarchStyle.Open && _settings.Districts is { } districts &&
            TryDistrict(at, forward, side, parent, local, districts))
            return;

        var proposal = Fields.Propose(at.X, at.Y, dir, Piece(parent), _random, local);
        var (start, span, length) = Fit(at, forward, side, proposal);
        var a = at + side * start;
        var b = a + forward * (length - 1) + side * (span - 1);
        var origin = Vector2i.ComponentMin(a, b);
        var size = Vector2i.ComponentMax(a, b) - origin + Vector2i.One;
        Build(origin.X, origin.Y, size.X, size.Y, proposal, at - forward, parent);
    }

    // Project occupied intervals onto the face. Inside the drawn area small proposals can
    // find the same constraints by stopping at the first occupied tile of each column.
    private void FindObstacles(Vector2i at, Vector2i forward, Vector2i side, int width, int depth)
    {
        _obstacles.Clear();
        if (MaxAxis(at) + Math.Max(width, depth) <= _extent && 8L * width * depth < _rooms.Count)
        {
            for (var offset = 1 - width; offset < width; offset++)
            {
                var cell = at + side * offset;
                for (var near = 0; near < depth; near++, cell += forward)
                {
                    if (!_tiles.ContainsKey(cell))
                        continue;
                    _obstacles.Add(new Obstacle(near, offset, offset));
                    break;
                }
            }
            return;
        }

        FindReservedRooms(at, forward, side, width, depth);
    }

    // Include each rectangle's perimeter, even if its far end hasn't been drawn yet.
    private void FindReservedRooms(Vector2i at, Vector2i forward, Vector2i side, int width, int depth)
    {
        var a = at - side * (width - 1);
        var b = at + side * (width - 1) + forward * (depth - 1);
        var bounds = new Box2(Vector2i.ComponentMin(a, b), Vector2i.ComponentMax(a, b));
        _obstacleIndex.QueryAabb((in int id) =>
        {
            var room = Piece(id);
            var left = room.X - 1 - at.X;
            var right = room.X + room.Width - at.X;
            var bottom = room.Y - 1 - at.Y;
            var top = room.Y + room.Height - at.Y;
            int Project(Vector2i axis) => axis.X switch
            {
                1 => left,
                -1 => -right,
                _ => axis.Y == 1 ? bottom : -top,
            };

            var near = Project(forward);
            if (near >= depth || near + (forward.X != 0 ? room.Width : room.Height) + 1 < 0)
                return true;

            var low = Project(side);
            var high = low + (side.X != 0 ? room.Width : room.Height) + 1;
            if (low < width && high > -width)
                _obstacles.Add(new Obstacle(near, low, high));
            return true;
        }, bounds, approx: true);
    }

    private (int Start, int Span, int Length) Fit(Vector2i at, Vector2i forward, Vector2i side, MarchProposal proposal)
    {
        var width = proposal.Across;
        var depth = proposal.Depth;
        var minimum = proposal.MinRoom > 0 ? proposal.MinRoom : _minRoom;
        FindObstacles(at, forward, side, width, depth);
        _obstacles.Sort(static (a, b) => a.Near.CompareTo(b.Near));

        var left = 1 - width;
        var right = width - 1;
        var best = 0L;
        (int Start, int Span, int Length) fit = default;
        void Consider(int length)
        {
            var span = Math.Min(width, right - left + 1);
            var score = (long) span * length;
            // Prefer a usable room over any fit that would turn it into a hall.
            if (!proposal.Hall && span >= minimum && length >= minimum)
                score += (long) width * depth;
            if (score <= best)
                return;
            best = score;
            fit = (Math.Clamp(proposal.Start, left, right - span + 1), span, length);
        }

        // Between consecutive obstacles the interval containing the entrance never shrinks.
        foreach (var obstacle in _obstacles)
        {
            if (obstacle.Near > 0)
                Consider(obstacle.Near);
            if (obstacle.High < 0)
                left = Math.Max(left, obstacle.High + 1);
            else if (obstacle.Low > 0)
                right = Math.Min(right, obstacle.Low - 1);
            else
                return fit;
        }
        Consider(depth);
        return fit;
    }

    private int DealTheme()
    {
        if (_remaining == 0)
        {
            _remaining = _deck.Length;
            for (var i = 0; i < _deck.Length; i++)
                _deck[i] = i;
            for (var i = _deck.Length - 1; i > 0; i--)
            {
                var j = (int) (_deal.Next() * (i + 1));
                (_deck[i], _deck[j]) = (_deck[j], _deck[i]);
            }
        }
        return _deck[--_remaining];
    }

    private void Build(int x, int y, int width, int height, MarchProposal proposal, Vector2i entrance, int parent,
        StructurePlan? district = null)
    {
        var theme = -1;
        var minimum = proposal.MinRoom > 0 ? proposal.MinRoom : _minRoom;
        if (!proposal.Hall && (parent == 0 || width >= minimum && height >= minimum))
        {
            // Even a regional override consumes the next card in the shuffled deck.
            var card = DealTheme();
            theme = proposal.PickTheme?.Invoke(x, y) ?? card;
        }
        // A room squeezed into a corridor cannot start another row of bays.
        var role = theme < 0 && !proposal.Hall ? MarchRole.None : proposal.Role;
        var piece = new MarchPiece(x, y, width, height, theme, proposal.Style, role, proposal.Pitch);
        var id = _rooms.Count;
        _rooms.Add(new Room(piece, proposal.Connection, entrance, parent, district != null));
        if (district != null)
            ImportDistrict(id, piece, district);
        _obstacleIndex.Add(id);
        if (!Draw(id, -1))
            _deferred.Add(id);
    }

    private static int MaxAxis(Vector2i at) => Math.Max(Math.Abs(at.X), Math.Abs(at.Y));
    private int Tile(Vector2i at) => _tiles[at];

    // Draw only the new band of floor. Revisit old walls in perimeter order for cleanup,
    // but expose each face once, when we can also see the cell just beyond it.
    private bool Draw(int id, int previous)
    {
        var room = _rooms[id];
        var piece = room.Piece;
        var (x, y, width, height) = (piece.X, piece.Y, piece.Width, piece.Height);
        var interior = room.District ? _interiors[id] : null;
        var right = x + width;
        var top = y + height;
        var x0 = Math.Max(x, -_extent);
        var y0 = Math.Max(y, -_extent);
        var x1 = Math.Min(right - 1, _extent);
        var y1 = Math.Min(top - 1, _extent);
        for (var j = y0; j <= y1; j++)
        for (var i = x0; i <= x1; i++)
        {
            if (Math.Abs(j) <= previous && Math.Abs(i) <= previous)
            {
                i = previous;
                continue;
            }
            _tiles[new Vector2i(i, j)] = interior?[(j - y) * width + i - x] ?? id;
        }

        _joins.Clear();
        _added.Clear();
        void Edge(Vector2i cell, int? dir)
        {
            var distance = MaxAxis(cell);
            if (distance > _extent)
                return;
            if (_tiles.TryAdd(cell, Wall))
                _added.Add(cell);
            else if (Tile(cell) == Wall)
                _check.Enqueue(cell);

            if (dir is not { } direction || distance >= _extent || distance < previous)
                return;
            var neighbor = cell + Axes[direction];
            var other = Tile(neighbor);
            if (other > 0 && !IsSeam(neighbor))
            {
                if (!_joins.TryGetValue(other, out var choices))
                    _joins.Add(other, choices = new List<Vector2i>());
                choices.Add(cell);
            }
            Expose(neighbor, direction, piece);
        }

        for (var i = Math.Max(x - 1, -_extent); i <= Math.Min(right, _extent); i++)
        {
            var corner = i < x || i == right;
            Edge(new Vector2i(i, y - 1), corner ? null : 3);
            Edge(new Vector2i(i, top), corner ? null : 1);
        }
        for (var j = y0; j <= y1; j++)
        {
            Edge(new Vector2i(x - 1, j), 2);
            Edge(new Vector2i(right, j), 0);
        }

        if (_settings.Mix != null)
        {
            CloseVoid(new Vector2i(x - 1, y - 1));
            CloseVoid(new Vector2i(x - 1, top));
            CloseVoid(new Vector2i(right, y - 1));
            CloseVoid(new Vector2i(right, top));
        }
        if (previous < 0 && room.Parent != 0 && MaxAxis(room.Entrance) <= _extent)
        {
            // A prior corner cut may have given this tile to an older room.
            _seams.Remove(room.Entrance);
            Open(room.Entrance, Opening);
        }
        foreach (var (other, choices) in _joins)
            Connect(id, other, choices);

        ThinWalls(id);
        CutCorner(new Vector2i(x - 1, y - 1));
        CutCorner(new Vector2i(x - 1, top));
        CutCorner(new Vector2i(right, y - 1));
        CutCorner(new Vector2i(right, top));
        while (_check.TryDequeue(out var wall))
        {
            if (Tile(wall) == Wall && Reclaim(wall) is { } owner)
                Open(wall, owner);
        }
        var complete = x - 1 > -_extent && right < _extent && y - 1 > -_extent && top < _extent;
        if (complete && room.District)
            _interiors.Remove(id);
        return complete;
    }

    // Four offset corners can close around an undrawn tile. Leave it to the queue
    // if any original face can reach it, otherwise finish the wall before thinning.
    private void CloseVoid(Vector2i corner)
    {
        if (MaxAxis(corner) >= _extent)
            return;
        foreach (var step in Axes)
        {
            var cell = corner + step;
            if (_tiles.ContainsKey(cell))
                continue;
            var enclosed = true;
            foreach (var axis in Axes)
            {
                var source = cell + axis * 2;
                if (!_tiles.ContainsKey(cell + axis) || Tile(source) > 0 && !IsSeam(source))
                {
                    enclosed = false;
                    break;
                }
            }
            if (!enclosed)
                continue;
            _tiles[cell] = Wall;
            _added.Add(cell);
            _check.Enqueue(cell);
        }
    }

    private void Open(Vector2i cell, int owner)
    {
        if (owner > 0)
            _seams.Add(cell);
        _tiles[cell] = owner;
        foreach (var step in Axes)
        {
            if (Tile(cell + step) == Wall)
                _check.Enqueue(cell + step);
        }
    }

    // Each original pair gets the same roll on deferred edges and during wall cleanup.
    private double PairRoll(int a, int b, int salt = 0)
    {
        unchecked
        {
            var pair = (uint) Math.Min(a, b) * 0x9e3779b1u ^ (uint) Math.Max(a, b) * 0x85ebca77u;
            return new MarchRandom(_seed ^ (int) pair ^ salt).Next() * 100;
        }
    }

    private bool CanJoin(int a, int b)
    {
        if (Piece(a).Theme != Piece(b).Theme)
            return false;
        var chance = (_rooms[a].Connection.MergeChance + _rooms[b].Connection.MergeChance) / 2;
        if (Piece(a).Theme < 0)
        {
            if (Piece(a).Style == MarchStyle.Open && Piece(b).Style == MarchStyle.Open)
                return true;
            var removal = (_rooms[a].Connection.OpenHalls + _rooms[b].Connection.OpenHalls) / 2;
            chance += removal * (removal > 0 ? 100 - chance : chance);
        }
        return chance == 100 || chance > 0 && PairRoll(a, b) < chance;
    }

    private void Connect(int id, int other, List<Vector2i> choices)
    {
        var room = _rooms[id];
        var neighbor = _rooms[other];
        // Both draws are mandatory, even if we will merge or already have an entrance.
        var shortcut = _links.Next() * 100 < (room.Connection.LoopChance + neighbor.Connection.LoopChance) / 2;
        var door = choices[(int) (_links.Next() * choices.Count)];
        if (CanJoin(id, other))
        {
            foreach (var cell in choices)
            {
                if (!IsSeam(cell))
                    Open(cell, id);
            }
            return;
        }

        if (shortcut && other != room.Parent && Tile(door) == Wall && !Borders(door, Opening))
            Open(door, Opening);
        if (room.Piece.Theme == -1 && neighbor.Piece.Theme == -1 && !room.District && !neighbor.District)
        {
            var spacing = (room.Connection.CrossingSpacing + neighbor.Connection.CrossingSpacing + 1) / 2;
            if (spacing > 0)
                CrossHalls(room.Piece, neighbor.Piece, choices, spacing);
            WidenPassage(id, other);
        }
    }

    private void CrossHalls(MarchPiece a, MarchPiece b, List<Vector2i> choices, int spacing)
    {
        // Only cut long sides facing each other. Use the complete overlap for the ends,
        // even when a deferred rectangle has only exposed part of this divider so far.
        var horizontal = a.Width > a.Height;
        if (a.Width == a.Height || b.Width == b.Height || horizontal != (b.Width > b.Height))
            return;
        var first = horizontal ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
        var end = horizontal ? Math.Min(a.X + a.Width, b.X + b.Width) : Math.Min(a.Y + a.Height, b.Y + b.Height);
        foreach (var cell in choices)
        {
            var along = horizontal ? cell.X : cell.Y;
            if (along > first && along < end - 1 && Fields.Crossing(cell, horizontal, spacing) &&
                Tile(cell) == Wall && !Borders(cell, Opening))
                Open(cell, Opening);
        }
    }

    private void WidenPassage(int id, int other)
    {
        var a = Piece(id);
        var b = Piece(other);
        var vertical = a.X + a.Width < b.X || b.X + b.Width < a.X;
        var ratio = vertical
            ? Math.Max((double) a.Width / a.Height, (double) b.Width / b.Height)
            : Math.Max((double) a.Height / a.Width, (double) b.Height / b.Width);
        if (ratio <= 1)
            return;
        var chance = (_rooms[id].Connection.WideChance + _rooms[other].Connection.WideChance) / 2;
        if (PairRoll(id, other, 0x3c6ef372) >= chance * (Math.Min(5, ratio) - 1) / 4)
            return;

        // Check the whole drawn portion of this end, including any earlier entrance.
        var x = Math.Max(a.X, b.X);
        var y = Math.Max(a.Y, b.Y);
        var first = Math.Max(-_extent, vertical ? y : x);
        var end = Math.Min(_extent + 1, vertical
            ? Math.Min(a.Y + a.Height, b.Y + b.Height)
            : Math.Min(a.X + a.Width, b.X + b.Width));
        Vector2i Cell(int i) => vertical ? new Vector2i(x - 1, i) : new Vector2i(i, y - 1);
        for (var i = first; i < end; i++)
        {
            if (Tile(Cell(i)) != Opening)
                continue;
            for (var j = first; j < end; j++)
            {
                if (Tile(Cell(j)) == Wall)
                    Open(Cell(j), Opening);
            }
            break;
        }
    }

    private bool Borders(Vector2i cell, int kind)
    {
        foreach (var step in Axes)
        {
            if (Tile(cell + step) == kind)
                return true;
        }
        return false;
    }

    private bool WallSquare(Vector2i cell, int dx, int dy) =>
        Tile(cell + new Vector2i(dx, 0)) == Wall && Tile(cell + new Vector2i(0, dy)) == Wall &&
        Tile(cell + new Vector2i(dx, dy)) == Wall;

    // Decide the entire strip before opening any tile, so a parallel row collapses together.
    private void ThinWalls(int id)
    {
        _added.RemoveAll(cell => Tile(cell) != Wall ||
            !(WallSquare(cell, -1, -1) || WallSquare(cell, -1, 1) ||
              WallSquare(cell, 1, -1) || WallSquare(cell, 1, 1)) || !Borders(cell, id));
        foreach (var cell in _added)
            Open(cell, id);
    }

    private void CutCorner(Vector2i corner)
    {
        for (var dx = -1; dx <= 1; dx += 2)
        for (var dy = -1; dy <= 1; dy += 2)
        {
            if (Tile(corner) != Wall)
                return;
            if (!WallSquare(corner, dx, dy))
                continue;
            CutFirstBorderingFloor([corner, corner + new Vector2i(dx, 0),
                corner + new Vector2i(0, dy), corner + new Vector2i(dx, dy)]);
        }
    }

    private void CutFirstBorderingFloor(ReadOnlySpan<Vector2i> block)
    {
        foreach (var cell in block)
        foreach (var step in Axes)
        {
            var owner = Tile(cell + step);
            if (owner <= 0)
                continue;
            Open(cell, owner);
            return;
        }
    }

    private int? Reclaim(Vector2i wall)
    {
        var owner = 0;
        var firstWall = Vector2i.Zero;
        var protectedEdge = false;
        foreach (var step in Axes)
        {
            var other = Tile(wall + step);
            if (other == Wall)
            {
                // Leave corners intact. Only straight dividers, tips and posts can go.
                if (firstWall != Vector2i.Zero && firstWall != -step)
                    return null;
                firstWall = step;
            }
            else if (other > 0)
            {
                if (owner != 0 && owner != other && !CanJoin(owner, other))
                    protectedEdge = true;
                owner = other;
            }
            else if (other == Opening)
                protectedEdge = true;
            else
                return null; // Hold the perimeter until both sides are known.
        }
        if (firstWall == Vector2i.Zero && protectedEdge)
            return owner == 0 ? Opening : owner;
        return owner == 0 || protectedEdge ? null : owner;
    }
}
