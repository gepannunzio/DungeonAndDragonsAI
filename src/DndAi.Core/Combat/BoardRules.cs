namespace DndAi.Core.Combat;

/// <summary>
/// How far a token can go in its turn, by the 5e rules for a grid: every square is 5 feet (diagonals too), difficult terrain
/// and water cost double, walls stop it, it may pass through allies but not through enemies, and it cannot end its move on
/// anyone. The human DM's board checks every player's move with these; the DM moves anything freely.
/// </summary>
public static class BoardRules
{
    public const int DefaultSpeed = 30;

    // Conditions that leave a creature's speed at 0, in Spanish and English.
    private static readonly string[] Immobile =
    [
        "agarrad", "apresad", "paraliz", "petrific", "aturdid", "inconscient", "grappled", "restrained", "paralyzed", "petrified",
        "stunned", "unconscious", "incapacitated", "incapacitad",
    ];

    /// <summary>Feet between two squares, 5 per square, diagonals like straight lines (the 5e grid rule).</summary>
    public static int Distance(GridPos a, GridPos b) => Math.Max(Math.Abs(a.Col - b.Col), Math.Abs(a.Row - b.Row)) * 5;

    /// <summary>Its walking speed: the DM's, or 30 feet. 0 while a condition holds it in place.</summary>
    public static int SpeedOf(BoardToken token) =>
        token.Conditions.Any(c => Immobile.Any(i => c.Contains(i, StringComparison.OrdinalIgnoreCase))) ? 0 : token.Speed ?? DefaultSpeed;

    /// <summary>Feet still to spend in this turn. Out of initiative (no turn on the board) each move gets the whole speed.</summary>
    public static int Remaining(BoardState state, BoardToken token) =>
        state.Turn is null ? SpeedOf(token) : Math.Max(0, SpeedOf(token) - token.Moved);

    /// <summary>What it costs, in feet, to reach <paramref name="target"/> by the cheapest path. Null when no path gets there.</summary>
    public static int? PathCost(BoardState state, BoardToken token, GridPos target)
    {
        if (!state.Fits(token, target))
            return null;
        var cost = new Dictionary<GridPos, int> { [token.Pos] = 0 };
        var queue = new PriorityQueue<GridPos, int>();
        queue.Enqueue(token.Pos, 0);
        while (queue.TryDequeue(out var pos, out var spent))
        {
            if (pos == target)
                return spent;
            if (spent > cost[pos])
                continue;
            for (var dc = -1; dc <= 1; dc++)
            {
                for (var dr = -1; dr <= 1; dr++)
                {
                    var next = new GridPos(pos.Col + dc, pos.Row + dr);
                    if ((dc == 0 && dr == 0) || !state.Fits(token, next) || !CanPass(state, token, next))
                        continue;
                    var step = token.SquaresAt(next).Any(s => state.TerrainAt(s) is TerrainKind.Difficult or TerrainKind.Water) ? 10 : 5;
                    if (cost.TryGetValue(next, out var known) && known <= spent + step)
                        continue;
                    cost[next] = spent + step;
                    queue.Enqueue(next, spent + step);
                }
            }
        }
        return null;
    }

    /// <summary>A big creature passes only where every square it takes up is free of walls and enemies.</summary>
    private static bool CanPass(BoardState state, BoardToken token, GridPos pos) =>
        token.SquaresAt(pos).All(s => state.TerrainAt(s) != TerrainKind.Wall
            && !state.Tokens.Any(t => t.Id != token.Id && t.Covers(s) && t.HitPoints is not <= 0 && Hostile(token, t)));

    /// <summary>Whether another standing token takes up any square the token would, with its top-left square at <paramref name="at"/>.</summary>
    public static bool Occupied(BoardState state, BoardToken token, GridPos at) =>
        token.SquaresAt(at).Any(s => state.Tokens.Any(t => t.Id != token.Id && t.Covers(s) && t.HitPoints is not <= 0));

    private static bool Hostile(BoardToken a, BoardToken b) =>
        a.Side != b.Side && a.Side != TokenSide.Neutral && b.Side != TokenSide.Neutral;

    /// <summary>Why a player cannot move their token to <paramref name="target"/>, or null with the feet it costs.</summary>
    public static (string? Refusal, int Cost) Check(BoardState state, BoardToken token, GridPos target)
    {
        if (token.Pos == target)
            return ("La ficha ya está en esa casilla.", 0);
        if (state.Turn is { } turn && turn != token.Id && turn != BoardBlock.Slug(token.Name))
            return ($"No es el turno de {token.Name}.", 0);
        if (token.HitPoints is <= 0)
            return ($"{token.Name} está fuera de combate.", 0);
        if (!state.Fits(token, target))
            return (token.Size > 1 ? $"{token.Name} no entra ahí: ocupa {token.Size}×{token.Size} casillas." : "Esa casilla está fuera del mapa.", 0);
        if (token.SquaresAt(target).Any(s => state.TerrainAt(s) == TerrainKind.Wall))
            return ("No se puede entrar en una pared.", 0);
        if (Occupied(state, token, target))
            return ("Esa casilla está ocupada.", 0);
        if (SpeedOf(token) == 0)
            return ($"{token.Name} no puede moverse ({string.Join(", ", token.Conditions)}).", 0);
        if (PathCost(state, token, target) is not { } cost)
            return ("No hay camino hasta esa casilla: paredes o enemigos lo cierran.", 0);
        var left = Remaining(state, token);
        if (cost > left)
            return (left == 0
                ? $"{token.Name} ya usó todo su movimiento en este turno. Si corrés, pedile al DM que te mueva."
                : $"Llegar ahí cuesta {cost} pies y a {token.Name} le quedan {left}. El terreno difícil cuesta el doble.", cost);
        return (null, cost);
    }

    /// <summary>The board after a move the rules allow: the token on its square, with the feet spent in its turn.</summary>
    public static BoardState Move(BoardState state, BoardToken token, GridPos target, int cost) => state with
    {
        Tokens = state.Tokens.Select(t => t.Id == token.Id ? t with { Pos = target, Moved = state.Turn is null ? 0 : t.Moved + cost } : t).ToList(),
    };
}
