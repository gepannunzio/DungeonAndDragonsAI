using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;

namespace DndAi.Core.ViewModels;

/// <summary>A skill on the sheet being changed: whether the character is proficient in it.</summary>
public sealed partial class SkillToggle(string id, string name, bool isChecked) : ObservableObject
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    private bool _isChecked = isChecked;
}

/// <summary>
/// Every field of a sheet, changed by hand at a table a person runs: the numbers that change in play (hit points, death saves,
/// inspiration, experience, coins and items) typed straight on the sheet once «Editar» is on, and the rest (level, class,
/// abilities, armor, skills, spells, features, story...) in the panel over it. The DM's changes apply at once; a player's go
/// to the DM, who approves them. Each change goes to the character's channel.
/// </summary>
public sealed partial class SheetEditorViewModel : ObservableObject
{
    public const int MaxItemLength = 80;

    private readonly Func<SheetChange, Task<string?>> _apply;
    private readonly string? _sentNote;
    private Character? _character;

    /// <param name="apply">Makes the change (or sends it to the DM); returns why it could not, or null.</param>
    /// <param name="sentNote">What the sheet says once a change went out, when it waits for someone's approval.</param>
    public SheetEditorViewModel(Func<SheetChange, Task<string?>> apply, string? sentNote = null)
    {
        _apply = apply;
        _sentNote = sentNote;
    }

    /// <summary>The campaign's rules: which races or species the list offers.</summary>
    public RulesEdition Edition
    {
        get => _edition;
        set
        {
            if (_edition == value)
                return;
            _edition = value;
            OnPropertyChanged(nameof(RaceOptions));
            SelectedRace = RaceOptions.FirstOrDefault(r => r.Id == _character?.Race);
        }
    }

    private RulesEdition _edition = RulesEdition.Classic2014;

    public IReadOnlyList<Srd5e.ClassInfo> ClassOptions => Srd5e.Classes;

    /// <summary>The edition's races, plus the character's own when it is from the other edition.</summary>
    public IReadOnlyList<Srd5e.RaceInfo> RaceOptions => _character is { } c && Srd5e.RacesFor(Edition).All(r => r.Id != c.Race) && Srd5e.RaceById(c.Race) is { } own
        ? [own, .. Srd5e.RacesFor(Edition)]
        : Srd5e.RacesFor(Edition);

    public bool HasCharacter => _character is not null;

    public string Title => _character is null ? "" : $"Cambiar la hoja de {_character.Name}";

    public string MaxHitPointsText => _character is null ? "" : $"de {_character.MaxHitPoints}";

    /// <summary>What the equipment holds now, to pick one to take out.</summary>
    public IReadOnlyList<string> Items => _character is null ? [] : Characters.Items.Split(_character.Equipment);

    [ObservableProperty]
    private int _hitPoints;

    [ObservableProperty]
    private int _temporaryHitPoints;

    [ObservableProperty]
    private int _hitDiceUsed;

    [ObservableProperty]
    private int _deathSaveSuccesses;

    [ObservableProperty]
    private int _deathSaveFailures;

    [ObservableProperty]
    private bool _inspiration;

    [ObservableProperty]
    private int _experience;

    [ObservableProperty]
    private int _copper;

    [ObservableProperty]
    private int _silver;

    [ObservableProperty]
    private int _electrum;

    [ObservableProperty]
    private int _gold;

    [ObservableProperty]
    private int _platinum;

    [ObservableProperty]
    private int _level;

    [ObservableProperty]
    private Srd5e.ClassInfo? _selectedClass;

    [ObservableProperty]
    private Srd5e.RaceInfo? _selectedRace;

    [ObservableProperty]
    private string _subclass = "";

    [ObservableProperty]
    private string _background = "";

    [ObservableProperty]
    private string _alignment = "";

    [ObservableProperty]
    private int _strength;

    [ObservableProperty]
    private int _dexterity;

    [ObservableProperty]
    private int _constitution;

    [ObservableProperty]
    private int _intelligence;

    [ObservableProperty]
    private int _wisdom;

    [ObservableProperty]
    private int _charisma;

    [ObservableProperty]
    private int _maxHitPoints;

    [ObservableProperty]
    private int _armorClass;

