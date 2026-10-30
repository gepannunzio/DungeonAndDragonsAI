using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Dice;

namespace DndAi.Core.ViewModels;

/// <summary>A brush for the DM's map: a terrain to paint, or none to move tokens.</summary>
public sealed record PaintTool(TerrainKind? Kind, string Name)
{
    public override string ToString() => Name;
}

public sealed record DifficultyOption(EncounterDifficulty Value, string Name)
{
    public override string ToString() => Name;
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
    private readonly Action<BoardState?, string?> _changed;
    private readonly Action<SheetChange> _hurtCharacter;

    /// <param name="saved">The board as it was saved (<see cref="Campaign.Board"/>).</param>
    /// <param name="party">The party's sheets as they are now.</param>
    /// <param name="changed">The new board (null when the fight ends) and a line for the whole table, or null.</param>
    /// <param name="hurtCharacter">Hit points of a party member change on their sheet; the token follows the sheet.</param>
    public DmBoardViewModel(RulesEdition edition, string? saved, DiceRoller roller, Func<IReadOnlyList<Character>> party,
        Action<BoardState?, string?> changed, Action<SheetChange> hurtCharacter)
    {
        _edition = edition;
        _roller = roller;
        _party = party;
        _changed = changed;
        _hurtCharacter = hurtCharacter;
        Board = new CombatBoardViewModel(_ => true, (_, _) => { }, MoveAsync, isDm: true) { CellClicked = Paint };
        Board.TokenPicked += token => SelectedToken = Tokens.FirstOrDefault(t => t.Id == token.Id);
        _selectedTool = Tools[0];
        _selectedDifficulty = Difficulties[1];
        if (saved is not null && BoardBlock.Parse(saved, null) is { State: { } state })
            Show(state);
        FilterMonsters();
    }

    public CombatBoardViewModel Board { get; }

    public BoardState? State { get; private set; }

    public bool IsActive => State is not null;

    /// <summary>Changes the board, shows it, and tells the table.</summary>
    private void Set(BoardState? state, string? note = null)
    {
        Show(state);
        _changed(state, note);
    }

    private void Show(BoardState? state)
    {
        var selected = SelectedToken?.Id;
        State = state;
        Board.Apply(state is null ? BoardUpdate.End : new BoardUpdate(state, false));
        Tokens.Clear();
        foreach (var token in state?.InitiativeOrder ?? [])
            Tokens.Add(token);
        SelectedToken = Tokens.FirstOrDefault(t => t.Id == selected);
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(TurnText));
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

    public IReadOnlyList<PaintTool> Tools { get; } =
    [
        new(null, "Mover fichas"),
        new(TerrainKind.Wall, "Pintar pared"),
        new(TerrainKind.Difficult, "Pintar terreno difícil"),
        new(TerrainKind.Water, "Pintar agua"),
        new(TerrainKind.Door, "Pintar puerta"),
        new(TerrainKind.Hazard, "Pintar peligro"),
        new(TerrainKind.Open, "Borrar terreno"),
    ];

    [ObservableProperty]
    private PaintTool _selectedTool;

