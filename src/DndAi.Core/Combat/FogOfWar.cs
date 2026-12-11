namespace DndAi.Core.Combat;

/// <summary>How much the players see of a square.</summary>
public enum FogLevel
{
    /// <summary>In sight now: its terrain and whoever is on it.</summary>
    Clear,

    /// <summary>Seen before and out of sight now: its terrain, nobody on it.</summary>
    Explored,

    /// <summary>Never seen, or covered by the DM: nothing.</summary>
    Hidden,
}

/// <summary>Who decides what the players see of the board.</summary>
public enum BoardFogMode
{
    /// <summary>They see the whole board.</summary>
    None,

    /// <summary>What the party sees from where they stand, and what they saw before (a board Claude runs).</summary>
    Sight,

    /// <summary>What the DM did not cover (<see cref="BoardState.Fog"/>, a board a person runs).</summary>
    Manual,
}

/// <summary>What the players see of a board, square by square.</summary>
public sealed class FogView
{
    public const char ClearMark = '.', ExploredMark = '-', HiddenMark = '#';

    /// <summary>A turn of someone the players cannot see: no token has this id, so nobody's turn shows and nobody moves.</summary>
    public const string HiddenTurn = "?";

    /// <summary>Why a player's token cannot go to a square under the fog.</summary>
    public const string HiddenSquare = "No ves esa casilla: está en la niebla. Acercate por donde ves.";

    private readonly FogLevel[] _cells;

    public FogView(int width, int height, FogLevel fill = FogLevel.Clear)
    {
        Width = Math.Clamp(width, 1, GridPos.MaxSize);
        Height = Math.Clamp(height, 1, GridPos.MaxSize);
        _cells = Enumerable.Repeat(fill, Width * Height).ToArray();
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>A square off the board is hidden.</summary>
    public FogLevel At(GridPos pos) =>
        pos.Col >= 0 && pos.Row >= 0 && pos.Col < Width && pos.Row < Height ? _cells[pos.Row * Width + pos.Col] : FogLevel.Hidden;

    internal void Set(GridPos pos, FogLevel level)
    {
        if (pos.Col >= 0 && pos.Row >= 0 && pos.Col < Width && pos.Row < Height)
            _cells[pos.Row * Width + pos.Col] = level;
    }

    /// <summary>Some square is not clear.</summary>
    public bool HasFog => _cells.Any(c => c != FogLevel.Clear);

    /// <summary>The players see the party's tokens always, and anyone else standing on a square in sight.</summary>
    public bool Shows(BoardToken token) => token.Side == TokenSide.Party || token.Squares.Any(s => At(s) == FogLevel.Clear);

    /// <summary>One string per row: '.' in sight, '-' seen before, '#' hidden.</summary>
    public IReadOnlyList<string> ToRows() => Enumerable.Range(0, Height)
        .Select(row => new string(Enumerable.Range(0, Width).Select(col => _cells[row * Width + col] switch
        {
            FogLevel.Explored => ExploredMark,
            FogLevel.Hidden => HiddenMark,
            _ => ClearMark,
        }).ToArray())).ToList();

    /// <summary>The rows of <see cref="ToRows"/> read back for a board of this size; null when there are none. A mark that is missing or unknown is clear.</summary>
    public static FogView? FromRows(IReadOnlyList<string>? rows, int width, int height)
    {
        if (rows is not { Count: > 0 })
            return null;
        var view = new FogView(width, height);
        for (var row = 0; row < Math.Min(rows.Count, view.Height); row++)
        {
            var line = rows[row] ?? "";
            for (var col = 0; col < Math.Min(line.Length, view.Width); col++)
            {
                view._cells[row * view.Width + col] = line[col] switch
                {
                    ExploredMark => FogLevel.Explored,
                    HiddenMark => FogLevel.Hidden,
                    _ => FogLevel.Clear,
                };
            }
        }
        return view;
    }

    /// <summary>
    /// The board as the players get it: no terrain where they have never looked, nobody they cannot see now, and the turn of
    /// someone hidden named by no one (<see cref="HiddenTurn"/>), so it reveals nothing and their tokens wait.
    /// </summary>
    public BoardState Strip(BoardState state)
    {
        var tokens = state.Tokens.Where(Shows).ToList();
        var turn = state.Turn is { } id && !tokens.Any(t => t.Id == id || BoardBlock.Slug(t.Name) == id) && state.Tokens.Any(t => t.Id == id || BoardBlock.Slug(t.Name) == id)
            ? HiddenTurn
            : state.Turn;
        return state with
        {
            Terrain = state.Terrain.Where(t => At(t.Key) != FogLevel.Hidden).ToDictionary(t => t.Key, t => t.Value),
            Tokens = tokens,
            Turn = turn,
            Fog = new HashSet<GridPos>(),
        };
    }
}

/// <summary>
/// Fog of war. With Claude as DM it follows the party's sight: what their standing characters see in a straight line that no
/// wall cuts (doors and creatures do not block it), and what they saw before. With a person as DM it is what the DM covered.
/// </summary>
public static class FogOfWar
{
    /// <summary>
    /// What the party sees now, from every square of every party token still standing (all of them when everyone fell); squares
    /// seen before (in <paramref name="explored"/>, which this adds to) stay explored. A board with no one of the party on it has
    /// no fog.
    /// </summary>
    public static FogView Sight(BoardState state, ISet<GridPos>? explored = null)
    {
        var party = state.Tokens.Where(t => t.Side == TokenSide.Party).ToList();
        var standing = party.Where(t => t.HitPoints is not <= 0).ToList();
        var eyes = (standing.Count > 0 ? standing : party).SelectMany(t => t.Squares).Where(state.Contains).Distinct().ToList();
        var view = new FogView(state.Width, state.Height, eyes.Count == 0 ? FogLevel.Clear : FogLevel.Hidden);
        if (eyes.Count == 0)
            return view;
        var walls = Walls(state);
        var seen = new bool[state.Width, state.Height];
        for (var row = 0; row < state.Height; row++)
        {
            for (var col = 0; col < state.Width; col++)
                seen[col, row] = eyes.Any(eye => Sees(walls, eye, new GridPos(col, row)));
        }
        // A room's corner: no line reaches it (the two walls that meet there stand in front of it), yet it shows like the rest
        // of the wall around the floor in sight. Only walls: nothing that stands on a square shows this way.
        var corners = new List<GridPos>();
        for (var row = 0; row < state.Height; row++)
        {
            for (var col = 0; col < state.Width; col++)
            {
                if (walls[col, row] && !seen[col, row] && Neighbors(state, col, row).Any(n => !walls[n.Col, n.Row] && seen[n.Col, n.Row]))
                    corners.Add(new GridPos(col, row));
            }
        }
        foreach (var corner in corners)
            seen[corner.Col, corner.Row] = true;
        for (var row = 0; row < state.Height; row++)
        {
            for (var col = 0; col < state.Width; col++)
            {
                var square = new GridPos(col, row);
                if (seen[col, row])
                {
                    view.Set(square, FogLevel.Clear);
                    explored?.Add(square);
                }
                else if (explored?.Contains(square) == true)
                {
                    view.Set(square, FogLevel.Explored);
                }
            }
        }
        return view;
    }

