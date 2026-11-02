using System.Globalization;
using System.Text.RegularExpressions;

namespace DndAi.Core.Combat;

/// <summary>A square on the board, written like a chess square: column letter then row number ("C4").</summary>
public readonly partial record struct GridPos(int Col, int Row)
{
    public const int MaxSize = 26;

    [GeneratedRegex(@"^\s*([A-Za-z])\s*(\d{1,2})\s*$")]
    private static partial Regex Pattern();

    public static bool TryParse(string? text, out GridPos pos)
    {
        pos = default;
        var match = text is null ? Match.Empty : Pattern().Match(text);
        if (!match.Success)
            return false;
        var col = char.ToUpperInvariant(match.Groups[1].Value[0]) - 'A';
        var row = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) - 1;
        if (row < 0)
            return false;
        pos = new GridPos(col, row);
        return true;
    }

    public static string ColumnLabel(int col) => ((char)('A' + col)).ToString();

    public override string ToString() => $"{ColumnLabel(Col)}{Row + 1}";

    /// <summary>Distance in feet with the 5e default rule: every square, diagonal or not, is 5 feet.</summary>
    public int FeetTo(GridPos other) => Math.Max(Math.Abs(Col - other.Col), Math.Abs(Row - other.Row)) * 5;
}

public static class BoardNames
{
    public static string Of(TerrainKind kind) => kind switch
    {
        TerrainKind.Open => "Suelo",
        TerrainKind.Wall => "Pared",
        TerrainKind.Difficult => "Terreno difícil",
        TerrainKind.Water => "Agua",
        TerrainKind.Door => "Puerta",
        TerrainKind.Hazard => "Peligro",
        _ => kind.ToString(),
    };

    public static string Of(TokenSide side) => side switch
    {
        TokenSide.Party => "Grupo",
        TokenSide.Enemy => "Enemigo",
        TokenSide.Neutral => "Neutral",
        _ => side.ToString(),
    };
}

public enum TerrainKind
{
    Open,
    Wall,
    Difficult,
    Water,
    Door,
    Hazard,
}

public enum TokenSide
{
    Party,
    Enemy,
    Neutral,
}

public sealed record BoardToken
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public TokenSide Side { get; init; } = TokenSide.Enemy;

    public GridPos Pos { get; init; }

    public int? HitPoints { get; init; }

    public int? MaxHitPoints { get; init; }

    public int? ArmorClass { get; init; }

    public int? Initiative { get; init; }

    /// <summary>Walking speed in feet, when the DM gives it.</summary>
    public int? Speed { get; init; }

    public IReadOnlyList<string> Conditions { get; init; } = [];

    /// <summary>Feet this token moved in its turn, at a table a person runs; the next turn starts it at 0.</summary>
    public int Moved { get; init; }

    /// <summary>The SRD creature the DM put on the board (its English name), so a renamed token keeps its stat block.</summary>
    public string? Creature { get; init; }
}

/// <summary>The combat as the DM last described it.</summary>
public sealed record BoardState
{
    public int Width { get; init; } = 10;

    public int Height { get; init; } = 10;

    public IReadOnlyDictionary<GridPos, TerrainKind> Terrain { get; init; } = new Dictionary<GridPos, TerrainKind>();

    public IReadOnlyList<BoardToken> Tokens { get; init; } = [];

    public int Round { get; init; } = 1;

    /// <summary>Id of the token whose turn it is.</summary>
    public string? Turn { get; init; }

    /// <summary>The DM is waiting for the player to roll before anything else happens.</summary>
    public bool AwaitingRoll { get; init; }

    public TerrainKind TerrainAt(GridPos pos) => Terrain.TryGetValue(pos, out var kind) ? kind : TerrainKind.Open;

    public bool Contains(GridPos pos) => pos.Col >= 0 && pos.Row >= 0 && pos.Col < Width && pos.Row < Height;

    /// <summary>Tokens in initiative order (highest first); ties and unknown initiatives keep the DM's order.</summary>
    public IReadOnlyList<BoardToken> InitiativeOrder =>
        Tokens.Select((t, i) => (t, i)).OrderByDescending(x => x.t.Initiative ?? int.MinValue).ThenBy(x => x.i).Select(x => x.t).ToList();
}

/// <summary>
/// A map the DM painted and kept to use again (<see cref="Campaigns.Campaign.Maps"/>): its name and its size and terrain, written
/// like a board block without tokens.
/// </summary>
public sealed record SavedMap(string Name, string Board)
{
    public const int MaxName = 40;

    public static SavedMap From(string name, BoardState state) =>
        new(name, BoardBlock.Write(state with { Tokens = [], Round = 1, Turn = null, AwaitingRoll = false }) ?? "");

    /// <summary>The map as a board with no tokens; null when it does not read.</summary>
    public BoardState? ToState() => BoardBlock.Parse(Board, null) is { State: { } state } ? state with { Tokens = [] } : null;

    /// <summary>"Cripta (12×10)".</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => ToState() is { } s ? $"{Name} ({s.Width}×{s.Height})" : Name;

    public override string ToString() => Label;
}