    [ObservableProperty]
    private int _speed;

    public ObservableCollection<SkillToggle> Skills { get; } = [];

    /// <summary>One spell per line, as the sheet shows them (Spanish names for the SRD's).</summary>
    [ObservableProperty]
    private string _spellsText = "";

    [ObservableProperty]
    private string _equipment = "";

    [ObservableProperty]
    private string _features = "";

    [ObservableProperty]
    private string _personalityTraits = "";

    [ObservableProperty]
    private string _ideals = "";

    [ObservableProperty]
    private string _bonds = "";

    [ObservableProperty]
    private string _flaws = "";

    [ObservableProperty]
    private string _backstory = "";

    [ObservableProperty]
    private string _addItem = "";

    [ObservableProperty]
    private string? _removeItem;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private bool _isApplying;

    /// <summary>The sheet shows boxes to type in instead of its numbers.</summary>
    [ObservableProperty]
    private bool _isEditing;

    [RelayCommand]
    private void StartEditing()
    {
        if (_character is null)
            return;
        Status = null;
        Fill();
        IsEditing = true;
    }

    /// <summary>Leaves the sheet as it was.</summary>
    [RelayCommand]
    private void StopEditing()
    {
        Reset();
        IsEditing = false;
    }

    /// <summary>
    /// Shows a character's sheet as it is now. The same character coming back from the table (a refresh) does not undo what
    /// is being typed: it only reloads while nothing was changed.
    /// </summary>
    public void Load(Character? character)
    {
        var same = character is not null && _character is not null && string.Equals(character.Name, _character.Name, StringComparison.OrdinalIgnoreCase);
        if (same && Build() is not null && !IsApplying)
        {
            _character = character;
            OnPropertyChanged(nameof(Items));
            return;
        }
        _character = character;
        if (!same)
        {
            Status = null;
            IsEditing = false;
        }
        Fill();
    }

