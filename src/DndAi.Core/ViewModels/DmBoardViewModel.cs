using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>A brush for the DM's map: a terrain to paint, fog to cover (true) or uncover (false) squares with, or none to move tokens.</summary>
public sealed record PaintTool(TerrainKind? Kind, string Name, bool? Fog = null)
{
    public override string ToString() => Name;
}

public sealed record DifficultyOption(EncounterDifficulty Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>How the place on the DM's board is lit, as the list shows it.</summary>
public sealed record LightOption(BoardLight Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>What falls or blows over the DM's board, as the list shows it.</summary>
public sealed record WeatherOption(BoardWeather Value, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A token as the list under the DM's board shows it: hit points, armor class, initiative and conditions.</summary>
public sealed record BoardTokenRow(string Id, string Name, TokenSide Side, string Stats, string Conditions, bool IsTurn)
{
    public bool HasConditions => Conditions.Length > 0;

    public string Marker => IsTurn ? "▶" : "";
}

/// <summary>
/// The board of a table a person runs, on the DM's PC: the DM draws the map, puts the party and the SRD's creatures on it
/// (one by one or as a random encounter for the party), keeps hit points, conditions and initiative, and passes the turns.
/// The players see it and move their own token by the rules (<see cref="BoardRules"/>); the DM moves anything.
/// </summary>
public sealed partial class DmBoardViewModel : ObservableObject
{
    private readonly RulesEdition _edition;
    private readonly DiceRoller _roller;
    private readonly Func<IReadOnlyList<Character>> _party;
    private readonly Action<BoardState?, string?, bool> _changed;
    private readonly Action<SheetChange> _hurtCharacter;
    private readonly Func<string, DiceExpression, Task>? _roll;
    private readonly Func<AssistantRequest, CancellationToken, Task<string>>? _assistant;
    private readonly List<Monster> _creatures;
    private readonly List<SavedMap> _maps;
    private readonly Action? _creaturesChanged;
    private readonly CreatureTranslator? _translator;

    /// <param name="saved">The board as it was saved (<see cref="Campaign.Board"/>).</param>
    /// <param name="party">The party's sheets as they are now.</param>
    /// <param name="changed">The new board (null when the fight ends), a line about it or null, and whether the players see the line.</param>
    /// <param name="hurtCharacter">Hit points of a party member change on their sheet; the token follows the sheet.</param>
    /// <param name="shown">Whether the players see the board (the DM sets it up first and shows it when they choose).</param>
    /// <param name="roll">Rolls with the DM's dice (a creature's attack), as the DM's own rolls go.</param>
    /// <param name="assistant">Claude, for an encounter from the situation the DM describes.</param>
    /// <param name="creatures">The DM's own creatures, kept in the campaign (<see cref="Campaign.Creatures"/>); changed in place.</param>
    /// <param name="creaturesChanged">Saves the campaign after the DM keeps or deletes a creature or a map of their own.</param>
    /// <param name="maps">The DM's painted maps, kept in the campaign (<see cref="Campaign.Maps"/>); changed in place.</param>
    /// <param name="translations">Claude's Spanish of the creatures' blocks on this PC; null keeps them only while the table is open.</param>
    public DmBoardViewModel(RulesEdition edition, string? saved, DiceRoller roller, Func<IReadOnlyList<Character>> party,
        Action<BoardState?, string?, bool> changed, Action<SheetChange> hurtCharacter, bool shown = false,
        Func<string, DiceExpression, Task>? roll = null, Func<AssistantRequest, CancellationToken, Task<string>>? assistant = null,
        List<Monster>? creatures = null, Action? creaturesChanged = null, List<SavedMap>? maps = null, CreatureTranslationStore? translations = null)
    {
        _creatures = creatures ?? [];
        _maps = maps ?? [];
        _translator = assistant is null ? null : new CreatureTranslator(assistant, translations ?? CreatureTranslationStore.InMemory(), edition);
        _creaturesChanged = creaturesChanged;
        _edition = edition;
        _isShown = shown;
        _roll = roll;
        _assistant = assistant;
        _roller = roller;
        _party = party;
        _changed = changed;
        _hurtCharacter = hurtCharacter;
        Board = new CombatBoardViewModel(_ => true, (_, _) => { }, MoveAsync, isDm: true)
        {
            CellClicked = Paint, CellDragged = PaintOn, StrokeEnded = EndStroke, FogMode = BoardFogMode.Manual,
        };
        Board.TokenPicked += token => SelectedToken = Tokens.FirstOrDefault(t => t.Id == token.Id);
        _selectedTool = Tools[0];
        _selectedDifficulty = Difficulties[1];
        _selectedLight = Lights[0];
        _selectedWeather = Weathers[0];
        if (saved is not null && BoardBlock.Parse(saved, null) is { State: { } state })
            Show(state, live: false);
        FilterMonsters();
        RefreshMaps();
    }

    public CombatBoardViewModel Board { get; }

    public BoardState? State { get; private set; }

    public bool IsActive => State is not null;

    /// <summary>Changes the board, shows it, and tells the table.</summary>
    private void Set(BoardState? state, string? note = null)
    {
        Show(state);
        _changed(state, note, IsShown);
    }

    /// <summary>
    /// The board as someone else left it (the DM who runs the game from their own app): shown, with no line and no save,
    /// since that DM's table already said it.
    /// </summary>
    public void Load(BoardState? state, bool shown)
    {
        IsShown = shown;
        Show(state);
    }

    /// <summary>The DM's own creatures and maps changed under this board (the remote DM kept one): the lists follow.</summary>
    public void ReloadLibrary()
    {
        _bestiary = null;
        FilterMonsters();
        RefreshMaps();
    }

    /// <param name="live">A change made now (not the board the table opens with): the tokens show how it changed them.</param>
    private void Show(BoardState? state, bool live = true)
    {
        var selected = SelectedToken?.Id;
        var target = AttackTarget?.Id;
        State = state;
        Board.Apply(state is null ? BoardUpdate.End : new BoardUpdate(state, false), live: live);
        Tokens.Clear();
        TokenRows.Clear();
        foreach (var token in state?.InitiativeOrder ?? [])
        {
            Tokens.Add(token);
            TokenRows.Add(Row(token, state!));
        }
        SelectedToken = Tokens.FirstOrDefault(t => t.Id == selected);
        AttackTarget = Tokens.FirstOrDefault(t => t.Id == target);
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(TurnText));
        OnPropertyChanged(nameof(HasTokens));
        OnPropertyChanged(nameof(HasBackground));
        OnPropertyChanged(nameof(HasFog));
        ShowAtmosphere(state);
    }

    /// <summary>Every token under the board, in initiative order, with what the DM keeps track of.</summary>
    public ObservableCollection<BoardTokenRow> TokenRows { get; } = [];

    public bool HasTokens => TokenRows.Count > 0;

    /// <param name="hideHitPoints">For the players: a creature's hit points and armor are the DM's to know.</param>
    public static BoardTokenRow Row(BoardToken t, BoardState state, bool hideHitPoints = false)
    {
        var stats = new List<string>();
        if (t.HitPoints is { } hp && !hideHitPoints)
            stats.Add(t.MaxHitPoints is { } max ? $"PV {hp}/{max}" : $"PV {hp}");
        if (t.ArmorClass is { } ac && !hideHitPoints)
            stats.Add($"CA {ac}");
        if (t.Initiative is { } init)
            stats.Add($"Inic. {init}");
        stats.Add($"{t.Pos}");
        if (t.HitPoints == 0)
            stats.Add("caído");
        return new BoardTokenRow(t.Id, t.Name, t.Side, string.Join(" · ", stats), string.Join(", ", t.Conditions), t.Id == state.Turn);
    }

    /// <summary>Picks a token from the list under the board.</summary>
    [RelayCommand]
    private void PickRow(BoardTokenRow? row) => SelectedToken = Tokens.FirstOrDefault(t => t.Id == row?.Id);

    // --- What the players see -----------------------------------------------------------------------------------------------

    /// <summary>The players see the board only once the DM shows it; until then the DM sets it up alone.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownText))]
    private bool _isShown;

    public string ShownText => IsShown
        ? "Los jugadores ven el tablero y mueven su ficha en su turno."
        : "Los jugadores todavía no ven el tablero: armalo tranquilo y mostralo cuando quieras.";

    [RelayCommand]
    private void ShowToPlayers()
    {
        if (!Ready(out var state) || IsShown)
            return;
        IsShown = true;
        _changed(state, "🗺 El DM muestra el tablero.", true);
    }

    [RelayCommand]
    private void HideFromPlayers()
    {
        if (!IsShown)
            return;
        IsShown = false;
        _changed(State, "🗺 El DM guarda el tablero.", true);
    }

    /// <summary>"Ronda 2 · turno de Lira (le quedan 15 pies)".</summary>
    public string TurnText
    {
        get
        {
            if (State is not { } state)
                return "Sin combate. Armá un mapa para empezar.";
            if (state.Tokens.FirstOrDefault(t => t.Id == state.Turn) is not { } turn)
                return $"Ronda {state.Round} · todavía no le toca a nadie: tirá iniciativa y pasá al primer turno.";
            return $"Ronda {state.Round} · turno de {turn.Name} (le quedan {BoardRules.Remaining(state, turn)} pies)";
        }
    }

    // --- The map ------------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private int _mapWidth = BoardEdits.DefaultWidth;

    [ObservableProperty]
    private int _mapHeight = BoardEdits.DefaultHeight;

    /// <summary>A new empty map, or the same one at the new size.</summary>
    [RelayCommand]
    private void ResizeMap() => Set(BoardEdits.Resize(State, MapWidth, MapHeight),
        State is null ? "El DM arma el tablero." : null);

    [RelayCommand]
    private void EndCombat()
    {
        if (State is not null)
            Set(null, "Termina el combate.");
    }

    // --- The map's picture --------------------------------------------------------------------------------------------------

    /// <summary>
    /// Brings a picture from this PC (its path) into the table's pictures and gives its file name. Set by the table; a remote
    /// DM's goes up to the host's PC first. Throws <see cref="Images.ImageImportException"/> with what went wrong.
    /// </summary>
    public Func<string, Task<string>>? ImportPicture { get; set; }

    /// <summary>The map has a picture under it.</summary>
    public bool HasBackground => State?.Background is not null;

    /// <summary>A picture from this PC under the map, stretched to cover it.</summary>
    [RelayCommand]
    private async Task ChooseBackgroundAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || ImportPicture is null || !Ready(out _))
            return;
        try
        {
            Status = "Poniendo la imagen…";
            UseBackground(await ImportPicture(path));
        }
        catch (Images.ImageImportException ex)
        {
            Status = ex.Message;
        }
        catch (Exception ex) when (ex is Lobby.LobbyException or IOException or UnauthorizedAccessException)
        {
            Status = $"No pude usar la imagen: {ex.Message}";
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Lays a picture of this table (its file name: one the DM brought, or Claude drew) under the map.</summary>
    public void UseBackground(string name)
    {
        if (!Ready(out var state))
            return;
        Status = "La imagen quedó debajo del mapa. Pintá igual las paredes y el terreno: son los que cuentan para moverse.";
        Set(state with { Background = name });
    }

    [RelayCommand]
    private void ClearBackground()
    {
        if (State is not { Background: not null } state)
            return;
        Status = null;
        Set(state with { Background = null });
    }

    // --- Saved maps ---------------------------------------------------------------------------------------------------------

    public const int MaxMaps = 50;

    /// <summary>The DM's painted maps in this campaign, to use again.</summary>
    public ObservableCollection<SavedMap> SavedMaps { get; } = [];

    public bool HasSavedMaps => SavedMaps.Count > 0;

    [ObservableProperty]
    private SavedMap? _selectedSavedMap;

    /// <summary>The name to keep the map under; the same name replaces that map.</summary>
    [ObservableProperty]
    private string _mapName = "";

    partial void OnSelectedSavedMapChanged(SavedMap? value)
    {
        if (value is not null)
            MapName = value.Name;
    }

    private void RefreshMaps()
    {
        var selected = SelectedSavedMap?.Name;
        SavedMaps.Clear();
        foreach (var map in _maps.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
            SavedMaps.Add(map);
        SelectedSavedMap = SavedMaps.FirstOrDefault(m => string.Equals(m.Name, selected, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(HasSavedMaps));
    }

    /// <summary>Keeps the map as painted now (size and terrain, without the tokens) in the campaign.</summary>
    [RelayCommand]
    private void SaveMap()
    {
        if (!Ready(out var state))
            return;
        var name = MapName.Trim();
        if (name.Length == 0 || name.Length > SavedMap.MaxName || name.Contains('`'))
        {
            Status = $"Ponele un nombre al mapa (hasta {SavedMap.MaxName} caracteres).";
            return;
        }
        var replaced = _maps.RemoveAll(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) > 0;
        if (!replaced && _maps.Count >= MaxMaps)
        {
            Status = $"Ya tenés {MaxMaps} mapas guardados: borrá alguno primero.";
            return;
        }
        _maps.Add(SavedMap.From(name, state));
        _creaturesChanged?.Invoke();
        RefreshMaps();
        SelectedSavedMap = SavedMaps.FirstOrDefault(m => m.Name == name);
        Status = replaced ? $"Mapa «{name}» actualizado." : $"Mapa «{name}» guardado en la campaña.";
    }

    /// <summary>Puts a saved map on the board: its size and terrain. The tokens stay; one off the map or on a wall goes to the nearest free square.</summary>
    [RelayCommand]
    private void LoadMap()
    {
        if (SelectedSavedMap is not { } map || map.ToState() is not { } saved)
            return;
        var next = (State ?? new BoardState { Round = 1 }) with
        {
            Width = saved.Width, Height = saved.Height, Terrain = saved.Terrain, Background = saved.Background, Fog = saved.Fog,
            Light = saved.Light, Weather = saved.Weather,
        };
        foreach (var token in next.Tokens.Where(t => !next.Fits(t, t.Pos) || t.Squares.Any(s => next.TerrainAt(s) == TerrainKind.Wall)).ToList())
        {
            var board = next;
            var free = Enumerable.Range(0, board.Width).SelectMany(col => Enumerable.Range(0, board.Height).Select(row => new GridPos(col, row)))
                .Where(p => board.Fits(token, p) && token.SquaresAt(p).All(s => board.TerrainAt(s) != TerrainKind.Wall && board.TokenAt(s, token.Id) is null))
                .OrderBy(p => Math.Max(Math.Abs(p.Col - token.Pos.Col), Math.Abs(p.Row - token.Pos.Row))).Cast<GridPos?>().FirstOrDefault();
            next = free is { } square
                ? BoardEdits.Update(next, token.Id, t => t with { Pos = square })
                : next with { Tokens = next.Tokens.Where(t => t.Id != token.Id).ToList() };
        }
        (MapWidth, MapHeight) = (next.Width, next.Height);
        Status = null;
        Set(next, State is null ? "El DM arma el tablero." : null);
    }

    [RelayCommand]
    private void DeleteMap()
    {
        if (SelectedSavedMap is not { } map)
            return;
        _maps.RemoveAll(m => string.Equals(m.Name, map.Name, StringComparison.OrdinalIgnoreCase));
        _creaturesChanged?.Invoke();
        RefreshMaps();
        Status = $"Mapa «{map.Name}» borrado.";
    }

    // --- Light and weather ---------------------------------------------------------------------------------------------------

    public IReadOnlyList<LightOption> Lights { get; } =
        Enum.GetValues<BoardLight>().Select(l => new LightOption(l, BoardAtmosphere.Name(l))).ToList();

    public IReadOnlyList<WeatherOption> Weathers { get; } =
        Enum.GetValues<BoardWeather>().Select(w => new WeatherOption(w, BoardAtmosphere.Name(w))).ToList();

    /// <summary>How the place is lit: at night and in darkness only the party's torches light the board.</summary>
    [ObservableProperty]
    private LightOption _selectedLight;

    /// <summary>Rain, snow, mist... over the board.</summary>
    [ObservableProperty]
    private WeatherOption _selectedWeather;

    // The lists are following the board (not the DM picking), so the board is not set again.
    private bool _showingAtmosphere;

    partial void OnSelectedLightChanged(LightOption value)
    {
        if (_showingAtmosphere || value is null)
            return;
        if (!Ready(out var state))
            ShowAtmosphere(null);
        else if (state.Light != value.Value)
            Set(state with { Light = value.Value });
    }

    partial void OnSelectedWeatherChanged(WeatherOption value)
    {
        if (_showingAtmosphere || value is null)
            return;
        if (!Ready(out var state))
            ShowAtmosphere(null);
        else if (state.Weather != value.Value)
            Set(state with { Weather = value.Value });
    }

    private void ShowAtmosphere(BoardState? state)
    {
        var was = _showingAtmosphere;
        _showingAtmosphere = true;
        try
        {
            SelectedLight = Lights.First(l => l.Value == (state?.Light ?? BoardLight.Day));
            SelectedWeather = Weathers.First(w => w.Value == (state?.Weather ?? BoardWeather.None));
        }
        finally
        {
            _showingAtmosphere = was;
        }
    }

    // --- Fog of war ----------------------------------------------------------------------------------------------------------

    /// <summary>Some squares are covered: the players see nothing there, nor whoever stands in them.</summary>
    public bool HasFog => State?.Fog.Count > 0;

    /// <summary>The whole map under fog, to uncover it as the party explores.</summary>
    [RelayCommand]
    private void CoverAll()
    {
        if (!Ready(out var state))
            return;
        Status = "Todo el mapa quedó bajo la niebla. Destapá lo que vean con «Destapar la niebla» o «Destapar lo que ve el grupo».";
        Set(BoardEdits.Cover(state, BoardEdits.All(state), true));
    }

    [RelayCommand]
    private void UncoverAll()
    {
        if (State is not { Fog.Count: > 0 } state)
            return;
        Status = null;
        Set(state with { Fog = new HashSet<GridPos>() });
    }

    /// <summary>
    /// Uncovers what the party's characters see from where they stand: whatever no wall hides from them (doors and creatures do
    /// not). The rest stays as it was.
    /// </summary>
    [RelayCommand]
    private void RevealSight()
    {
        if (!Ready(out var state))
            return;
        if (!state.Tokens.Any(t => t.Side == TokenSide.Party))
        {
            Status = "Primero poné al grupo en el tablero.";
            return;
        }
        var sight = FogOfWar.Sight(state);
        var seen = BoardEdits.All(state).Where(p => sight.At(p) == FogLevel.Clear).ToList();
        Status = seen.Any(state.Fog.Contains) ? null : "El grupo ya ve todo lo que tiene a la vista.";
        if (seen.Any(state.Fog.Contains))
            Set(BoardEdits.Cover(state, seen, false));
    }

    /// <summary>Whether the players do not see this token now (it stands in the fog), so the table's lines leave it out.</summary>
    private static bool Unseen(BoardState state, BoardToken token) =>
        state.Fog.Count > 0 && !FogOfWar.Manual(state).Shows(token);

    public IReadOnlyList<PaintTool> Tools { get; } =
    [
        new(null, "Mover fichas"),
        new(TerrainKind.Wall, "Pintar pared"),
        new(TerrainKind.Difficult, "Pintar terreno difícil"),
        new(TerrainKind.Water, "Pintar agua"),
        new(TerrainKind.Door, "Pintar puerta"),
        new(TerrainKind.Hazard, "Pintar peligro"),
        new(TerrainKind.Open, "Borrar terreno"),
        new(null, "Tapar con niebla", Fog: true),
        new(null, "Destapar la niebla", Fog: false),
    ];

    [ObservableProperty]
    private PaintTool _selectedTool;

    /// <summary>What the stroke started by the last press does: paint its terrain, or clear it (the first square had it).</summary>
    private TerrainKind? _stroke;

    /// <summary>The press: a square with that terrain is cleared, any other gets it, and the drag that follows does the same.</summary>
    private void Paint(GridPos pos)
    {
        _stroke = null;
        if (State is not { } state)
            return;
        if (SelectedTool.Fog is { } cover)
        {
            PaintFog(pos, cover);
            return;
        }
        if (SelectedTool.Kind is not { } kind)
            return;
        _stroke = kind == TerrainKind.Open || state.TerrainAt(pos) == kind ? TerrainKind.Open : kind;
        PaintSquare(pos, _stroke.Value);
    }

    /// <summary>One square covered or uncovered, drawn at once; like the terrain, the board is kept when the stroke ends.</summary>
    private void PaintFog(GridPos pos, bool cover)
    {
        if (State is not { } state || state.Fog.Contains(pos) == cover)
            return;
        Board.PaintFog(pos, cover);
        State = Board.State;
        _strokeChanged = true;
    }

    /// <summary>One square of the stroke, drawn at once; the board is kept and the table told when the stroke ends.</summary>
    private void PaintSquare(GridPos pos, TerrainKind kind)
    {
        Board.PaintCell(pos, kind);
        State = Board.State;
        _strokeChanged = true;
    }

    private bool _strokeChanged;

    /// <summary>The DM let go of the button: the painted board is kept and published once.</summary>
    private void EndStroke()
    {
        _stroke = null;
        if (!_strokeChanged || State is not { } state)
            return;
        _strokeChanged = false;
        Set(state);
    }

    /// <summary>The mouse, still down, went over another square: the stroke paints (or clears) it, never toggles it back.</summary>
    private void PaintOn(GridPos pos)
    {
        if (SelectedTool.Fog is { } cover)
        {
            PaintFog(pos, cover);
            return;
        }
        if (State is not { } state || _stroke is not { } stroke || SelectedTool.Kind is null)
            return;
        if (state.TerrainAt(pos) == stroke)
            return;
        PaintSquare(pos, stroke);
    }

    // --- Tokens -------------------------------------------------------------------------------------------------------------

    /// <summary>The tokens in initiative order, to pick one to change.</summary>
    public ObservableCollection<BoardToken> Tokens { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private BoardToken? _selectedToken;

    partial void OnSelectedTokenChanged(BoardToken? value)
    {
        if (value is not null)
        {
            InitiativeValue = value.Initiative ?? 0;
            TokenName = value.Name;
        }
        // A new sheet only for another creature: the same token after a change keeps what the DM was typing.
        var creature = value is { Side: not TokenSide.Party } token ? MonsterFor(token) : null;
        if (creature != TokenSheet?.Monster || creature is null)
            TokenSheet = creature is null ? null : SheetFor(creature, () => SelectedToken);
        OnPropertyChanged(nameof(CanRename));
        OnPropertyChanged(nameof(HasTokenSheet));
        OnPropertyChanged(nameof(CanPortray));
        OnPropertyChanged(nameof(HasTokenPortrait));
    }

    // --- A creature's portrait ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Keeps a picture from this PC (its path) as the portrait every token of a creature wears, or takes it away (null path);
    /// gives why not. Set by the table; a remote DM's goes up to the host's PC first.
    /// </summary>
    public Func<string, string?, Task<string?>>? CreaturePortrait { get; set; }

    /// <summary>The chosen token is a creature (a character wears the portrait on their sheet).</summary>
    public bool CanPortray => SelectedToken is { Side: not TokenSide.Party } && CreaturePortrait is not null;

    /// <summary>The chosen token wears a portrait.</summary>
    public bool HasTokenPortrait => SelectedToken is { } token && Board.FindPortrait?.Invoke(token) is not null;

    [RelayCommand]
    private Task ChooseTokenPortraitAsync(string? path) =>
        string.IsNullOrWhiteSpace(path) ? Task.CompletedTask : ChangeTokenPortraitAsync(path);

    [RelayCommand]
    private Task ClearTokenPortraitAsync() => ChangeTokenPortraitAsync(null);

    private async Task ChangeTokenPortraitAsync(string? path)
    {
        if (SelectedToken is not { Side: not TokenSide.Party } token || CreaturePortrait is null)
            return;
        Status = path is null ? "Sacando el retrato…" : "Poniendo el retrato…";
        var why = await CreaturePortrait(ImageStudio.CreatureOf(token), path);
        Status = why ?? (path is null ? "Listo: esa criatura vuelve a mostrar sus iniciales." : "Listo: todas las fichas de esa criatura llevan el retrato.");
        Board.RefreshPictures();
        OnPropertyChanged(nameof(HasTokenPortrait));
    }

    // --- Names --------------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private string _tokenName = "";

    /// <summary>Only creatures and others are renamed: a character is called as on their sheet.</summary>
    public bool CanRename => SelectedToken is { Side: not TokenSide.Party };

    [RelayCommand]
    private void RenameToken()
    {
        if (State is not { } state || SelectedToken is not { } token)
            return;
        if (token.Side == TokenSide.Party)
        {
            Status = "Los personajes se llaman como en su hoja.";
            return;
        }
        Status = null;
        Set(BoardEdits.Rename(state, token.Id, TokenName));
    }

    // --- Stat blocks ---------------------------------------------------------------------------------------------------------

    /// <summary>The chosen token's creature, to read, roll from and change. Null for a character or a token with no creature.</summary>
    [ObservableProperty]
    private CreatureSheetViewModel? _tokenSheet;

    public bool HasTokenSheet => TokenSheet is not null;

    /// <summary>The creature picked in the bestiary, before it goes on the board.</summary>
    [ObservableProperty]
    private CreatureSheetViewModel? _bestiarySheet;

    /// <summary>Whom the chosen creature attacks: its label says it, with the target's armor class to compare.</summary>
    [ObservableProperty]
    private BoardToken? _attackTarget;

    /// <summary>
    /// The creatures' rolls (attacks, saves, checks) go to the players too. Off by default: what the DM rolls for the
    /// creatures stays behind the screen.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CreatureRollsHint))]
    private bool _showCreatureRolls;

    public string CreatureRollsHint => ShowCreatureRolls
        ? "Los jugadores ven las tiradas de las criaturas."
        : "Las tiradas de las criaturas las ves solo vos.";

    /// <param name="token">The token this sheet is for (null in the bestiary): it names the rolls and takes the DM's changes.</param>
    private CreatureSheetViewModel SheetFor(Monster monster, Func<BoardToken?>? token = null, bool autoTranslate = true) => new(monster, _roll,
        who: () => token?.Invoke()?.Name ?? monster.Name,
        target: () => AttackTarget is { } target && target.Id != token?.Invoke()?.Id
            ? target.ArmorClass is { } ac ? $"{target.Name} (CA {ac})" : target.Name
            : null,
        save: edited => KeepCreature(edited, token?.Invoke()), translator: _translator, autoTranslate: autoTranslate,
        distance: () => token?.Invoke() is { } from && AttackTarget is { } to && to.Id != from.Id
            && State?.Tokens.FirstOrDefault(t => t.Id == from.Id) is { } a && State.Tokens.FirstOrDefault(t => t.Id == to.Id) is { } b
            ? a.FeetTo(b)
            : null);

    /// <summary>
    /// Keeps the DM's version of a creature in the campaign (replacing one with the same name), and when it was changed from a
    /// token on the board, that token takes its name, hit points, armor and speed.
    /// </summary>
    private string? KeepCreature(Monster edited, BoardToken? token)
    {
        if (Combat.Bestiary.For(_edition).FirstOrDefault(m => !m.IsCustom
                && (string.Equals(m.Name, edited.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(m.SpanishName, edited.Name, StringComparison.OrdinalIgnoreCase))) is { } other
            && edited.Base is { } baseName && !string.Equals(baseName, other.Name, StringComparison.OrdinalIgnoreCase))
            return $"«{edited.Name}» ya es otra criatura del bestiario: elegí otro nombre.";
        _creatures.RemoveAll(c => string.Equals(c.Name, edited.Name, StringComparison.OrdinalIgnoreCase));
        _creatures.Insert(0, edited);
        _bestiary = null;
        _creaturesChanged?.Invoke();
        FilterMonsters();
        if (token is not null && State is { } state && state.Tokens.Any(t => t.Id == token.Id))
        {
            Set(BoardEdits.Update(state, token.Id, t => t with
            {
                Creature = edited.Name, ArmorClass = edited.ArmorClass, Speed = edited.Speed, MaxHitPoints = edited.HitPoints, Size = edited.Squares,
                // Unhurt, it stays unhurt; hurt, it keeps what it lost.
                HitPoints = t.HitPoints is { } hp && t.MaxHitPoints is { } max ? Math.Clamp(edited.HitPoints - (max - hp), 0, edited.HitPoints) : edited.HitPoints,
            }));
        }
        return null;
    }

    /// <summary>Takes a creature of the DM's out of the campaign; the SRD one with that name, if any, is back.</summary>
    [RelayCommand]
    private void DeleteCreature()
    {
        if (SelectedMonster is not { IsCustom: true } monster)
            return;
        _creatures.RemoveAll(c => string.Equals(c.Name, monster.Name, StringComparison.OrdinalIgnoreCase));
        _bestiary = null;
        _creaturesChanged?.Invoke();
        SelectedMonster = null;
        FilterMonsters();
    }

    public bool HasSelection => SelectedToken is not null;

    [ObservableProperty]
    private string? _status;

    private bool Ready(out BoardState state)
    {
        state = State!;
        if (State is not null)
            return true;
        Status = "Primero armá el mapa.";
        return false;
    }

    /// <summary>Every party member not on the board yet, from their sheets.</summary>
    [RelayCommand]
    private void AddParty()
    {
        if (!Ready(out var state))
            return;
        var added = new List<string>();
        foreach (var member in _party().Where(c => !state.Tokens.Any(t => BoardBlock.IsFor(t, c.Name))))
        {
            if (BoardEdits.Add(state, PartyToken(member)) is not { } next)
                break;
            state = next;
            added.Add(member.Name);
        }
        Status = added.Count == 0 ? "El grupo ya está en el tablero." : null;
        if (added.Count > 0)
            Set(state);
    }

    private static BoardToken PartyToken(Character c) => new()
    {
        Id = BoardBlock.Slug(c.Name), Name = c.Name, Side = TokenSide.Party, HitPoints = c.HitPoints, MaxHitPoints = c.MaxHitPoints,
        ArmorClass = c.ArmorClass, Speed = c.Speed,
    };

    /// <summary>A party member's sheet changed: their token shows the same hit points.</summary>
    public void SyncCharacter(Character character)
    {
        if (State?.Tokens.FirstOrDefault(t => t.Side == TokenSide.Party && BoardBlock.IsFor(t, character.Name)) is not { } token)
            return;
        if (token.HitPoints == character.HitPoints && token.MaxHitPoints == character.MaxHitPoints)
            return;
        Set(BoardEdits.Update(State, token.Id, t => t with { HitPoints = character.HitPoints, MaxHitPoints = character.MaxHitPoints }));
    }

    [RelayCommand]
    private void RemoveToken()
    {
        if (State is { } state && SelectedToken is { } token)
            Set(BoardEdits.Remove(state, token.Id));
    }

    /// <summary>Hit points to take off or give back.</summary>
    [ObservableProperty]
    private int _amount = 5;

    [RelayCommand]
    private void Damage() => ChangeHitPoints(Math.Abs(Amount));

    [RelayCommand]
    private void Heal() => ChangeHitPoints(-Math.Abs(Amount));

    private void ChangeHitPoints(int damage)
    {
        if (State is not { } state || SelectedToken is not { } token || damage == 0)
            return;
        if (token.HitPoints is null)
        {
            Status = $"{token.Name} no tiene puntos de golpe en el tablero.";
            return;
        }
        var hurt = BoardEdits.Hurt(token, damage);
        Status = null;
        // A party member's hit points live on their sheet, so the change goes there (and the log), and the token follows.
        if (token.Side == TokenSide.Party && _party().FirstOrDefault(c => BoardBlock.IsFor(token, c.Name)) is { } member)
        {
            _hurtCharacter(new SheetChange(member.Name) { HitPoints = hurt.HitPoints });
            return;
        }
        var line = hurt.HitPoints == 0 && !Unseen(state, token) ? $"{token.Name} cae." : null;
        Set(BoardEdits.Update(state, token.Id, _ => hurt), line);
    }

    [ObservableProperty]
    private string _condition = "";

    /// <summary>The 5e conditions, in Spanish, to pick from (any text works too).</summary>
    public IReadOnlyList<string> Conditions { get; } =
    [
        "Agarrado", "Apresado", "Asustado", "Aturdido", "Cegado", "Derribado", "Encantado", "Ensordecido", "Envenenado", "Incapacitado",
        "Inconsciente", "Invisible", "Paralizado", "Petrificado", "Concentración", "Esquivando",
    ];

    [RelayCommand]
    private void ToggleCondition()
    {
        if (State is { } state && SelectedToken is { } token && Condition.Trim().Length > 0)
            Set(BoardEdits.Update(state, token.Id, t => BoardEdits.ToggleCondition(t, Condition.Length > 40 ? Condition[..40] : Condition)));
    }

    [ObservableProperty]
    private int _initiativeValue;

    [RelayCommand]
    private void SetInitiative()
    {
        if (State is { } state && SelectedToken is { } token)
            Set(BoardEdits.Update(state, token.Id, t => t with { Initiative = InitiativeValue }));
    }

    /// <summary>
    /// Rolls initiative for every token that has none yet: d20 plus the creature's bonus from the bestiary, or the character's
    /// Dexterity. Players who would rather roll their own are asked with "Pedir una tirada" and the DM types it in.
    /// </summary>
    [RelayCommand]
    private void RollInitiative()
    {
        if (!Ready(out var state))
            return;
        var rolled = new List<BoardToken>();
        var party = _party();
        foreach (var token in state.Tokens.Where(t => t.Initiative is null))
        {
            var bonus = party.FirstOrDefault(c => BoardBlock.IsFor(token, c.Name))?.Initiative ?? MonsterFor(token)?.Initiative ?? 0;
            var total = _roller.RollDie(20) + bonus;
            state = BoardEdits.Update(state, token.Id, t => t with { Initiative = total });
            rolled.Add(token);
        }
        if (rolled.Count == 0)
        {
            Status = "Todos tienen iniciativa. Para cambiar una, elegí la ficha y escribila.";
            return;
        }
        // Whoever waits in the fog rolls too, but the table does not hear of them.
        var told = rolled.Where(t => !Unseen(state, t)).Select(t => $"{t.Name} {state.Tokens.First(x => x.Id == t.Id).Initiative}").ToList();
        var hidden = rolled.Count - told.Count;
        Status = hidden > 0 ? $"Tiraste también para {hidden} en la niebla: los jugadores no los ven en la iniciativa." : null;
        Set(state, told.Count == 0 ? null : "Iniciativa: " + string.Join(", ", told) + ".");
    }

    [RelayCommand]
    private void NextTurn()
    {
        if (!Ready(out var state))
            return;
        var next = BoardEdits.NextTurn(state);
        var turn = next.Tokens.FirstOrDefault(t => t.Id == next.Turn);
        Set(next, turn is null ? null : Unseen(next, turn) ? $"Ronda {next.Round} · turno de alguien que no ven." : $"Ronda {next.Round} · turno de {turn.Name}.");
    }

    /// <summary>A token dragged by the DM: anywhere, at any time.</summary>
    private Task<string?> MoveAsync(BoardToken token, GridPos target)
    {
        if (State is not { } state)
            return Task.FromResult<string?>("No hay tablero.");
        // A big creature dropped near the edge stays whole on the map.
        target = new GridPos(Math.Clamp(target.Col, 0, Math.Max(0, state.Width - token.Size)), Math.Clamp(target.Row, 0, Math.Max(0, state.Height - token.Size)));
        Set(BoardEdits.Update(state, token.Id, t => t with { Pos = target }));
        return Task.FromResult<string?>(null);
    }

    /// <summary>
    /// A player moved their character's token. The rules are checked again on this board (the player's app may be a moment
    /// behind). Returns the line for the table, or why not as <c>Refusal</c>.
    /// </summary>
    public (string? Line, string? Refusal) PlayerMove(string character, string square)
    {
        if (State is not { } state)
            return (null, "No hay combate en el tablero.");
        if (state.Tokens.FirstOrDefault(t => BoardBlock.IsFor(t, character)) is not { } token)
            return (null, $"{character} no está en el tablero.");
        if (!GridPos.TryParse(square, out var target))
            return (null, "Esa casilla no existe.");
        var (refusal, cost) = BoardRules.Check(state, token, target);
        if (refusal is not null)
            return (null, refusal);
        var line = $"🗺 {token.Name}: {token.Pos} → {target} ({cost} pies)";
        Set(BoardRules.Move(state, token, target, cost));
        return (line, null);
    }

    // --- Bestiary -----------------------------------------------------------------------------------------------------------

    private IReadOnlyList<Monster>? _bestiary;

    /// <summary>The DM's own creatures first, then the SRD's (one the DM changed under the same name is only theirs).</summary>
    private IReadOnlyList<Monster> Bestiary => _bestiary ??= _creatures
        .Concat(Combat.Bestiary.For(_edition).Where(m => !_creatures.Any(c => string.Equals(c.Name, m.Name, StringComparison.OrdinalIgnoreCase))))
        .ToList();

    [ObservableProperty]
    private string _monsterFilter = "";

    partial void OnMonsterFilterChanged(string value) => FilterMonsters();

    public ObservableCollection<Monster> Monsters { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDeleteCreature))]
    private Monster? _selectedMonster;

    // The search picks its first match by itself: that one waits for «Traducir» (a call to Claude per keystroke would be too many).
    private bool _picking;

    partial void OnSelectedMonsterChanged(Monster? value) => BestiarySheet = value is null ? null : SheetFor(value, autoTranslate: !_picking);

    public bool CanDeleteCreature => SelectedMonster is { IsCustom: true };

    /// <summary>Each creature put on the board gets its hit points rolled from its hit dice, instead of the average.</summary>
    [ObservableProperty]
    private bool _rollHitPoints;

    [ObservableProperty]
    private int _monsterCount = 1;

    private void FilterMonsters()
    {
        var words = MonsterFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Monsters.Clear();
        bool InName(Monster m) => words.All(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || m.SpanishName.Contains(w, StringComparison.OrdinalIgnoreCase));
        var found = Bestiary.Where(m => words.All(w => Matches(m, w) || m.Challenge == w));
        // Names that have every word first, then those found by type or challenge.
        foreach (var monster in found.OrderBy(m => InName(m) ? 0 : 1))
            Monsters.Add(monster);
        if (SelectedMonster is null || !Monsters.Contains(SelectedMonster))
        {
            _picking = true;
            SelectedMonster = Monsters.FirstOrDefault(m => string.Equals(m.Name, SelectedMonster?.Name, StringComparison.OrdinalIgnoreCase)) ?? Monsters.FirstOrDefault();
            _picking = false;
        }
    }

    /// <summary>A word of a search in the creature's name or type, in English or in Spanish.</summary>
    private static bool Matches(Monster m, string word) =>
        m.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || m.SpanishName.Contains(word, StringComparison.OrdinalIgnoreCase)
        || m.Kind.Contains(word, StringComparison.OrdinalIgnoreCase) || CreatureSpanish.Kind(m.Kind).Contains(word, StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private void AddMonsters()
    {
        if (SelectedMonster is { } monster)
            AddGroups([new EncounterGroup(monster, Math.Clamp(MonsterCount, 1, Combat.Bestiary.MaxCreatures))]);
    }

    private void AddGroups(IReadOnlyList<EncounterGroup> groups)
    {
        if (!Ready(out var state))
            return;
        var added = 0;
        foreach (var group in groups)
        {
            for (var i = 0; i < group.Count; i++)
            {
                if (BoardEdits.Add(state, MonsterToken(group.Monster, group.Count > 1 ? i + 1 : null, RolledHitPoints(group.Monster))) is not { } next)
                {
                    Status = "No queda lugar en el mapa.";
                    break;
                }
                state = next;
                added++;
            }
        }
        if (added > 0)
            Set(state);
    }

    private static BoardToken MonsterToken(Monster monster, int? number, int? hitPoints = null) => new()
    {
        Id = BoardBlock.Slug(monster.Name), Name = number is { } n ? $"{monster.SpanishName} {n}" : monster.SpanishName, Side = TokenSide.Enemy,
        HitPoints = hitPoints ?? monster.HitPoints, MaxHitPoints = hitPoints ?? monster.HitPoints, ArmorClass = monster.ArmorClass, Speed = monster.Speed,
        Creature = monster.Name, Size = monster.Squares,
    };

    /// <summary>The creature's hit dice rolled ("3d6" or "17d12 + 85"), with «PV al azar» on; null for the average.</summary>
    private int? RolledHitPoints(Monster monster)
    {
        if (!RollHitPoints || !DiceExpression.TryParse(monster.HitDice.Replace(" ", "").Replace('−', '-'), out var dice))
            return null;
        var total = dice.Modifier;
        for (var i = 0; i < dice.Count; i++)
            total += _roller.RollDie(dice.Sides);
        return Math.Max(1, total);
    }

    [GeneratedRegex(@"\s+\d+$")]
    private static partial Regex Number();

    /// <summary>The creature a token was made from: "Goblin 2" is a Goblin.</summary>
    private Monster? MonsterFor(BoardToken token)
    {
        var name = token.Creature ?? Number().Replace(token.Name, "");
        return Bestiary.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? Bestiary.FirstOrDefault(m => string.Equals(m.SpanishName, name, StringComparison.OrdinalIgnoreCase));
    }

    // --- Random encounters --------------------------------------------------------------------------------------------------

    public IReadOnlyList<DifficultyOption> Difficulties { get; } =
    [
        new(EncounterDifficulty.Low, "Fácil"),
        new(EncounterDifficulty.Moderate, "Moderado"),
        new(EncounterDifficulty.High, "Difícil"),
    ];

    [ObservableProperty]
    private DifficultyOption _selectedDifficulty;

    /// <summary>Limits the encounter to creatures whose name or type has these words ("undead", "goblin"); empty takes any.</summary>
    [ObservableProperty]
    private string _encounterTheme = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEncounter))]
    private Encounter? _encounter;

    public bool HasEncounter => Encounter is { Groups.Count: > 0 };

    /// <summary>The party's level (the average) and size, without the DM's companions.</summary>
    private (int Level, int Characters) PartyFigures()
    {
        var party = _party().Where(c => c.Controller != CharacterController.Claude).ToList();
        return (party.Count == 0 ? 1 : (int)Math.Round(party.Average(c => c.Level)), Math.Max(1, party.Count));
    }

    /// <summary>A random encounter for the party: their level and size, the difficulty, and the theme if any.</summary>
    [RelayCommand]
    private void GenerateEncounter()
    {
        var (level, characters) = PartyFigures();
        EncounterNote = null;
        var words = EncounterTheme.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pool = words.Length == 0 ? null : Bestiary.Where(m => words.Any(w => Matches(m, w))).ToList();
        Encounter = Combat.Bestiary.Random(_edition, level, characters, SelectedDifficulty.Value, new Random(_roller.RollDie(int.MaxValue - 1)), pool);
        Status = HasEncounter ? null : "No encontré criaturas para ese tema y ese nivel.";
    }

    public bool CanSuggest => _assistant is not null;

    /// <summary>What the DM tells Claude about the fight: the place, who they are, why they fight.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SuggestEncounterCommand))]
    private string _situation = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SuggestEncounterCommand))]
    private bool _isSuggesting;

    /// <summary>Claude's one line on how the creatures fight.</summary>
    [ObservableProperty]
    private string? _encounterNote;

    private bool CanSuggestEncounter() => _assistant is not null && !IsSuggesting && Situation.Trim().Length > 0;

    /// <summary>
    /// Claude picks the creatures for the situation the DM describes, from the edition's SRD creatures within the party's XP
    /// budget for the difficulty; the app checks every name and the budget before showing it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSuggestEncounter))]
    private async Task SuggestEncounterAsync()
    {
        if (_assistant is null)
            return;
        var (level, characters) = PartyFigures();
        var budget = Combat.Bestiary.Budget(level, characters, SelectedDifficulty.Value);
        // Creatures far below the party only pad the list.
        var pool = Bestiary.Where(m => m.Experience > 0 && m.Experience <= budget && m.Experience * Combat.Bestiary.MaxCreatures * 4 >= budget).ToList();
        var reference = $"Party: {characters} characters of level {level}. Difficulty: {SelectedDifficulty.Value}. XP budget: {budget}.\n" +
            "Creatures (name · XP · type):\n" + string.Join("\n", pool.Select(m => $"{m.Name} · {m.Experience} · {m.Kind}"));
        IsSuggesting = true;
        Status = "Claude está armando el encuentro…";
        try
        {
            var reply = await _assistant(new AssistantRequest(AssistantTopic.Encounter, Situation.Trim(), _edition, "", ForDm: true, Reference: reference), CancellationToken.None);
            var (encounter, note) = Combat.Bestiary.ReadEncounter(reply, pool, budget);
            Encounter = encounter;
            EncounterNote = note;
            Status = HasEncounter ? null : "Claude no eligió criaturas del bestiario. Probá describirlo de otra forma o usá el encuentro al azar.";
        }
        catch (Exception ex) when (ex is DmModelException or InvalidOperationException or IOException or TimeoutException)
        {
            Status = $"Claude no pudo armarlo: {ex.Message}";
        }
        finally
        {
            IsSuggesting = false;
        }
    }

    [RelayCommand]
    private void AddEncounter()
    {
        if (Encounter is { Groups.Count: > 0 } encounter)
            AddGroups(encounter.Groups);
    }
}
