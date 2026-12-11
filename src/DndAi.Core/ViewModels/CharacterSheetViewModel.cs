using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Characters;
using DndAi.Core.Dice;

namespace DndAi.Core.ViewModels;

/// <summary>A roll the sheet offers with one click, such as "Sigilo +5".</summary>
/// <param name="Detail">A hint next to the name, such as the skill's ability ("Des").</param>
public sealed record SheetRoll(string Name, string Label, DiceExpression Expression, bool Proficient = false, string Detail = "")
{
    public string ModifierText => AbilityScoreViewModel.Signed(Expression.Modifier);

    /// <summary>The dice as written on paper: "1d8+3".</summary>
    public string DiceText => CharacterSheetViewModel.Written(Expression);
}

/// <summary>An ability box: the big modifier, the score in the oval, and the check it rolls.</summary>
public sealed record SheetAbility(string Name, string Short, int Score, SheetRoll Check)
{
    public string ModifierText => Check.ModifierText;
}

/// <summary>A row of the attacks table, with its attack and damage rolls.</summary>
public sealed record SheetAttack(string Name, string Notes, SheetRoll Hit, SheetRoll Damage, string DamageType)
{
    public string DamageText => $"{Damage.DiceText} {DamageType}";
}

public sealed record SheetValue(string Label, string Value);

/// <summary>How hurt a character is, which colors the hit points bar.</summary>
public enum HitPointsState
{
    Healthy,

    /// <summary>At half their hit points or less.</summary>
    Wounded,

    /// <summary>At a quarter or less.</summary>
    Critical,

    /// <summary>At 0: making death saving throws.</summary>
    Down,
}

/// <summary>A spell level's slots on the sheet: "1.º" and a circle per slot, full while it can be spent.</summary>
public sealed record SheetSlotRow(string Label, IReadOnlyList<SheetSlotPip> Pips, string Detail, int Total, int Used)
{
    public static SheetSlotRow From(SpellSlotLevel s) => new(
        (s.Pact ? "Pacto " : "") + SpellSlots.LevelName(s.Level),
        Enumerable.Range(0, s.Total).Select(i => new SheetSlotPip(i >= s.Left)).ToList(),
        s.Pact
            ? $"Espacios de pacto de {SpellSlots.LevelName(s.Level)} nivel: te quedan {s.Left} de {s.Total} (vuelven con un descanso corto)"
            : $"Espacios de {SpellSlots.LevelName(s.Level)} nivel: te quedan {s.Left} de {s.Total} (vuelven con un descanso largo)",
        s.Total, s.Used);
}

/// <summary>One spell slot: full while it is there to spend.</summary>
public sealed record SheetSlotPip(bool Spent);

/// <summary>A spell on the sheet: its name as stored (what opens its card) and the Spanish one, with the comma after it.</summary>
public sealed record SheetSpell(string Name, string Display);

/// <summary>The sheet's spells of one level: "Trucos", "1.º"... or "Otros".</summary>
public sealed record SheetSpellGroup(string Label, IReadOnlyList<SheetSpell> Spells);

/// <summary>A magic item as the sheet shows it: name, "Objeto maravilloso · Raro · sintonizado", and what it does.</summary>
public sealed record SheetMagicItem(string Name, string Detail, string Description)
{
    public bool HasDescription => Description.Length > 0;

    /// <summary>Name, detail and description in one text, for the lobby page.</summary>
    public string Text => string.Join("\n", new[] { Name, Detail, Description }.Where(t => t.Length > 0));
}

/// <summary>
/// A party member's sheet, laid out like the paper one, with a roll on every number. Players only read and roll from it;
/// what changes in play (hit points, coins, items...) comes from the DM through <see cref="Update"/>.
/// </summary>
public sealed partial class CharacterSheetViewModel : ObservableObject
{
    public CharacterSheetViewModel(Character character)
    {
        _character = character;
        Build();
    }

    private Character _character;

    public Character Character => _character;

    /// <summary>At a campaign Claude runs: the character may go up a level now (enough experience, or a level the DM granted).</summary>
    [ObservableProperty]
    private bool _levelUpReady;

    /// <summary>The character may go up a level now and this app may do it (not another player's character).</summary>
    [ObservableProperty]
    private bool _canLevelUp;

    /// <summary>The character's latest portrait from the DM, drawn or waiting to be.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPortrait))]
    private ChatImageViewModel? _portrait;

    public bool HasPortrait => Portrait is not null;

