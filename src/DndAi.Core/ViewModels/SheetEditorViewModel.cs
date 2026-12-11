using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;

namespace DndAi.Core.ViewModels;

/// <summary>A skill on the sheet being changed: whether the character is proficient in it.</summary>
public sealed partial class SkillToggle(string id, string name, bool isChecked, bool isExpert = false) : ObservableObject
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    private bool _isChecked = isChecked;

    /// <summary>Expertise: the proficiency bonus counts double (only while proficient).</summary>
    [ObservableProperty]
    private bool _isExpert = isExpert;
}

/// <summary>A spell level's spent slots, typed on the sheet (between none and the level's slots).</summary>
public sealed partial class SpellSlotEdit(SpellSlotLevel slots) : ObservableObject
{
    public int Level { get; } = slots.Level;

    public int Total { get; } = slots.Total;

    /// <summary>"1.º", or "Pacto 3.º" for a warlock's.</summary>
    public string Label { get; } = (slots.Pact ? "Pacto " : "") + SpellSlots.LevelName(slots.Level);

    public string TotalText => $"de {Total}";

    [ObservableProperty]
    private int _used = slots.Used;

    partial void OnUsedChanged(int value)
    {
        if (value < 0 || value > Total)
            Used = Math.Clamp(value, 0, Total);
    }
}

/// <summary>A magic item being typed on the sheet.</summary>
public sealed partial class MagicItemRow : ObservableObject
{
    public IReadOnlyList<MagicItems.RarityInfo> RarityOptions => MagicItems.Rarities;

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _kind = "";

    [ObservableProperty]
    private MagicItems.RarityInfo _rarity = MagicItems.Rarities[0];

    [ObservableProperty]
    private bool _requiresAttunement;

    [ObservableProperty]
    private bool _attuned;

    [ObservableProperty]
    private string _description = "";

    partial void OnRequiresAttunementChanged(bool value)
    {
        if (!value)
            Attuned = false;
    }

    partial void OnAttunedChanged(bool value)
    {
        if (value)
            RequiresAttunement = true;
    }

    public static MagicItemRow From(MagicItem item) => new()
    {
        Name = item.Name,
        Kind = item.Kind,
        Rarity = MagicItems.Rarities.FirstOrDefault(r => r.Id == item.Rarity) ?? MagicItems.Rarities[0],
        RequiresAttunement = item.RequiresAttunement,
        Attuned = item.Attuned,
        Description = item.Description,
    };

    public MagicItem ToItem() => new()
    {
        Name = Name.Trim(),
        Kind = Kind.Trim(),
        Rarity = Rarity.Id,
        RequiresAttunement = RequiresAttunement,
        Attuned = RequiresAttunement && Attuned,
        Description = Description.Replace("\r\n", "\n").Trim(),
    };
}

/// <summary>
/// A row of the attacks table being typed: a weapon from the equipment (<see cref="Of"/> names it) or one added by hand. The
/// attack and damage are before the magic bonus, which the sheet adds to both.
/// </summary>
public sealed partial class AttackRow : ObservableObject
{
    /// <summary>The equipment's weapon this row is; null for a row added by hand.</summary>
    public string? Of { get; init; }

    public bool IsFromEquipment => Of is not null;

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private int _magicBonus;

    [ObservableProperty]
    private int _attackBonus;

    [ObservableProperty]
    private string _damage = "";

    [ObservableProperty]
    private string _damageType = "";

    [ObservableProperty]
    private string _notes = "";
}

