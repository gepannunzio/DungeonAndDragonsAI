using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Combat;

namespace DndAi.Core.ViewModels;

/// <param name="Fog">What the players see of it. Hidden to a player, its <paramref name="Kind"/> is open floor: nothing leaks.</param>
/// <param name="SeeThrough">The DM's own board: the fog is drawn faint over what is under it.</param>
public sealed record BoardCellViewModel(int Col, int Row, TerrainKind Kind, FogLevel Fog = FogLevel.Clear, bool SeeThrough = false)
{
    public string Tooltip => Fog switch
    {
        FogLevel.Hidden when !SeeThrough => $"{new GridPos(Col, Row)} · Niebla",
        FogLevel.Hidden => $"{new GridPos(Col, Row)} · {BoardNames.Of(Kind)} · tapada: los jugadores no la ven",
        FogLevel.Explored => $"{new GridPos(Col, Row)} · {BoardNames.Of(Kind)} · ya vista",
        _ => $"{new GridPos(Col, Row)} · {BoardNames.Of(Kind)}",
    };

    public double Left => Col * CombatBoardViewModel.CellSize;

    public double Top => Row * CombatBoardViewModel.CellSize;

    public string Label => new GridPos(Col, Row).ToString();
}

public sealed record BoardLabel(string Text, double Offset);

/// <summary>One entry of the map legend. <see cref="Brush"/> names the theme brush to draw its swatch with.</summary>
public sealed record LegendItem(string Label, string Brush, bool IsToken = false);

/// <summary>The flash over a token after a live change.</summary>
public enum TokenPulse
{
    None,
    Hurt,
    Heal,
}

public sealed partial class BoardTokenViewModel : ObservableObject
{
    private readonly Func<BoardToken, string?>? _findPortrait;

    /// <param name="findPortrait">Where its portrait is on this PC, if it has one; asked only when the token is drawn.</param>
    public BoardTokenViewModel(BoardToken token, bool canMove, bool isTurn, Func<BoardToken, string?>? findPortrait = null)
    {
        Token = token;
        IsPlayers = canMove;
        CanMove = canMove;
        IsTurn = isTurn;
        _pos = token.Pos;
        _findPortrait = findPortrait;
    }

    private string? _portraitPath;
    private bool _portraitKnown;

    /// <summary>
    /// The face drawn on the token: the character's portrait (the one the player brought, or the DM's), or any portrait with the
    /// token's name ("Goblin 2" takes the goblin's). Null draws its initials. Looked up when the board draws it, so a board that
    /// changes many times while the story replays never touches the disk.
    /// </summary>
    public string? PortraitPath
    {
        get
        {
            if (!_portraitKnown)
            {
                _portraitPath = _findPortrait?.Invoke(Token);
                _portraitKnown = true;
            }
            return _portraitPath;
        }
    }

    public bool HasPortrait => PortraitPath is not null;

    /// <summary>A portrait arrived, was drawn or changed: the token looks for it again.</summary>
    public void RefreshPortrait()
    {
        _portraitKnown = false;
        OnPropertyChanged(nameof(PortraitPath));
        OnPropertyChanged(nameof(HasPortrait));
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

    /// <summary>On the DM's board: the players do not see it, under the fog. Drawn faint.</summary>
    public bool IsFogged { get; init; }

    // --- How a change just made (live, never a replay) left it: the board animates it once ---------------------------------

    /// <summary>Where it was drawn before the change, in pixels from where it is now: it slides over from there.</summary>
    public double SlideX { get; init; }

    /// <inheritdoc cref="SlideX" />
    public double SlideY { get; init; }

    public bool Slides => SlideX != 0 || SlideY != 0;

    /// <summary>It was not on the board before the change (it came in, or out of the fog): it pops in.</summary>
    public bool Appears { get; init; }

    /// <summary>The hit points the change took (negative) or gave back, floated over it once; null when unknown or the same.</summary>
    public int? HitPointsChange { get; init; }

    public bool HasHitPointsChange => HitPointsChange is not null;

    /// <summary>"−7" or "+5".</summary>
    public string? HitPointsChangeText => HitPointsChange switch
    {
        > 0 and var gained => $"+{gained}",
        < 0 and var lost => $"\u2212{-lost}",
        _ => null,
    };

    public bool IsHealing => HitPointsChange > 0;

    /// <summary>The change left it at 0 hit points.</summary>
    public bool JustFell { get; init; }

    /// <summary>The flash over it after the change: a blow (or a fall), hit points back, or none.</summary>
    public TokenPulse Pulse => JustFell || HitPointsChange < 0 ? TokenPulse.Hurt : HitPointsChange > 0 ? TokenPulse.Heal : TokenPulse.None;

    /// <summary>Where the token is drawn: the DM's square, or where the player just dragged it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Left), nameof(Top), nameof(HasMoved))]
    private GridPos _pos;

    public double Left => Pos.Col * CombatBoardViewModel.CellSize;

    public double Top => Pos.Row * CombatBoardViewModel.CellSize;

    /// <summary>Squares per side: a big creature covers 2×2 or more.</summary>
    public int Size => Token.Size;

    /// <summary>Its width and height on the map, in pixels.</summary>
    public double Span => Size * CombatBoardViewModel.CellSize;

    public double InitialsFontSize => Size > 1 ? 12 + 6 * Math.Min(Size - 1, 2) : 12;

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

    public double HitPointsBarWidth => HasHitPointsBar ? HitPointsFraction * (Span - 8) : 0;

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
        _canMinimize = !isDm;
    }

