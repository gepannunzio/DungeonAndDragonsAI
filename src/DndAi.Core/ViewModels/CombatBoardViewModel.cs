using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DndAi.Core.Combat;

namespace DndAi.Core.ViewModels;

public sealed record BoardCellViewModel(int Col, int Row, TerrainKind Kind)
{
    public double Left => Col * CombatBoardViewModel.CellSize;

    public double Top => Row * CombatBoardViewModel.CellSize;

    public string Label => new GridPos(Col, Row).ToString();
}

public sealed record BoardLabel(string Text, double Offset);

public sealed partial class BoardTokenViewModel : ObservableObject
{
    public BoardTokenViewModel(BoardToken token, bool canMove, bool isTurn)
    {
        Token = token;
        CanMove = canMove;
        IsTurn = isTurn;
        _pos = token.Pos;
    }

    public BoardToken Token { get; }

    public string Id => Token.Id;

    public string Name => Token.Name;

    public TokenSide Side => Token.Side;

    /// <summary>One or two letters drawn on the token: initials, or the number of a numbered monster.</summary>
    public string Initials
    {
        get
        {
            var words = Token.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 1 && words[^1].All(char.IsDigit))
                return char.ToUpperInvariant(words[0][0]) + words[^1];
            return words.Length > 1
                ? $"{char.ToUpperInvariant(words[0][0])}{char.ToUpperInvariant(words[1][0])}"
                : Token.Name[..Math.Min(2, Token.Name.Length)];
        }
    }

    /// <summary>Player-controlled tokens can be dragged.</summary>
    public bool CanMove { get; }

    public bool IsTurn { get; }

    /// <summary>Where the token is drawn: the DM's square, or where the player just dragged it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Left), nameof(Top), nameof(HasMoved))]
    private GridPos _pos;

    public double Left => Pos.Col * CombatBoardViewModel.CellSize;

    public double Top => Pos.Row * CombatBoardViewModel.CellSize;

    public bool HasMoved => Pos != Token.Pos;

    public bool IsDown => Token.HitPoints is <= 0;

    public string HitPointsText => Token switch
    {
        { HitPoints: { } hp, MaxHitPoints: { } max } => $"{hp}/{max} PV",
        { HitPoints: { } hp } => $"{hp} PV",
        _ => "",
    };

    /// <summary>0 to 1, for the bar under the token; 1 when the DM gave no hit points.</summary>
    public double HitPointsFraction => Token is { HitPoints: { } hp, MaxHitPoints: > 0 and var max } ? Math.Clamp(hp / (double)max, 0, 1) : 1;

    public double HitPointsBarWidth => HitPointsFraction * (CombatBoardViewModel.CellSize - 8);

    public string Details
    {
        get
        {
            var parts = new List<string>();
            if (HitPointsText.Length > 0)
                parts.Add(HitPointsText);
            if (Token.ArmorClass is { } ac)
                parts.Add($"CA {ac}");
            if (Token.Initiative is { } init)
                parts.Add($"Init {init}");
            if (Token.Conditions.Count > 0)
                parts.Add(string.Join(", ", Token.Conditions));
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>
/// The battle map in the chat. The DM sets its state with board blocks; the player drags their own tokens,
/// and each move becomes a line in the message being written.
/// </summary>
public sealed partial class CombatBoardViewModel : ObservableObject
{
    public const double CellSize = 40;

    private readonly Func<BoardToken, bool> _isPlayers;
    private readonly Action<string, string?> _setMoveLine;

    /// <param name="isPlayers">Whether the player controls a token.</param>
    /// <param name="setMoveLine">Puts a move line in the message, replacing the previous line for the same token (given second), if any.</param>
    public CombatBoardViewModel(Func<BoardToken, bool> isPlayers, Action<string, string?> setMoveLine)
    {
        _isPlayers = isPlayers;
        _setMoveLine = setMoveLine;
    }

    public ObservableCollection<BoardCellViewModel> Cells { get; } = [];

    public ObservableCollection<BoardTokenViewModel> Tokens { get; } = [];

    public ObservableCollection<BoardTokenViewModel> Initiative { get; } = [];

    public ObservableCollection<BoardLabel> ColumnLabels { get; } = [];

    public ObservableCollection<BoardLabel> RowLabels { get; } = [];

    private readonly Dictionary<string, string> _moveLines = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActive), nameof(PixelWidth), nameof(PixelHeight), nameof(Header))]
    private BoardState? _state;

    /// <summary>Why the last drag was refused, or a warning about it.</summary>
    [ObservableProperty]
    private string? _notice;

    public bool IsActive => State is not null;

    public double PixelWidth => (State?.Width ?? 0) * CellSize;

    public double PixelHeight => (State?.Height ?? 0) * CellSize;

    public string Header
    {
        get
        {
            if (State is null)
                return "";
            var turn = Tokens.FirstOrDefault(t => t.IsTurn)?.Name;
            return turn is null ? $"Ronda {State.Round}" : $"Ronda {State.Round} · Turno de {turn}";
        }
    }

    public void Apply(BoardUpdate update)
    {
        _moveLines.Clear();
        Notice = null;
        if (update.Ended || update.State is null)
        {
            Cells.Clear();
            Tokens.Clear();
            Initiative.Clear();
            ColumnLabels.Clear();
            RowLabels.Clear();
            State = null;
            return;
        }

        var state = update.State;
        var mapChanged = State is null || State.Width != state.Width || State.Height != state.Height || !SameTerrain(State, state);
        if (mapChanged)
        {
            Cells.Clear();
            for (var row = 0; row < state.Height; row++)
            {
                for (var col = 0; col < state.Width; col++)
                    Cells.Add(new BoardCellViewModel(col, row, state.TerrainAt(new GridPos(col, row))));
            }
            ColumnLabels.Clear();
            for (var col = 0; col < state.Width; col++)
                ColumnLabels.Add(new BoardLabel(GridPos.ColumnLabel(col), col * CellSize));
            RowLabels.Clear();
            for (var row = 0; row < state.Height; row++)
                RowLabels.Add(new BoardLabel((row + 1).ToString(), row * CellSize));
        }

        Tokens.Clear();
        foreach (var token in state.Tokens)
            Tokens.Add(new BoardTokenViewModel(token, _isPlayers(token), IsTurn(state, token)));
        Initiative.Clear();
        foreach (var token in state.InitiativeOrder)
            Initiative.Add(Tokens.First(t => t.Id == token.Id));
        State = state;
    }

    private static bool IsTurn(BoardState state, BoardToken token) =>
        state.Turn is { } turn && (turn == token.Id || turn == BoardBlock.Slug(token.Name));

    private static bool SameTerrain(BoardState a, BoardState b) =>
        a.Terrain.Count == b.Terrain.Count && a.Terrain.All(kv => b.Terrain.TryGetValue(kv.Key, out var kind) && kind == kv.Value);

    /// <summary>Moves a token the player dragged. Returns false (and says why) when the square is not allowed.</summary>
    public bool TryMove(BoardTokenViewModel token, int col, int row)
    {
        if (State is null || !token.CanMove)
            return false;
        var target = new GridPos(col, row);
        if (!State.Contains(target))
            return Refuse("Esa casilla está fuera del mapa.");
        if (State.TerrainAt(target) == TerrainKind.Wall)
            return Refuse("No se puede entrar en una pared.");
        if (Tokens.Any(t => t != token && t.Pos == target && !t.IsDown))
            return Refuse("Esa casilla está ocupada.");

        token.Pos = target;
        _moveLines.TryGetValue(token.Id, out var previousLine);
        if (!token.HasMoved)
        {
            // Dragged back to where it started: drop the move from the message.
            _moveLines.Remove(token.Id);
            _setMoveLine("", previousLine);
            Notice = null;
            return true;
        }

        var feet = token.Token.Pos.FeetTo(target);
        var line = $"🗺 {token.Name}: {token.Token.Pos} → {target} ({feet} pies)";
        _moveLines[token.Id] = line;
        _setMoveLine(line, previousLine);

        var speed = token.Token.Speed;
        Notice = speed is { } s && feet > s
            ? $"{token.Name} se mueve {feet} pies y su velocidad es {s}: el DM puede pedirte que corras (Dash) o acortar el movimiento."
            : null;
        return true;
    }

    private bool Refuse(string reason)
    {
        Notice = reason;
        return false;
    }
}