/// <summary>
/// Every field of a sheet, changed by hand at a table a person runs: once «Editar» is on, every number and text of the sheet itself
/// becomes a box to type in (the story on its Historia tab), with no second form. The DM's changes apply at once; a player's go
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
            OnPropertyChanged(nameof(SrdMagicItems));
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

    /// <summary>The spent spell slots by level, for a character who has slots.</summary>
    public ObservableCollection<SpellSlotEdit> SpellSlotRows { get; } = [];

    public bool HasSpellSlotRows => SpellSlotRows.Count > 0;

    /// <summary>One spell per line, as the sheet shows them (Spanish names for the SRD's).</summary>
    [ObservableProperty]
    private string _spellsText = "";

    [ObservableProperty]
    private string _equipment = "";

    [ObservableProperty]
    private string _features = "";

    /// <summary>Armor, weapons, tools and languages, one per line.</summary>
    [ObservableProperty]
    private string _proficiencies = "";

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

    /// <summary>The magic items as typed; the whole list goes in the change when it differs.</summary>
    public ObservableCollection<MagicItemRow> MagicItemRows { get; } = [];

    /// <summary>The attacks table as typed: the equipment's weapons (taking one out hides it) and rows added by hand.</summary>
    public ObservableCollection<AttackRow> AttackRows { get; } = [];

    /// <summary>What is typed to look for a magic item in the SRD (Spanish or English).</summary>
    [ObservableProperty]
    private string _magicItemSearch = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddSrdMagicItemCommand))]
    private MagicItems.SrdItem? _selectedSrdMagicItem;

    /// <summary>The SRD items of the campaign's edition that match the search.</summary>
    public IReadOnlyList<MagicItems.SrdItem> SrdMagicItems => MagicItems.Search(Edition, MagicItemSearch, string.IsNullOrWhiteSpace(MagicItemSearch) ? 1000 : 60);

    partial void OnMagicItemSearchChanged(string value)
    {
        OnPropertyChanged(nameof(SrdMagicItems));
        SelectedSrdMagicItem = SrdMagicItems.FirstOrDefault();
    }

    private bool CanAddSrdMagicItem() => SelectedSrdMagicItem is not null;

    [RelayCommand(CanExecute = nameof(CanAddSrdMagicItem))]
    private void AddSrdMagicItem()
    {
        if (SelectedSrdMagicItem is { } item)
            MagicItemRows.Add(MagicItemRow.From(item.ToItem()));
    }

    [RelayCommand]
    private void AddMagicItem() => MagicItemRows.Add(new MagicItemRow());

    [RelayCommand]
    private void RemoveMagicItem(MagicItemRow? row)
    {
        if (row is not null)
            MagicItemRows.Remove(row);
    }

    [RelayCommand]
    private void AddAttack() => AttackRows.Add(new AttackRow { Damage = "1d4" });

    [RelayCommand]
    private void RemoveAttack(AttackRow? row)
    {
        if (row is not null)
            AttackRows.Remove(row);
    }

    /// <summary>Back to the attacks the equipment gives, with no changes by hand.</summary>
    [RelayCommand]
    private void ResetAttacks()
    {
        if (_character is { } c)
            FillAttacks(c with { AttackEdits = [] });
    }

    [ObservableProperty]
    private string _addItem = "";

    /// <summary>What caused the change («mordida del lobo», «vendió la gema»), for the sheet's history; optional.</summary>
    [ObservableProperty]
    private string _why = "";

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
            Skills.Add(new SkillToggle(skill.Id, skill.Name, c?.SkillProficiencies.Contains(skill.Id) == true, c?.Expertise.Contains(skill.Id) == true));
        SpellsText = string.Join("\n", (c?.Spells ?? []).Select(SrdSpells.Display));
        SpellSlotRows.Clear();
        foreach (var slots in c is null ? [] : SpellSlots.Of(c))
            SpellSlotRows.Add(new SpellSlotEdit(slots));
        OnPropertyChanged(nameof(HasSpellSlotRows));
        Equipment = c?.Equipment ?? "";
        Features = c?.Features ?? "";
        Proficiencies = c?.Proficiencies ?? "";
        PersonalityTraits = c?.PersonalityTraits ?? "";
        Ideals = c?.Ideals ?? "";
        Bonds = c?.Bonds ?? "";
        Flaws = c?.Flaws ?? "";
        Backstory = c?.Backstory ?? "";
        MagicItemRows.Clear();
        foreach (var item in c?.MagicItems ?? [])
            MagicItemRows.Add(MagicItemRow.From(item));
        MagicItemSearch = "";
        if (c is not null)
            FillAttacks(c);
        else
            AttackRows.Clear();
        AddItem = "";
        RemoveItem = null;
        Why = "";
        OnPropertyChanged(nameof(HasCharacter));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(MaxHitPointsText));
        OnPropertyChanged(nameof(Items));
    }

    /// <summary>The attack rows as the sheet has them now: each weapon's numbers before its magic bonus, then the rows added by hand.</summary>
    private void FillAttacks(Character c)
    {
        AttackRows.Clear();
        foreach (var weapon in Weapons.WeaponAttacks(c))
        {
            var edit = c.AttackEdits.FirstOrDefault(e => string.Equals(e.Of, weapon.Name, StringComparison.OrdinalIgnoreCase));
            if (edit?.Hidden == true)
                continue;
            AttackRows.Add(Row(weapon, edit, weapon.Name));
        }
        foreach (var edit in c.AttackEdits.Where(e => e.Of is null && !e.Hidden))
            AttackRows.Add(Row(Weapons.BaseFor(c, edit.Name), edit, null));

        static AttackRow Row(Attack basis, AttackEdit? edit, string? of) => new()
        {
            Of = of,
            Name = edit?.Name is { Length: > 0 } n ? n : basis.Name,
            MagicBonus = edit?.MagicBonus ?? 0,
            AttackBonus = edit?.AttackBonus ?? basis.AttackBonus,
            Damage = edit?.Damage ?? CharacterSheetViewModel.Written(basis.Damage),
            DamageType = edit?.DamageType ?? basis.DamageType,
            Notes = edit?.Notes ?? basis.Notes,
        };
    }

    /// <summary>
    /// The hand-made changes the attack rows mean: a weapon row only keeps what differs from what the sheet works out (so the
    /// rest still follows the character), a weapon taken out is hidden, and a row added by hand keeps everything.
    /// </summary>
    private List<AttackEdit> BuildAttackEdits(Character c)
    {
        var edits = new List<AttackEdit>();
        foreach (var weapon in Weapons.WeaponAttacks(c))
        {
            var row = AttackRows.FirstOrDefault(r => string.Equals(r.Of, weapon.Name, StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                edits.Add(new AttackEdit { Of = weapon.Name, Name = weapon.Name, Hidden = true });
                continue;
            }
            var damage = DiceExpression.TryParse(row.Damage, out var dice) ? dice : null;
            var edit = new AttackEdit
            {
                Of = weapon.Name,
                Name = row.Name.Trim() is { Length: > 0 } name && name != weapon.Name ? name : weapon.Name,
                MagicBonus = row.MagicBonus,
                AttackBonus = row.AttackBonus == weapon.AttackBonus ? null : row.AttackBonus,
                Damage = damage is null || damage == weapon.Damage ? null : CharacterSheetViewModel.Written(damage),
                DamageType = row.DamageType.Trim() == weapon.DamageType ? null : row.DamageType.Trim(),
                Notes = row.Notes.Trim() == weapon.Notes ? null : row.Notes.Trim(),
            };
            if (edit != new AttackEdit { Of = weapon.Name, Name = weapon.Name })
                edits.Add(edit);
        }
        foreach (var row in AttackRows.Where(r => r.Of is null && r.Name.Trim().Length > 0))
        {
            edits.Add(new AttackEdit
            {
                Name = row.Name.Trim(),
                MagicBonus = row.MagicBonus,
                AttackBonus = row.AttackBonus,
                Damage = DiceExpression.TryParse(row.Damage, out var dice) ? CharacterSheetViewModel.Written(dice) : null,
                DamageType = row.DamageType.Trim(),
                Notes = row.Notes.Trim(),
            });
        }
        return edits;
    }

    /// <summary>Why the magic items or attacks typed cannot go as they are; null when they can.</summary>
    private string? CheckRows()
    {
        if (MagicItemRows.Any(r => r.Name.Trim().Length == 0))
            return "Hay un objeto mágico sin nombre.";
        if (MagicItemRows.FirstOrDefault(r => r.Name.Trim().Length > MagicItem.MaxName) is { } longName)
            return $"El nombre de «{longName.Name.Trim()[..20]}…» es demasiado largo (máximo {MagicItem.MaxName} caracteres).";
        if (MagicItemRows.FirstOrDefault(r => r.Description.Trim().Length > MagicItem.MaxDescription) is { } longText)
            return $"La descripción de «{longText.Name.Trim()}» es demasiado larga (máximo {MagicItem.MaxDescription} caracteres).";
        if (MagicItemRows.Count(r => r.RequiresAttunement && r.Attuned) > MagicItem.MaxAttuned)
            return $"Un personaje se sintoniza con {MagicItem.MaxAttuned} objetos como mucho.";
        if (AttackRows.Any(r => r.Name.Trim().Length == 0))
            return "Hay un ataque sin nombre.";
        if (AttackRows.FirstOrDefault(r => !DiceExpression.TryParse(r.Damage, out var d) || d.KeepHighest is not null) is { } badDamage)
            return $"No entiendo el daño de «{badDamage.Name.Trim()}»: escribilo como 1d8+3.";
        if (AttackRows.Count(r => r.Of is null) > AttackEdit.MaxEdits)
            return $"Podés agregar hasta {AttackEdit.MaxEdits} ataques a mano.";
        return null;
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
        var expertise = Skills.Where(s => s.IsChecked && s.IsExpert).Select(s => s.Id).ToList();
        var spells = SpellsText.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var magicItems = MagicItemRows.Where(r => r.Name.Trim().Length > 0).Select(r => r.ToItem()).ToList();
        var attackEdits = BuildAttackEdits(c);
        var spellsChanged = !spells.Select(n => SrdSpells.Find(n)?.Name ?? n).SequenceEqual(c.Spells.Select(n => SrdSpells.Find(n)?.Name ?? n), StringComparer.OrdinalIgnoreCase);
        var had = SpellSlots.Of(c);
        var slotsUsed = SpellSlotRows.Where(r => had.FirstOrDefault(s => s.Level == r.Level)?.Used != r.Used).ToDictionary(r => r.Level, r => r.Used);
        var change = new SheetChange(c.Name)
        {
            HitPoints = Diff(HitPoints, c.HitPoints),
            TemporaryHitPoints = Diff(TemporaryHitPoints, c.TemporaryHitPoints),
            HitDiceUsed = Diff(HitDiceUsed, c.HitDiceUsed),
            DeathSaveSuccesses = Diff(DeathSaveSuccesses, c.DeathSaveSuccesses),
            DeathSaveFailures = Diff(DeathSaveFailures, c.DeathSaveFailures),
            Inspiration = Inspiration == c.Inspiration ? null : Inspiration,
            SpellSlotsUsed = slotsUsed.Count > 0 ? slotsUsed : null,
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
            Expertise = expertise.ToHashSet().SetEquals(c.Expertise.Where(c.SkillProficiencies.Contains)) ? null : expertise,
            Proficiencies = Text(Proficiencies, c.Proficiencies),
            Spells = spellsChanged ? spells : null,
            Equipment = Text(Equipment, c.Equipment),
            Features = Text(Features, c.Features),
            PersonalityTraits = Text(PersonalityTraits, c.PersonalityTraits),
            Ideals = Text(Ideals, c.Ideals),
            Bonds = Text(Bonds, c.Bonds),
            Flaws = Text(Flaws, c.Flaws),
            Backstory = Text(Backstory, c.Backstory),
            MagicItems = magicItems.SequenceEqual(c.MagicItems) ? null : magicItems,
            AttackEdits = attackEdits.SequenceEqual(c.AttackEdits) ? null : attackEdits,
            Why = Why.Trim() is { Length: > 0 } why ? why : null,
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
        if (Why.Trim().Length > SheetChange.MaxWhy)
        {
            Status = $"El motivo es demasiado largo (máximo {SheetChange.MaxWhy} caracteres).";
            return;
        }
        if (CheckRows() is { } problem)
        {
            Status = problem;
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
