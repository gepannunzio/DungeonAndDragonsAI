using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DndAi.Core.Combat;

namespace DndAi.Core.ViewModels;

public sealed record BoardCellViewModel(int Col, int Row, TerrainKind Kind)
{
    public string Tooltip => $"{new GridPos(Col, Row)} · {BoardNames.Of(Kind)}";

    public double Left => Col * CombatBoardViewModel.CellSize;

    public double Top => Row * CombatBoardViewModel.CellSize;

    public string Label => new GridPos(Col, Row).ToString();
}

public sealed record BoardLabel(string Text, double Offset);

/// <summary>One entry of the map legend. <see cref="Brush"/> names the theme brush to draw its swatch with.</summary>
public sealed record LegendItem(string Label, string Brush, bool IsToken = false);

public sealed partial class BoardTokenViewModel : ObservableObject
{
    public BoardTokenViewModel(BoardToken token, bool canMove, bool isTurn)
    {
        Token = token;
        IsPlayers = canMove;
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

    /// <summary>The player controls this token. It changes when someone takes or leaves the character at a shared table.</summary>
    [ObservableProperty]
    private bool _isPlayers;

    /// <summary>The player may drag it now: it is theirs, it is its turn and the DM is not waiting on a roll.</summary>
    [ObservableProperty]
    private bool _canMove;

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

    /// <summary>The bar under the token, only when its hit points are known (a creature's are the DM's at a table a person runs).</summary>
    public bool HasHitPointsBar => Token is { HitPoints: not null, MaxHitPoints: > 0 };

    public double HitPointsBarWidth => HasHitPointsBar ? HitPointsFraction * (CombatBoardViewModel.CellSize - 8) : 0;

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
    /// <param name="commitMove">
    /// At a table a person runs, a move is made at once instead of written in the message: this makes it and returns why it
    /// could not, or null. The player's moves follow <see cref="BoardRules"/> first.
    /// </param>
    /// <param name="isDm">The human DM's own board: every token moves anywhere, at any time, with no rules.</param>
    public CombatBoardViewModel(Func<BoardToken, bool> isPlayers, Action<string, string?> setMoveLine,
        Func<BoardToken, GridPos, Task<string?>>? commitMove = null, bool isDm = false)
    {
        _isPlayers = isPlayers;
        _setMoveLine = setMoveLine;
        CommitMove = commitMove;
        IsDm = isDm;
    }

    /// <summary>See the constructor's <c>commitMove</c>; a joined player's app sets it once it knows a person runs the table.</summary>
    public Func<BoardToken, GridPos, Task<string?>>? CommitMove { get; set; }

    public bool IsDm { get; }

    /// <summary>Set by the DM's board editor: a click on a square (not on a token) paints it.</summary>
    public Action<GridPos>? CellClicked { get; set; }

    public bool TakesCellClicks => CellClicked is not null;

    /// <summary>Set by the DM's board editor: the mouse, still pressed, reached another square of the same stroke.</summary>
    public Action<GridPos>? CellDragged { get; set; }

    private GridPos? _lastStroke;

    /// <summary>A press on a square: it starts a stroke (the DM may keep the button down and drag over more squares).</summary>
    public void ClickCell(int col, int row)
    {
        var pos = new GridPos(col, row);
        _lastStroke = null;
        if (State?.Contains(pos) == true)
        {
            _lastStroke = pos;
            CellClicked?.Invoke(pos);
        }
    }

    /// <summary>The pressed mouse entered a square: the stroke goes on there (each square once).</summary>
    public void DragCell(int col, int row)
    {
        var pos = new GridPos(col, row);
        if (_lastStroke is null || _lastStroke == pos || State?.Contains(pos) != true)
            return;
        _lastStroke = pos;
        (CellDragged ?? CellClicked)?.Invoke(pos);
    }

    /// <summary>The mouse was let go: the next square entered starts nothing.</summary>
    public void EndStroke() => _lastStroke = null;

    /// <summary>The token the DM clicked last, for the editor.</summary>
    public event Action<BoardTokenViewModel>? TokenPicked;

    public void PickToken(BoardTokenViewModel token) => TokenPicked?.Invoke(token);

    public ObservableCollection<BoardCellViewModel> Cells { get; } = [];

    public ObservableCollection<BoardTokenViewModel> Tokens { get; } = [];

    public ObservableCollection<BoardTokenViewModel> Initiative { get; } = [];

    public ObservableCollection<BoardLabel> ColumnLabels { get; } = [];

    public ObservableCollection<BoardLabel> RowLabels { get; } = [];

    public ObservableCollection<LegendItem> Legend { get; } = [];

    /// <summary>True while the DM is answering; nothing moves until the reply arrives.</summary>
    [ObservableProperty]
    private bool _isLocked;

    partial void OnIsLockedChanged(bool value) => RefreshCanMove();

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
            Legend.Clear();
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
        RefreshCanMove();
        RebuildLegend(state);
    }