    private void Fill()
    {
        var c = _character;
        HitPoints = c?.HitPoints ?? 0;
        TemporaryHitPoints = c?.TemporaryHitPoints ?? 0;
        HitDiceUsed = c?.HitDiceUsed ?? 0;
        DeathSaveSuccesses = c?.DeathSaveSuccesses ?? 0;
        DeathSaveFailures = c?.DeathSaveFailures ?? 0;
        Inspiration = c?.Inspiration ?? false;
        Experience = c?.Experience ?? 0;
        Copper = c?.Coins.Copper ?? 0;
        Silver = c?.Coins.Silver ?? 0;
        Electrum = c?.Coins.Electrum ?? 0;
        Gold = c?.Coins.Gold ?? 0;
        Platinum = c?.Coins.Platinum ?? 0;
        Level = c?.Level ?? 1;
        SelectedClass = ClassOptions.FirstOrDefault(o => o.Id == c?.Class);
        OnPropertyChanged(nameof(RaceOptions));
        SelectedRace = RaceOptions.FirstOrDefault(o => o.Id == c?.Race);
        Subclass = c?.Subclass ?? "";
        Background = c?.Background ?? "";
        Alignment = c?.Alignment ?? "";
        var a = c?.Abilities ?? AbilityScores.Average;
        (Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma) = (a.Strength, a.Dexterity, a.Constitution, a.Intelligence, a.Wisdom, a.Charisma);
        MaxHitPoints = c?.MaxHitPoints ?? 0;
        ArmorClass = c?.ArmorClass ?? 0;
        Speed = c?.Speed ?? 0;
        Skills.Clear();
        foreach (var skill in Srd5e.Skills)
            Skills.Add(new SkillToggle(skill.Id, skill.Name, c?.SkillProficiencies.Contains(skill.Id) == true));
        SpellsText = string.Join("\n", (c?.Spells ?? []).Select(SrdSpells.Display));
        Equipment = c?.Equipment ?? "";
        Features = c?.Features ?? "";
        PersonalityTraits = c?.PersonalityTraits ?? "";
        Ideals = c?.Ideals ?? "";
        Bonds = c?.Bonds ?? "";
        Flaws = c?.Flaws ?? "";
        Backstory = c?.Backstory ?? "";
        AddItem = "";
        RemoveItem = null;
        OnPropertyChanged(nameof(HasCharacter));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(MaxHitPointsText));
        OnPropertyChanged(nameof(Items));
    }

    /// <summary>The change typed so far, with only what differs from the sheet; null when nothing does.</summary>
    public SheetChange? Build()
    {
        if (_character is not { } c)
            return null;
        static int? Diff(int value, int was) => value == was ? null : value;
        static string? Text(string value, string was) => value.Replace("\r\n", "\n").Trim() == was.Replace("\r\n", "\n").Trim() ? null : value.Replace("\r\n", "\n").Trim();
        var add = AddItem.Trim();
        var abilities = new AbilityScores(Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma);
        var skills = Skills.Where(s => s.IsChecked).Select(s => s.Id).ToList();
        var spells = SpellsText.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var spellsChanged = !spells.Select(n => SrdSpells.Find(n)?.Name ?? n).SequenceEqual(c.Spells.Select(n => SrdSpells.Find(n)?.Name ?? n), StringComparer.OrdinalIgnoreCase);
        var change = new SheetChange(c.Name)
        {
            HitPoints = Diff(HitPoints, c.HitPoints),
            TemporaryHitPoints = Diff(TemporaryHitPoints, c.TemporaryHitPoints),
            HitDiceUsed = Diff(HitDiceUsed, c.HitDiceUsed),
            DeathSaveSuccesses = Diff(DeathSaveSuccesses, c.DeathSaveSuccesses),
            DeathSaveFailures = Diff(DeathSaveFailures, c.DeathSaveFailures),
            Inspiration = Inspiration == c.Inspiration ? null : Inspiration,
            Experience = Diff(Experience, c.Experience),
            Copper = Diff(Copper, c.Coins.Copper),
            Silver = Diff(Silver, c.Coins.Silver),
            Electrum = Diff(Electrum, c.Coins.Electrum),
            Gold = Diff(Gold, c.Coins.Gold),
            Platinum = Diff(Platinum, c.Coins.Platinum),
            AddItems = add.Length > 0 ? [add] : [],
            RemoveItems = RemoveItem is { Length: > 0 } remove ? [remove] : [],
            Level = Diff(Level, c.Level),
            Class = SelectedClass is { } cls && cls.Id != c.Class ? cls.Id : null,
            Race = SelectedRace is { } race && race.Id != c.Race ? race.Id : null,
            Subclass = Text(Subclass, c.Subclass),
            Background = Text(Background, c.Background),
            Alignment = Text(Alignment, c.Alignment),
            Abilities = abilities == c.Abilities ? null : abilities,
            MaxHitPoints = Diff(MaxHitPoints, c.MaxHitPoints),
            ArmorClass = Diff(ArmorClass, c.ArmorClass),
            Speed = Diff(Speed, c.Speed),
            SkillProficiencies = skills.ToHashSet().SetEquals(c.SkillProficiencies) ? null : skills,
            Spells = spellsChanged ? spells : null,
            Equipment = Text(Equipment, c.Equipment),
            Features = Text(Features, c.Features),
            PersonalityTraits = Text(PersonalityTraits, c.PersonalityTraits),
            Ideals = Text(Ideals, c.Ideals),
            Bonds = Text(Bonds, c.Bonds),
            Flaws = Text(Flaws, c.Flaws),
            Backstory = Text(Backstory, c.Backstory),
        };
        return SheetChange.Describe(c, change.ApplyTo(c)).Length == 0 ? null : change;
    }

    private bool CanApply() => !IsApplying;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (AddItem.Trim().Length > MaxItemLength)
        {
            Status = $"El objeto es demasiado largo (máximo {MaxItemLength} caracteres).";
            return;
        }
        if (Build() is not { } change)
        {
            Status = "No cambiaste nada.";
            return;
        }
        IsApplying = true;
        try
        {
            Status = await _apply(change);
            if (Status is null)
            {
                Fill();
                IsEditing = false;
                Status = _sentNote;
            }
        }
        finally
        {
            IsApplying = false;
        }
    }

    /// <summary>Back to what the sheet says.</summary>
    [RelayCommand]
    private void Reset()
    {
        Status = null;
        Fill();
    }
}