    private static IEnumerable<GridPos> Neighbors(BoardState state, int col, int row)
    {
        for (var dc = -1; dc <= 1; dc++)
        {
            for (var dr = -1; dr <= 1; dr++)
            {
                if ((dc != 0 || dr != 0) && state.Contains(new GridPos(col + dc, row + dr)))
                    yield return new GridPos(col + dc, row + dr);
            }
        }
    }

    /// <summary>What the DM covered (<see cref="BoardState.Fog"/>) is hidden; the rest is clear.</summary>
    public static FogView Manual(BoardState state)
    {
        var view = new FogView(state.Width, state.Height);
        foreach (var square in state.Fog)
            view.Set(square, FogLevel.Hidden);
        return view;
    }

    /// <summary>Whether someone on <paramref name="from"/> sees <paramref name="to"/> on this board.</summary>
    public static bool Sees(BoardState state, GridPos from, GridPos to) => Sees(Walls(state), from, to);

    private static bool[,] Walls(BoardState state)
    {
        var walls = new bool[state.Width, state.Height];
        foreach (var (pos, kind) in state.Terrain)
        {
            if (kind == TerrainKind.Wall && state.Contains(pos))
                walls[pos.Col, pos.Row] = true;
        }
        return walls;
    }

    // From the middle of the eye's square to the middle of the other square, or to a point near one of its corners: the face of
    // a wall, or a square half behind a corner, shows when any of those lines is clear.
    private static readonly (double X, double Y)[] Targets = [(0.5, 0.5), (0.15, 0.15), (0.85, 0.15), (0.15, 0.85), (0.85, 0.85)];

    private static bool Sees(bool[,] walls, GridPos from, GridPos to)
    {
        if (from == to)
            return true;
        foreach (var (x, y) in Targets)
        {
            if (Clear(walls, from.Col + 0.5, from.Row + 0.5, to.Col + x, to.Row + y))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Walks the squares a straight line crosses (Amanatides and Woo), from the first to the last; any wall between them blocks
    /// it, and so does a line that slips diagonally between two walls touching at a corner.
    /// </summary>
    private static bool Clear(bool[,] walls, double x0, double y0, double x1, double y1)
    {
        int width = walls.GetLength(0), height = walls.GetLength(1);
        bool Wall(int c, int r) => c >= 0 && r >= 0 && c < width && r < height && walls[c, r];
        var col = (int)Math.Floor(x0);
        var row = (int)Math.Floor(y0);
        var endCol = (int)Math.Floor(x1);
        var endRow = (int)Math.Floor(y1);
        double dx = x1 - x0, dy = y1 - y0;
        var stepCol = Math.Sign(dx);
        var stepRow = Math.Sign(dy);
        var tDeltaX = dx == 0 ? double.PositiveInfinity : 1 / Math.Abs(dx);
        var tDeltaY = dy == 0 ? double.PositiveInfinity : 1 / Math.Abs(dy);
        var tMaxX = dx == 0 ? double.PositiveInfinity : (stepCol > 0 ? col + 1 - x0 : x0 - col) * tDeltaX;
        var tMaxY = dy == 0 ? double.PositiveInfinity : (stepRow > 0 ? row + 1 - y0 : y0 - row) * tDeltaY;
        for (var guard = 0; guard < width + height + 4 && (col != endCol || row != endRow); guard++)
        {
            if (Math.Abs(tMaxX - tMaxY) < 1e-9)
            {
                // Through a corner: it squeezes between the two squares beside it only if one of them is open.
                if (Wall(col + stepCol, row) && Wall(col, row + stepRow))
                    return false;
                col += stepCol;
                row += stepRow;
                tMaxX += tDeltaX;
                tMaxY += tDeltaY;
            }
            else if (tMaxX < tMaxY)
            {
                col += stepCol;
                tMaxX += tDeltaX;
            }
            else
            {
                row += stepRow;
                tMaxY += tDeltaY;
            }
            if ((col != endCol || row != endRow) && Wall(col, row))
                return false;
        }
        return true;
    }
}