    /// <summary>
    /// A player shrinks the board to one line (round and turn) and opens it again when they want. A board that appears
    /// (the DM shows it, or a fight starts) opens big. The DM's own board is never shrunk this way.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    private bool _isMinimized;

    /// <summary>False where the board already sits in a panel that opens and closes (the joined player's board at a table a person runs).</summary>
    [ObservableProperty]
    private bool _canMinimize;

    public string ToggleText => IsMinimized ? "Abrir tablero" : "▾ Minimizar";

    [RelayCommand]
    private void ToggleMinimized() => IsMinimized = !IsMinimized;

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

    /// <summary>
    /// The pressed mouse is over a square: the stroke goes on there, and through every square between it and the last one, so a
    /// quick drag leaves no gaps (each square once).
    /// </summary>
    public void DragCell(int col, int row)
    {
        var pos = new GridPos(col, row);
        if (_lastStroke is not { } last || last == pos || State?.Contains(pos) != true)
            return;
        foreach (var step in Line(last, pos))
        {
            _lastStroke = step;
            (CellDragged ?? CellClicked)?.Invoke(step);
        }
    }

    /// <summary>The squares after <paramref name="from"/> up to <paramref name="to"/>, along a straight line.</summary>
    internal static IEnumerable<GridPos> Line(GridPos from, GridPos to)
    {
        var steps = Math.Max(Math.Abs(to.Col - from.Col), Math.Abs(to.Row - from.Row));
        for (var i = 1; i <= steps; i++)
        {
            yield return new GridPos(
                from.Col + (int)Math.Round((to.Col - from.Col) * (double)i / steps, MidpointRounding.AwayFromZero),
                from.Row + (int)Math.Round((to.Row - from.Row) * (double)i / steps, MidpointRounding.AwayFromZero));
        }
    }

    /// <summary>The mouse was let go: the stroke ends (the DM's editor saves it once), and the next square entered starts nothing.</summary>
    public void EndStroke()
    {
        if (_lastStroke is null)
            return;
        _lastStroke = null;
        StrokeEnded?.Invoke();
    }

    public bool IsStroking => _lastStroke is not null;

    /// <summary>Set by the DM's board editor: the stroke the DM was painting ended.</summary>
    public Action? StrokeEnded { get; set; }

    /// <summary>
    /// One square takes a terrain right away, while the DM paints: only that square is drawn again, so a long stroke stays
    /// smooth. The editor keeps the board and tells the table once the stroke ends.
    /// </summary>
    public void PaintCell(GridPos pos, TerrainKind kind)
    {
        if (State is not { } state || !state.Contains(pos))
            return;
        var terrain = new Dictionary<GridPos, TerrainKind>(state.Terrain);
        if (kind == TerrainKind.Open)
            terrain.Remove(pos);
        else
            terrain[pos] = kind;
        State = state with { Terrain = terrain };
        var index = pos.Row * state.Width + pos.Col;
        if (index < Cells.Count && Cells[index].Kind != kind)
            Cells[index] = new BoardCellViewModel(pos.Col, pos.Row, kind);
    }

    // --- Fog of war ----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Who decides what the players see: the party's sight (the board Claude runs, with the setting on), the DM's fog (a table a
    /// person runs), or nothing. A joined player's app gets the fog with the board instead (<see cref="Apply"/>).
    /// </summary>
    public BoardFogMode FogMode { get; set; }

    /// <summary>What the players see of this board now; null without fog. The DM's board draws it faint and shows everything.</summary>
    public FogView? Fog { get; private set; }

    /// <summary>Squares the party saw since this fight began (the board Claude runs).</summary>
    private readonly HashSet<GridPos> _explored = [];