    /// <summary>
    /// Keeps a picture from this PC (its path) as the character's portrait, and returns why not; null when this app may not
    /// change it (another player's character, or no campaign folder).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChooseOwnPortrait))]
    [NotifyCanExecuteChangedFor(nameof(UseOwnPortraitCommand))]
    private Func<string, Task<string?>>? _ownPortraitChooser;

    public bool CanChooseOwnPortrait => OwnPortraitChooser is not null;

    /// <summary>"Subiendo la imagen…", or why it could not be used.</summary>
    [ObservableProperty]
    private string? _portraitStatus;

    private bool _choosingPortrait;

    private bool CanUseOwnPortrait() => OwnPortraitChooser is not null && !_choosingPortrait;

    [RelayCommand(CanExecute = nameof(CanUseOwnPortrait))]
    private async Task UseOwnPortraitAsync(string? path)
    {
        if (OwnPortraitChooser is not { } choose || string.IsNullOrWhiteSpace(path))
            return;
        _choosingPortrait = true;
        UseOwnPortraitCommand.NotifyCanExecuteChanged();
        PortraitStatus = "Guardando la imagen…";
        try
        {
            PortraitStatus = await choose(path);
        }
        catch (Images.ImageImportException ex)
        {
            PortraitStatus = ex.Message;
        }
        finally
        {
            _choosingPortrait = false;
            UseOwnPortraitCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>What the DM gave this character to read (letters, inscriptions), oldest first, shown in the story tab.</summary>
    public ObservableCollection<Handout> Handouts { get; } = [];

    public bool HasHandouts => Handouts.Count > 0;

    public void AddHandout(Handout handout)
    {
        Handouts.Add(handout);
        OnPropertyChanged(nameof(HasHandouts));
    }

    /// <summary>The handouts as the host's app has them, for a player at someone else's table.</summary>
    public void SetHandouts(IReadOnlyList<Handout>? handouts)
    {
        handouts ??= [];
        if (handouts.SequenceEqual(Handouts))
            return;
        Handouts.Clear();
        foreach (var handout in handouts)
            Handouts.Add(handout);
        OnPropertyChanged(nameof(HasHandouts));
    }

    /// <summary>The roll on this sheet that a DM asked for, with this character's numbers; null when the sheet has none by that name.</summary>
    public SheetRoll? RollFor(Lobby.RollAskKind kind, string name) => kind switch
    {
        Lobby.RollAskKind.Initiative => Initiative,
        Lobby.RollAskKind.Check => Abilities.FirstOrDefault(a => a.Name == name)?.Check,
        Lobby.RollAskKind.Save => SavingThrows.FirstOrDefault(r => r.Name == name),
        _ => Skills.FirstOrDefault(r => r.Name == name),
    };

    /// <summary>Shows the character as the DM left it. Every number on the sheet refreshes.</summary>
    public void Update(Character character)
    {
        if (character == _character)
            return;
        _character = character;
        Build();
        OnPropertyChanged(string.Empty);
    }

    private void Build()
    {
        var character = _character;
        var name = character.Name;
        Abilities = Srd5e.AbilityNames
            .Select(a => new SheetAbility(a.Name, a.Short, character.Abilities[a.Ability],
                new SheetRoll(a.Name, $"{name}, prueba de {a.Name}", D20(character.Abilities.ModifierOf(a.Ability)))))
            .ToList();
        SavingThrows = Srd5e.AbilityNames
            .Select(a => new SheetRoll(a.Name, $"{name}, salvación de {a.Name}", D20(character.SavingThrowModifier(a.Ability)),
                Srd5e.ClassById(character.Class)?.SavingThrows.Contains(a.Ability) == true))
            .ToList();
        Skills = Srd5e.Skills
            .OrderBy(s => s.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es"), ignoreCase: true))
            .Select(s => new SheetRoll(s.Name, $"{name}, {s.Name}", D20(character.SkillModifier(s)), character.SkillProficiencies.Contains(s.Id),
                Srd5e.AbilityNames.First(a => a.Ability == s.Ability).Short + (character.Expertise.Contains(s.Id) && character.SkillProficiencies.Contains(s.Id) ? " ★" : "")))
            .ToList();
        Initiative = new SheetRoll("Iniciativa", $"{name}, iniciativa", D20(character.Initiative));
        var hitDie = Srd5e.ClassById(character.Class)?.HitDie ?? 8;
        HitDie = new SheetRoll("Dado de golpe", $"{name}, dado de golpe", new DiceExpression(1, hitDie, character.Abilities.ModifierOf(Ability.Constitution)));
        Attacks = character.Attacks()
            .Select(a => new SheetAttack(a.Name, a.Notes,
                new SheetRoll(a.Name, $"{name}, ataque con {a.Name.ToLowerInvariant()}", D20(a.AttackBonus)),
                new SheetRoll(a.Name, $"{name}, daño de {a.Name.ToLowerInvariant()}", a.Damage),
                a.DamageType))
            .ToList();
    }

    public string Name => Character.Name;

    public string RaceName => Srd5e.RaceName(Character.Race);

    public string ClassAndLevel => $"{Srd5e.ClassName(Character.Class)} {Character.Level}" + (SubclassName is { } sub ? $" ({sub})" : "");

    /// <summary>The subclass, for characters made since it is chosen at creation.</summary>
    public string? SubclassName => string.IsNullOrWhiteSpace(Character.Subclass) ? null : Character.Subclass.Trim();

    public string Subtitle => $"{RaceName} · {ClassAndLevel}";

    public string Background => Character.Background;

    public string AlignmentName => Srd5e.AlignmentName(Character.Alignment);

    public string ExperienceText => Srd5e.ExperienceForNextLevel(Character.Level) is { } next
        ? $"{Character.Experience} / {next}"
        : Character.Experience.ToString();

    public bool IsCompanion => Character.Controller == CharacterController.Claude;

    public string ControllerLabel => IsCompanion ? "Lo maneja el DM" : "Lo manejás vos";

    /// <summary>Who plays the character, as written in the sheet's header.</summary>
    public string PlayerName => IsCompanion ? "El DM" : "Vos";

    public IReadOnlyList<SheetAbility> Abilities { get; private set; } = [];

    public IReadOnlyList<SheetRoll> SavingThrows { get; private set; } = [];

    public IReadOnlyList<SheetRoll> Skills { get; private set; } = [];

    public IReadOnlyList<SheetAttack> Attacks { get; private set; } = [];

    public bool HasAttacks => Attacks.Count > 0;

    public SheetRoll Initiative { get; private set; } = null!;

    public SheetRoll HitDie { get; private set; } = null!;

    public string ProficiencyText => AbilityScoreViewModel.Signed(Character.ProficiencyBonus);

    public int ArmorClass => Character.ArmorClass;

    public int Speed => Character.Speed;

    public int PassivePerception => Character.PassivePerception;

    public int MaxHitPoints => Character.MaxHitPoints;

    public int HitPoints => Character.HitPoints;

    public int TemporaryHitPoints => Character.TemporaryHitPoints;

    public string HitPointsText => $"{HitPoints} / {MaxHitPoints}";

    public double HitPointsFraction => MaxHitPoints == 0 ? 0 : (double)HitPoints / MaxHitPoints;

    public bool IsDown => HitPoints == 0;

    public HitPointsState HitPointsState => MaxHitPoints <= 0 ? HitPointsState.Healthy
        : HitPoints <= 0 ? HitPointsState.Down
        : HitPoints * 4 <= MaxHitPoints ? HitPointsState.Critical
        : HitPoints * 2 <= MaxHitPoints ? HitPointsState.Wounded
        : HitPointsState.Healthy;

    public string HitDiceText => $"{Character.Level - Character.HitDiceUsed} de {Character.Level}d{HitDie.Expression.Sides}";

    public bool Inspiration => Character.Inspiration;

    public int DeathSaveSuccesses => Character.DeathSaveSuccesses;

    public int DeathSaveFailures => Character.DeathSaveFailures;

    public string Equipment => Character.Equipment;

    private readonly List<SheetHistoryEntry> _history = [];
    private IReadOnlyList<SheetHistoryGroup>? _historyGroups;

    /// <summary>What the game changed on this sheet, newest first: rebuilt by replaying the campaign, or sent by the host.</summary>
    public IReadOnlyList<SheetHistoryEntry> History => _history;

    /// <summary>The history by session, for the sheet's «Cambios» tab.</summary>
    public IReadOnlyList<SheetHistoryGroup> HistoryGroups => _historyGroups ??= SheetHistory.Groups(_history);

    public bool HasHistory => _history.Count > 0;

    /// <summary>Notes what changed since <paramref name="before"/>; nothing when the sheet is the same.</summary>
    public void Remember(Character before, string why, int session, DateTimeOffset when)
    {
        var change = SheetChange.Describe(before, Character);
        if (change.Length == 0)
            return;
        _history.Insert(0, new SheetHistoryEntry(change, why.Trim(), session, when));
        if (_history.Count > SheetHistory.MaxEntries)
            _history.RemoveAt(_history.Count - 1);
        HistoryChanged();
    }

    /// <summary>The history as the host sent it, for a joined player's sheet.</summary>
    public void SetHistory(IReadOnlyList<SheetHistoryEntry>? entries)
    {
        entries ??= [];
        if (entries.SequenceEqual(_history))
            return;
        _history.Clear();
        _history.AddRange(entries.Take(SheetHistory.MaxEntries));
        HistoryChanged();
    }

    private void HistoryChanged()
    {
        _historyGroups = null;
        OnPropertyChanged(nameof(History));
        OnPropertyChanged(nameof(HistoryGroups));
        OnPropertyChanged(nameof(HasHistory));
    }

    /// <summary>Save DC and attack, then the spells by level, in Spanish (the lobby page's lines).</summary>
    public IReadOnlyList<string> Spells => SrdSpells.SheetLines(Character);

    /// <summary>"CD 13 · ataque +5 (INT)"; null for a class that does not cast.</summary>
    public string? SpellcastingLine => Character.Spells.Count > 0 ? SrdSpells.CastingLine(Character) : null;

    /// <summary>The spells by level, each one a link to its card.</summary>
    public IReadOnlyList<SheetSpellGroup> SpellBook => SrdSpells.Groups(Character)
        .Select(g => new SheetSpellGroup(g.Label, g.Spells
            .Select((s, i) => new SheetSpell(s.Name, s.Display + (i < g.Spells.Count - 1 ? "," : "")))
            .ToList()))
        .ToList();

    public bool HasSpells => Character.Spells.Count > 0;

    /// <summary>The spell slots by level, with the ones the DM marked as spent.</summary>
    public IReadOnlyList<SheetSlotRow> SpellSlots => Characters.SpellSlots.Of(Character).Select(SheetSlotRow.From).ToList();

    public bool HasSpellSlots => Characters.SpellSlots.Of(Character).Count > 0;

    public IReadOnlyList<SheetMagicItem> MagicItems => Character.MagicItems
        .Select(i => new SheetMagicItem(i.Name, i.Detail(), i.Description.Trim())).ToList();

    public bool HasMagicItems => Character.MagicItems.Count > 0;

    /// <summary>"Sintonizados: 2 de 3", when an item needs attunement.</summary>
    public string? AttunementText => Character.MagicItems.Any(i => i.RequiresAttunement)
        ? $"Sintonizados: {Character.MagicItems.Count(i => i.Attuned)} de {MagicItem.MaxAttuned}"
        : null;

    /// <summary>The coins, copper first. A list, so the sheet binds each box by its place (<c>Coins[3].Value</c>).</summary>
    public IReadOnlyList<SheetValue> Coins => new List<SheetValue>
    {
        new("PC", Character.Coins.Copper.ToString()),
        new("PP", Character.Coins.Silver.ToString()),
        new("PE", Character.Coins.Electrum.ToString()),
        new("PO", Character.Coins.Gold.ToString()),
        new("PPT", Character.Coins.Platinum.ToString()),
    };

    public IReadOnlyList<string> Features => Character.Features
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Armor, weapons, tools and languages, one line each; none for sheets saved before the app kept them.</summary>
    public IReadOnlyList<string> ProficiencyLines => Character.Proficiencies
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool HasProficiencies => ProficiencyLines.Count > 0;

    public string PersonalityTraits => Character.PersonalityTraits;

    public string Ideals => Character.Ideals;

    public string Bonds => Character.Bonds;

    public string Flaws => Character.Flaws;

    public string Backstory => Character.Backstory;

    /// <summary>Sets hit points from a party token on the combat board, which the DM keeps.</summary>
    public void SetHitPoints(int hitPoints)
    {
        var value = Math.Clamp(hitPoints, 0, MaxHitPoints);
        if (value != HitPoints)
            Update(new SheetChange(Name) { HitPoints = value }.ApplyTo(Character));
    }

    internal static string Written(DiceExpression e)
    {
        var dice = $"{e.Count}d{e.Sides}";
        return e.Modifier switch
        {
            > 0 => $"{dice}+{e.Modifier}",
            < 0 => $"{dice}{e.Modifier}",
            _ => dice,
        };
    }

    private static DiceExpression D20(int modifier) => new(1, 20, modifier);
}