    private void Paint(GridPos pos)
    {
        if (State is { } state && SelectedTool.Kind is { } kind)
            Set(BoardEdits.Paint(state, pos, kind));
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
            InitiativeValue = value.Initiative ?? 0;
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
        var line = hurt.HitPoints == 0 ? $"{token.Name} cae." : null;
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

    [RelayCommand]
    private void Dash()
    {
        if (State is { } state && SelectedToken is { } token)
            Set(BoardEdits.Update(state, token.Id, BoardEdits.Dash), $"{token.Name} corre (Dash): tiene su velocidad otra vez este turno.");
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
        var rolled = new List<string>();
        var party = _party();
        foreach (var token in state.Tokens.Where(t => t.Initiative is null))
        {
            var bonus = party.FirstOrDefault(c => BoardBlock.IsFor(token, c.Name))?.Initiative ?? MonsterFor(token)?.Initiative ?? 0;
            var total = _roller.RollDie(20) + bonus;
            state = BoardEdits.Update(state, token.Id, t => t with { Initiative = total });
            rolled.Add($"{token.Name} {total}");
        }
        if (rolled.Count == 0)
        {
            Status = "Todos tienen iniciativa. Para cambiar una, elegí la ficha y escribila.";
            return;
        }
        Status = null;
        Set(state, "Iniciativa: " + string.Join(", ", rolled) + ".");
    }

    [RelayCommand]
    private void NextTurn()
    {
        if (!Ready(out var state))
            return;
        var next = BoardEdits.NextTurn(state);
        var turn = next.Tokens.FirstOrDefault(t => t.Id == next.Turn);
        Set(next, turn is null ? null : $"Ronda {next.Round} · turno de {turn.Name}.");
    }

    /// <summary>A token dragged by the DM: anywhere, at any time.</summary>
    private Task<string?> MoveAsync(BoardToken token, GridPos target)
    {
        if (State is not { } state)
            return Task.FromResult<string?>("No hay tablero.");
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

    private IReadOnlyList<Monster> Bestiary => _bestiary ??= Combat.Bestiary.For(_edition);

    [ObservableProperty]
    private string _monsterFilter = "";

    partial void OnMonsterFilterChanged(string value) => FilterMonsters();

    public ObservableCollection<Monster> Monsters { get; } = [];

    [ObservableProperty]
    private Monster? _selectedMonster;

    [ObservableProperty]
    private int _monsterCount = 1;

    private void FilterMonsters()
    {
        var words = MonsterFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Monsters.Clear();
        bool InName(Monster m) => words.All(w => m.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
        var found = Bestiary.Where(m => words.All(w =>
            m.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || m.Kind.Contains(w, StringComparison.OrdinalIgnoreCase) || m.Challenge == w));
        // Names that have every word first, then those found by type or challenge.
        foreach (var monster in found.OrderBy(m => InName(m) ? 0 : 1))
            Monsters.Add(monster);
        if (SelectedMonster is null || !Monsters.Contains(SelectedMonster))
            SelectedMonster = Monsters.FirstOrDefault();
    }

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
                if (BoardEdits.Add(state, MonsterToken(group.Monster, group.Count > 1 ? i + 1 : null)) is not { } next)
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

    private static BoardToken MonsterToken(Monster monster, int? number) => new()
    {
        Id = BoardBlock.Slug(monster.Name), Name = number is { } n ? $"{monster.Name} {n}" : monster.Name, Side = TokenSide.Enemy,
        HitPoints = monster.HitPoints, MaxHitPoints = monster.HitPoints, ArmorClass = monster.ArmorClass, Speed = monster.Speed,
    };

    [GeneratedRegex(@"\s+\d+$")]
    private static partial Regex Number();

    /// <summary>The creature a token was made from: "Goblin 2" is a Goblin.</summary>
    private Monster? MonsterFor(BoardToken token)
    {
        var name = Number().Replace(token.Name, "");
        return Bestiary.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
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

    /// <summary>A random encounter for the party: their level and size, the difficulty, and the theme if any.</summary>
    [RelayCommand]
    private void GenerateEncounter()
    {
        var party = _party().Where(c => c.Controller != CharacterController.Claude).ToList();
        var level = party.Count == 0 ? 1 : (int)Math.Round(party.Average(c => c.Level));
        var words = EncounterTheme.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pool = words.Length == 0 ? null : Bestiary.Where(m => words.Any(w =>
            m.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || m.Kind.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        Encounter = Combat.Bestiary.Random(_edition, level, Math.Max(1, party.Count), SelectedDifficulty.Value, new Random(_roller.RollDie(int.MaxValue - 1)), pool);
        Status = HasEncounter ? null : "No encontré criaturas para ese tema y ese nivel.";
    }

    [RelayCommand]
    private void AddEncounter()
    {
        if (Encounter is { Groups.Count: > 0 } encounter)
            AddGroups(encounter.Groups);
    }
}