    /// <summary>
    /// The DM covers a square with fog, or uncovers it, while painting: only that square is drawn again. The editor keeps the
    /// board and tells the table once the stroke ends.
    /// </summary>
    public void PaintFog(GridPos pos, bool cover)
    {
        if (State is not { } state || !state.Contains(pos) || state.Fog.Contains(pos) == cover)
            return;
        State = BoardEdits.Cover(state, [pos], cover);
        Fog = FogOfWar.Manual(State) is { HasFog: true } fog ? fog : null;
        var index = pos.Row * state.Width + pos.Col;
        if (index < Cells.Count)
            Cells[index] = Cells[index] with { Fog = cover ? FogLevel.Hidden : FogLevel.Clear };
    }

    // --- Pictures ------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Where a picture of this table is on this PC, by its file name (the map's background), or null while it is not here. Set
    /// by the screen that owns the board; a joined player's app brings the picture first and calls <see cref="RefreshPictures"/>.
    /// </summary>
    public Func<string, string?>? FindPicture
    {
        get => _findPicture;
        set
        {
            _findPicture = value;
            // Set after the board was built (a table that opens with a fight): look for the pictures now.
            RefreshPictures();
        }
    }

    private Func<string, string?>? _findPicture;

    /// <summary>The map's picture on this PC, drawn under the grid; null without one or while it is not here yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBackground))]
    private string? _backgroundPath;

    /// <summary>With a picture under it the terrain is drawn faint (open ground not at all), so the picture shows.</summary>
    public bool HasBackground => BackgroundPath is not null;

    /// <summary>
    /// Where a token's portrait is on this PC, or null for its initials. Set by the screen that owns the board, like
    /// <see cref="FindPicture"/>.
    /// </summary>
    public Func<BoardToken, string?>? FindPortrait
    {
        get => _findPortrait;
        set
        {
            _findPortrait = value;
            RefreshPictures();
        }
    }

    private Func<BoardToken, string?>? _findPortrait;

    /// <summary>The tokens ask the board, so a lookup set after they were made still reaches them.</summary>
    private string? PortraitOf(BoardToken token) => _findPortrait?.Invoke(token);

    /// <summary>Looks for the board's pictures again (the map's, the tokens' portraits): one arrived, or was drawn.</summary>
    public void RefreshPictures()
    {
        BackgroundPath = State?.Background is { } name && FindPicture?.Invoke(name) is { } path ? path : null;
        foreach (var token in Tokens)
            token.RefreshPortrait();
    }

    /// <summary>Puts a picture under the map (a file name in the table's pictures), or takes it away with null.</summary>
    public void SetBackground(string? name)
    {
        if (State is not { } state || state.Background == name)
            return;
        State = state with { Background = name };
        RefreshPictures();
    }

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