    /// <summary>Only what is on this map: its terrain kinds, then the sides present, then the markers.</summary>
    private void RebuildLegend(BoardState state)
    {
        Legend.Clear();
        Legend.Add(new LegendItem(BoardNames.Of(TerrainKind.Open), "FloorBrush"));
        foreach (var kind in Enum.GetValues<TerrainKind>().Where(k => k != TerrainKind.Open && state.Terrain.Values.Contains(k)))
            Legend.Add(new LegendItem(BoardNames.Of(kind), $"{kind}Brush"));
        foreach (var side in Enum.GetValues<TokenSide>().Where(s => state.Tokens.Any(t => t.Side == s)))
            Legend.Add(new LegendItem(BoardNames.Of(side), $"{side}TokenBrush", IsToken: true));
        if (state.Turn is not null)
            Legend.Add(new LegendItem("Anillo dorado: le toca", "AccentBrush", IsToken: true));
    }

    public void SetAwaitingRoll(bool waiting)
    {
        if (State is null || State.AwaitingRoll == waiting)
            return;
        State = State with { AwaitingRoll = waiting };
        RefreshCanMove();
    }

    /// <summary>Why the player cannot move this token now, or null when they can.</summary>
    public string? MoveBlockedReason(BoardTokenViewModel token)
    {
        if (State is null || !token.IsPlayers || IsDm)
            return null;
        if (IsLocked)
            return "Esperá la respuesta del DM.";
        if (State.AwaitingRoll)
            return "El DM está esperando tu tirada. Tirá antes de mover.";
        if (State.Turn is not null && !token.IsTurn)
            return $"No es el turno de {token.Name}.";
        return null;
    }

    /// <summary>Asks again who controls each token, after someone took or left a character at a shared table.</summary>
    public void RecheckControl()
    {
        foreach (var token in Tokens)
            token.IsPlayers = _isPlayers(token.Token);
        RefreshCanMove();
    }

    /// <summary>
    /// The message with a token's move line in it: replaces the earlier line for the same token (<paramref name="previous"/>),
    /// drops it when <paramref name="line"/> is empty, or adds it on a line of its own.
    /// </summary>
    public static string WithMoveLine(string input, string line, string? previous)
    {
        if (previous is not null && input.Contains(previous, StringComparison.Ordinal))
        {
            var lines = input.Split('\n').ToList();
            var index = lines.IndexOf(previous);
            if (index >= 0)
            {
                if (line.Length == 0)
                    lines.RemoveAt(index);
                else
                    lines[index] = line;
                return string.Join("\n", lines).Trim();
            }
        }
        if (line.Length == 0)
            return input;
        return string.IsNullOrWhiteSpace(input) ? line : input.TrimEnd() + "\n" + line;
    }

    private void RefreshCanMove()
    {
        foreach (var token in Tokens)
            token.CanMove = token.IsPlayers && MoveBlockedReason(token) is null;
    }

    /// <summary>Called when the player grabs a token: true lets the drag start, otherwise <see cref="Notice"/> says why not.</summary>
    public bool BeginDrag(BoardTokenViewModel token)
    {
        if (!token.IsPlayers)
            return false;
        var reason = MoveBlockedReason(token);
        Notice = reason;
        return reason is null;
    }

    private static bool IsTurn(BoardState state, BoardToken token) =>
        state.Turn is { } turn && (turn == token.Id || turn == BoardBlock.Slug(token.Name));

    private static bool SameTerrain(BoardState a, BoardState b) =>
        a.Terrain.Count == b.Terrain.Count && a.Terrain.All(kv => b.Terrain.TryGetValue(kv.Key, out var kind) && kind == kv.Value);

    /// <summary>Moves a token the player dragged. Returns false (and says why) when the square is not allowed.</summary>
    public bool TryMove(BoardTokenViewModel token, int col, int row)
    {
        if (State is null || !token.IsPlayers)
            return false;
        if (MoveBlockedReason(token) is { } reason)
            return Refuse(reason);
        var target = new GridPos(col, row);
        if (CommitMove is not null)
            return Commit(token, target);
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
            ? $"{token.Name} se mueve {feet} pies y su velocidad es {s}: si corrés, el DM te mueve."
            : null;
        return true;
    }

    /// <summary>A move made at once at a table a person runs: checked by the rules (not for the DM), shown, then sent.</summary>
    private bool Commit(BoardTokenViewModel token, GridPos target)
    {
        if (token.Pos == target)
            return true;
        if (!State!.Contains(target))
            return Refuse("Esa casilla está fuera del mapa.");
        if (IsDm)
        {
            if (Tokens.Any(t => t != token && t.Pos == target && !t.IsDown))
                return Refuse("Esa casilla está ocupada.");
        }
        else if (BoardRules.Check(State, token.Token, target).Refusal is { } refusal)
        {
            return Refuse(refusal);
        }
        Notice = null;
        token.Pos = target;
        _ = SendAsync(token, target);
        return true;
    }

    private async Task SendAsync(BoardTokenViewModel token, GridPos target)
    {
        string? error;
        try
        {
            error = CommitMove is { } commit ? await commit(token.Token, target) : null;
        }
        catch (Exception ex) when (ex is Lobby.LobbyException or IOException or TimeoutException)
        {
            error = ex.Message;
        }
        if (error is null)
            return;
        // Back where the table has it.
        if (Tokens.Contains(token))
            token.Pos = token.Token.Pos;
        Notice = error;
    }

    private bool Refuse(string reason)
    {
        Notice = reason;
        return false;
    }
}
