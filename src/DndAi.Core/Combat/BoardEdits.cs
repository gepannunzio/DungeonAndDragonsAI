namespace DndAi.Core.Combat;

/// <summary>What the DM of a table a person runs does to the board: tokens in and out, hit points, conditions, turns.</summary>
public static class BoardEdits
{
    public const int DefaultWidth = 12;
    public const int DefaultHeight = 10;

    /// <summary>An empty map, or the same map at a new size (terrain and tokens off the edge are dropped).</summary>
    public static BoardState Resize(BoardState? state, int width, int height)
    {
        width = Math.Clamp(width, 4, GridPos.MaxSize);
        height = Math.Clamp(height, 4, GridPos.MaxSize);
        state ??= new BoardState { Round = 1 };
        var resized = state with { Width = width, Height = height };
        return resized with
        {
            Terrain = state.Terrain.Where(t => resized.Contains(t.Key)).ToDictionary(t => t.Key, t => t.Value),
            Tokens = state.Tokens.Where(t => resized.Fits(t, t.Pos)).ToList(),
            Fog = state.Fog.Where(resized.Contains).ToHashSet(),
        };
    }

    /// <summary>Covers those squares with fog of war (the players see nothing there), or uncovers them.</summary>
    public static BoardState Cover(BoardState state, IEnumerable<GridPos> squares, bool cover)
    {
        var fog = new HashSet<GridPos>(state.Fog);
        foreach (var square in squares.Where(state.Contains))
        {
            if (cover)
                fog.Add(square);
            else
                fog.Remove(square);
        }
        return state with { Fog = fog };
    }

    /// <summary>Every square of the map.</summary>
    public static IEnumerable<GridPos> All(BoardState state) =>
        Enumerable.Range(0, state.Height).SelectMany(row => Enumerable.Range(0, state.Width).Select(col => new GridPos(col, row)));

    /// <summary>The square painted with a terrain; painting it with what it already is clears it back to open floor.</summary>
    public static BoardState Paint(BoardState state, GridPos pos, TerrainKind kind)
    {
        if (!state.Contains(pos))
            return state;
        var terrain = new Dictionary<GridPos, TerrainKind>(state.Terrain);
        if (kind == TerrainKind.Open || state.TerrainAt(pos) == kind)
            terrain.Remove(pos);
        else
            terrain[pos] = kind;
        return state with { Terrain = terrain };
    }

    /// <summary>
    /// Puts a token on the first free square (every square a big creature takes up): the party from the left edge, everyone else from the right. A name already on
    /// the board gets the next number ("Goblin 2"). Null when the map is full.
    /// </summary>
    public static BoardState? Add(BoardState state, BoardToken token)
    {
        var name = UniqueName(state, token.Name);
        var columns = Enumerable.Range(0, state.Width);
        if (token.Side != TokenSide.Party)
            columns = columns.Reverse();
        foreach (var col in columns)
        {
            for (var row = 0; row < state.Height; row++)
            {
                var pos = new GridPos(col, row);
                // A big creature's top-left square, counted from the right edge, leaves room for the rest of it.
                if (token.Side != TokenSide.Party)
                    pos = new GridPos(col - token.Size + 1, row);
                if (!state.Fits(token, pos) || token.SquaresAt(pos).Any(s => state.TerrainAt(s) == TerrainKind.Wall || state.TokenAt(s) is not null))
                    continue;
                return state with { Tokens = [.. state.Tokens, token with { Id = BoardBlock.Slug(name), Name = name, Pos = pos }] };
            }
        }
        return null;
    }

    public const int MaxNameLength = 40;

    /// <summary>A token's new name ("Goblin 2" becomes "Snagg"), different from the others'; its id stays, so turns and moves follow it.</summary>
    public static BoardState Rename(BoardState state, string id, string name)
    {
        name = name.Trim();
        if (name.Length > MaxNameLength)
            name = name[..MaxNameLength].Trim();
        if (name.Length == 0 || state.Tokens.FirstOrDefault(t => t.Id == id) is not { } token || token.Name == name)
            return state;
        var others = state with { Tokens = state.Tokens.Where(t => t.Id != id).ToList() };
        bool Taken(string n) => others.Tokens.Any(t => string.Equals(t.Name, n, StringComparison.OrdinalIgnoreCase));
        var unique = name;
        for (var i = 2; Taken(unique); i++)
            unique = $"{name} {i}";
        return Update(state, id, t => t with { Name = unique });
    }

    private static string UniqueName(BoardState state, string name)
    {
        bool Taken(string n) => state.Tokens.Any(t => string.Equals(t.Name, n, StringComparison.OrdinalIgnoreCase) || t.Id == BoardBlock.Slug(n));
        if (!Taken(name))
            return name;
        for (var i = 2; ; i++)
        {
            if (!Taken($"{name} {i}"))
                return $"{name} {i}";
        }
    }

    public static BoardState Remove(BoardState state, string id) => state with
    {
        Tokens = state.Tokens.Where(t => t.Id != id).ToList(),
        Turn = state.Turn == id ? null : state.Turn,
    };

    public static BoardState Update(BoardState state, string id, Func<BoardToken, BoardToken> change) => state with
    {
        Tokens = state.Tokens.Select(t => t.Id == id ? change(t) : t).ToList(),
    };

    /// <summary>Damage (positive) or healing (negative), kept between 0 and the maximum. Tokens with no hit points are left alone.</summary>
    public static BoardToken Hurt(BoardToken token, int damage) => token.HitPoints is not { } hp ? token : token with
    {
        HitPoints = Math.Clamp(hp - damage, 0, token.MaxHitPoints ?? int.MaxValue),
    };

    /// <summary>
    /// The next token in initiative order takes its turn, skipping those out of the fight; after the last one a new round
    /// starts. Everyone's movement starts over. The first call, with no turn yet, starts at the top of the order.
    /// </summary>
    public static BoardState NextTurn(BoardState state)
    {
        var order = state.InitiativeOrder;
        var tokens = state.Tokens.Select(t => t with { Moved = 0 }).ToList();
        if (order.Count == 0)
            return state with { Tokens = tokens, Turn = null };
        var current = state.Turn is null ? -1 : order.ToList().FindIndex(t => t.Id == state.Turn);
        for (var step = 1; step <= order.Count; step++)
        {
            var next = order[(current + step) % order.Count];
            // Fallen enemies are out of the fight; a fallen character still rolls death saves on their turn.
            if (next.HitPoints is <= 0 && next.Side != TokenSide.Party)
                continue;
            var newRound = current >= 0 && current + step >= order.Count;
            return state with { Tokens = tokens, Turn = next.Id, Round = newRound ? state.Round + 1 : state.Round };
        }
        return state with { Tokens = tokens, Turn = null };
    }


    /// <summary>Adds a condition, or takes it off when the token has it already.</summary>
    public static BoardToken ToggleCondition(BoardToken token, string condition)
    {
        condition = condition.Trim();
        if (condition.Length == 0)
            return token;
        var has = token.Conditions.Any(c => string.Equals(c, condition, StringComparison.OrdinalIgnoreCase));
        return token with
        {
            Conditions = has
                ? token.Conditions.Where(c => !string.Equals(c, condition, StringComparison.OrdinalIgnoreCase)).ToList()
                : [.. token.Conditions, condition],
        };
    }
}