    /// <param name="fog">
    /// The fog the host sent with the board (a joined player's app): the board comes stripped of the rest. Null works it out
    /// by <see cref="FogMode"/>.
    /// </param>
    /// <param name="live">
    /// A change made now (a reply that just came in, the DM's hand, the host's new board), not a replay: the tokens show how it
    /// changed them (they slide, pop in, float their hit points) and a blow or a healing sounds.
    /// </param>
    public void Apply(BoardUpdate update, FogView? fog = null, bool live = false)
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
            _explored.Clear();
            Fog = null;
            State = null;
            Tool = BoardTool.None;
            RefreshAtmosphere(null);
            RefreshPictures();
            return;
        }

        var state = update.State;
        if (State is null)
            IsMinimized = false;
        var sameSize = State is not null && State.Width == state.Width && State.Height == state.Height && Cells.Count == state.Width * state.Height;
        // Another place: what the party saw belongs to the old one.
        if (!sameSize)
            _explored.Clear();
        fog ??= FogMode switch
        {
            BoardFogMode.Sight => FogOfWar.Sight(state, _explored),
            BoardFogMode.Manual => FogOfWar.Manual(state),
            _ => null,
        };
        Fog = fog is { HasFog: true } && fog.Width == state.Width && fog.Height == state.Height ? fog : null;
        if (sameSize)
        {
            // Only the squares that changed are drawn again.
            for (var i = 0; i < Cells.Count; i++)
            {
                var cell = CellAt(state, Cells[i].Col, Cells[i].Row);
                if (Cells[i] != cell)
                    Cells[i] = cell;
            }
        }
        else
        {
            Cells.Clear();
            for (var row = 0; row < state.Height; row++)
            {
                for (var col = 0; col < state.Width; col++)
                    Cells.Add(CellAt(state, col, row));
            }
            ColumnLabels.Clear();
            for (var col = 0; col < state.Width; col++)
                ColumnLabels.Add(new BoardLabel(GridPos.ColumnLabel(col), col * CellSize));
            RowLabels.Clear();
            for (var row = 0; row < state.Height; row++)
                RowLabels.Add(new BoardLabel((row + 1).ToString(), row * CellSize));
        }

        // The tokens as they were drawn, to show how this change moved and hurt them. Only a change on the same map: a new
        // place, or a fight that starts, just shows.
        var before = new Dictionary<string, BoardTokenViewModel>();
        var animate = live && State is not null && sameSize;
        if (animate)
        {
            foreach (var shown in Tokens)
                before.TryAdd(shown.Id, shown);
        }
        var hurt = false;
        var healed = false;
        Tokens.Clear();
        foreach (var token in state.Tokens)
        {
            var seen = Fog?.Shows(token) != false;
            // The players' boards leave out whoever stands in the fog; the DM's draws them faint.
            if (!seen && !IsDm)
                continue;
            var was = before.GetValueOrDefault(token.Id);
            var change = was?.Token.HitPoints is { } old && token.HitPoints is { } now && now != old ? now - old : (int?)null;
            var fell = was is { IsDown: false } && token.HitPoints is <= 0;
            // From where it was drawn: a token the player dragged is already where the change puts it.
            var from = was?.Pos ?? token.Pos;
            Tokens.Add(new BoardTokenViewModel(token, _isPlayers(token), IsTurn(state, token), PortraitOf)
            {
                IsFogged = !seen,
                SlideX = (from.Col - token.Pos.Col) * CellSize,
                SlideY = (from.Row - token.Pos.Row) * CellSize,
                Appears = animate && was is null,
                HitPointsChange = change,
                JustFell = fell,
            });
            hurt |= change < 0 || fell;
            healed |= change > 0;
        }
        if (hurt)
            Audio.Sfx.Play(Audio.SoundEffect.Hit);
        else if (healed)
            Audio.Sfx.Play(Audio.SoundEffect.Heal);
        Initiative.Clear();
        foreach (var token in state.InitiativeOrder)
        {
            if (Tokens.FirstOrDefault(t => t.Id == token.Id) is { } shown)
                Initiative.Add(shown);
        }
        State = state;
        RefreshCanMove();
        RebuildLegend(state);
        RefreshPictures();
        RefreshTool(sameSize);
        RefreshAtmosphere(state);
    }

    /// <summary>A square as this board draws it: a player's board shows nothing of a square in the fog.</summary>
    private BoardCellViewModel CellAt(BoardState state, int col, int row)
    {
        var pos = new GridPos(col, row);
        var fog = Fog?.At(pos) ?? FogLevel.Clear;
        var kind = fog == FogLevel.Hidden && !IsDm ? TerrainKind.Open : state.TerrainAt(pos);
        return new BoardCellViewModel(col, row, kind, fog, IsDm);
    }

    /// <summary>Only what is on this map as this board shows it: its terrain kinds, the fog, the sides present, then the markers.</summary>
    private void RebuildLegend(BoardState state)
    {
        Legend.Clear();
        Legend.Add(new LegendItem(BoardNames.Of(TerrainKind.Open), "FloorBrush"));
        var kinds = Cells.Select(c => c.Kind).ToHashSet();
        foreach (var kind in Enum.GetValues<TerrainKind>().Where(k => k != TerrainKind.Open && kinds.Contains(k)))
            Legend.Add(new LegendItem(BoardNames.Of(kind), $"{kind}Brush"));
        if (Fog is not null)
        {
            Legend.Add(new LegendItem(IsDm ? "Niebla: los jugadores no la ven" : "Niebla: no se ve", "FogBrush"));
            if (!IsDm && Cells.Any(c => c.Fog == FogLevel.Explored))
                Legend.Add(new LegendItem("Ya visto: sin las criaturas", "FogExploredBrush"));
        }
        foreach (var side in Enum.GetValues<TokenSide>().Where(s => Tokens.Any(t => t.Side == s)))
            Legend.Add(new LegendItem(BoardNames.Of(side), $"{side}TokenBrush", IsToken: true));
        if (Tokens.Any(t => t.IsTurn))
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

    /// <summary>Moves a token the player dragged. Returns false (and says why) when the square is not allowed.</summary>
    public bool TryMove(BoardTokenViewModel token, int col, int row)
    {
        if (State is null || !token.IsPlayers)
            return false;
        if (MoveBlockedReason(token) is { } reason)
            return Refuse(reason);
        var target = new GridPos(col, row);
        if (!IsDm && Fog is { } fog && token.Token.SquaresAt(target).Any(s => fog.At(s) == FogLevel.Hidden))
            return Refuse(FogView.HiddenSquare);
        if (CommitMove is not null)
            return Commit(token, target);
        if (!State.Contains(target))
            return Refuse("Esa casilla está fuera del mapa.");
        if (State.TerrainAt(target) == TerrainKind.Wall)
            return Refuse("No se puede entrar en una pared.");
        if (Tokens.Any(t => t != token && t.Token.Covers(target) && !t.IsDown))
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
            if (Tokens.Any(t => t != token && !t.IsDown && token.Token.SquaresAt(target).Any(t.Token.Covers)))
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
