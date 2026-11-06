using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>One ability of a creature: "DES 15 (+2) · salvación +4". The check and the save roll from it.</summary>
public sealed record CreatureAbilityRow(string Short, int Score, int Modifier, int Save)
{
    public string ScoreText => $"{Score}";

    public string ModifierText => Signed(Modifier);

    public string SaveText => $"Salv. {Signed(Save)}";

    /// <summary>The creature is proficient in this save (its bonus is more than the plain modifier).</summary>
    public bool IsProficientSave => Save != Modifier;

    internal static string Signed(int value) => value >= 0 ? $"+{value}" : $"{value}";
}

/// <summary>A group of a stat block's entries under one heading ("Acciones").</summary>
public sealed record CreatureTraitGroup(string Section, IReadOnlyList<MonsterTrait> Entries);

/// <summary>A number of a creature the DM types in while changing it.</summary>
public sealed partial class EditableScore(string label, int value) : ObservableObject
{
    public string Label { get; } = label;

    [ObservableProperty]
    private int _value = value;
}

/// <summary>An attack the DM can change, add or take out.</summary>
public sealed partial class EditableAttack : ObservableObject
{
    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private int _bonus;

    /// <summary>"1d6+2", or empty for an attack with no damage roll.</summary>
    [ObservableProperty]
    private string _damage = "";

    [ObservableProperty]
    private string _damageType = "";

    /// <summary>Melee reach in feet; 0 for an attack that is only ranged.</summary>
    [ObservableProperty]
    private int _reach;

    /// <summary>Ranged distance ("80/320"), or empty for a melee-only attack.</summary>
    [ObservableProperty]
    private string _range = "";

    public static EditableAttack From(MonsterAttack attack) => new()
    {
        Name = attack.Name, Bonus = attack.Bonus, Damage = attack.Damage ?? "", DamageType = attack.DamageType,
        Reach = attack.Reach ?? 0, Range = attack.Range ?? "",
    };
}

/// <summary>A trait or action the DM can reword while changing the creature.</summary>
public sealed partial class EditableTrait(string section, string name, string text) : ObservableObject
{
    public string Section { get; } = section;

    [ObservableProperty]
    private string _name = name;

    [ObservableProperty]
    private string _text = text;
}

/// <summary>
/// A creature's stat block as the DM reads and uses it on the board: armor, hit points, speed, the six abilities with their
/// check and save, the skills and the attacks, each one a click to roll with the DM's dice, and the traits and actions as text.
/// «Personalizar» turns the numbers into boxes; saving keeps the DM's version in the campaign (<see cref="Campaign.Creatures"/>).
/// </summary>
public sealed partial class CreatureSheetViewModel : ObservableObject
{
    public const int MaxName = 40;
    public const int MaxNotes = 2000;

    private static readonly string[] Shorts = ["FUE", "DES", "CON", "INT", "SAB", "CAR"];

    private readonly Func<string, DiceExpression, Task>? _roll;
    private readonly Func<string> _who;
    private readonly Func<string?> _target;
    private readonly Func<int?> _distance;
    private readonly Func<Monster, string?>? _save;
    private readonly CreatureTranslator? _translator;
    private readonly bool _autoTranslate;

    /// <param name="roll">Rolls with the DM's dice: a label and the dice.</param>
    /// <param name="who">Who rolls: the token's name ("Goblin 2"), or the creature's.</param>
    /// <param name="target">Whom an attack goes at ("Lira (CA 15)"), or null.</param>
    /// <param name="distance">Feet from this creature's token to the chosen target, or null.</param>
    /// <param name="save">Keeps the DM's version of the creature; returns why not, or null.</param>
    /// <param name="translator">Claude's Spanish for the traits and actions, asked once per creature; null shows them as they are.</param>
    /// <param name="autoTranslate">Asks Claude right away (the DM picked this creature); otherwise «Traducir» asks.</param>
    public CreatureSheetViewModel(Monster monster, Func<string, DiceExpression, Task>? roll = null, Func<string>? who = null,
        Func<string?>? target = null, Func<Monster, string?>? save = null, CreatureTranslator? translator = null, bool autoTranslate = true,
        Func<int?>? distance = null)
    {
        _distance = distance ?? (() => null);
        _autoTranslate = autoTranslate;
        _roll = roll;
        _who = who ?? (() => Shown.Name);
        _target = target ?? (() => null);
        _save = save;
        _translator = translator;
        _monster = monster;
        Refresh();
    }

    /// <summary>The creature as the campaign keeps it (the SRD's English block, or the DM's version).</summary>
    [ObservableProperty]
    private Monster _monster;

    partial void OnMonsterChanged(Monster value) => Refresh();

    /// <summary>The creature as the DM reads it: in Spanish as far as the app (and Claude, once) can.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(Subtitle), nameof(ArmorClassText), nameof(HitPointsText), nameof(SpeedText), nameof(InitiativeText),
        nameof(Abilities), nameof(HasAbilities), nameof(Skills), nameof(HasSkills), nameof(Attacks), nameof(HasAttacks), nameof(TraitGroups),
        nameof(HasTraits), nameof(Notes), nameof(HasNotes), nameof(IsCustom), nameof(ShowsAbilities), nameof(ShowsNotes))]
    private Monster _shown = null!;

    /// <summary>The traits on show are Claude's Spanish (or the DM's own, already in Spanish).</summary>
    private bool _translated;

    /// <summary>"Traduciendo la ficha con Claude…", or why it could not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTranslationStatus))]
    private string? _translationStatus;

    public bool HasTranslationStatus => TranslationStatus is not null;

    /// <summary>The traits are still in English and Claude can translate them: «Traducir con Claude» asks.</summary>
    [ObservableProperty]
    private bool _canTranslate;

    private void Refresh()
    {
        var monster = Monster;
        var known = monster.Translated ? null : _translator?.Known(monster);
        _translated = monster.Translated || known is not null;
        Shown = CreatureSpanish.Show(monster, known);
        TranslationStatus = null;
        CanTranslate = !_translated && _translator is not null && CreatureSpanish.NeedsClaude(monster);
        if (CanTranslate && _autoTranslate)
            _ = TranslateAsync();
    }

    /// <summary>Asks Claude for the rest of the block in Spanish; the sheet changes when it arrives (if it still shows that creature).</summary>
    [RelayCommand]
    private async Task TranslateAsync()
    {
        if (_translator is null)
            return;
        var monster = Monster;
        TranslationStatus = "Traduciendo la ficha con Claude… (una sola vez por criatura)";
        CanTranslate = false;
        try
        {
            var translation = await _translator.TranslateAsync(monster);
            if (Monster != monster)
                return;
            if (translation is not null && !IsEditing)
            {
                Shown = CreatureSpanish.Show(monster, translation);
                _translated = true;
            }
            TranslationStatus = null;
        }
        catch (Exception ex) when (ex is DmModelException or InvalidOperationException or IOException or TimeoutException)
        {
            if (Monster != monster)
                return;
            TranslationStatus = $"No pude traducir los rasgos: {ex.Message}";
            CanTranslate = true;
        }
    }

    public string Name => Shown.Name;

    /// <summary>"Feérico pequeño (goblinoide) · VD 1/4 · 50 PX".</summary>
    public string Subtitle => $"{Shown.Kind} · VD {Monster.Challenge} · {Monster.Experience:N0} PX" + (Monster.IsCustom ? " · versión tuya" : "");

    public string ArmorClassText => $"{Monster.ArmorClass}";

    public string HitPointsText => Monster.HitDice.Length > 0 ? $"{Monster.HitPoints} ({Monster.HitDice})" : $"{Monster.HitPoints}";

    public string SpeedText => $"{Monster.Speed} pies";

    public string InitiativeText => CreatureAbilityRow.Signed(Monster.Initiative);

    public bool IsCustom => Monster.IsCustom;

    public IReadOnlyList<CreatureAbilityRow> Abilities => Monster.Abilities.Count == 6
        ? Enumerable.Range(0, 6).Select(i => new CreatureAbilityRow(Shorts[i], Monster.Abilities[i], Characters.AbilityScores.Modifier(Monster.Abilities[i]),
            Monster.Saves.Count == 6 ? Monster.Saves[i] : Characters.AbilityScores.Modifier(Monster.Abilities[i]))).ToList()
        : [];

    public bool HasAbilities => Abilities.Count > 0;

    public IReadOnlyList<MonsterSkill> Skills => Monster.Skills;

    public bool HasSkills => Skills.Count > 0;

    public IReadOnlyList<MonsterAttack> Attacks => Shown.Attacks;

    public bool HasAttacks => Attacks.Count > 0;

    public IReadOnlyList<CreatureTraitGroup> TraitGroups => Shown.Traits.GroupBy(t => t.Section)
        .Select(g => new CreatureTraitGroup(g.Key, g.ToList())).ToList();

    public bool HasTraits => Shown.Traits.Count > 0;

    public string Notes => Monster.Notes;

    public bool HasNotes => Monster.Notes.Length > 0;

    [ObservableProperty]
    private string? _status;

    // --- Rolls --------------------------------------------------------------------------------------------------------------

    private string Who => _who();

    private Task Roll(string label, DiceExpression dice) => _roll is null ? Task.CompletedTask : _roll(label, dice);

    [RelayCommand]
    private Task RollCheckAsync(CreatureAbilityRow? row) =>
        row is null ? Task.CompletedTask : Roll($"{Who}: prueba de {row.Short}", new DiceExpression(1, 20, row.Modifier));

    [RelayCommand]
    private Task RollSaveAsync(CreatureAbilityRow? row) =>
        row is null ? Task.CompletedTask : Roll($"{Who}: salvación de {row.Short}", new DiceExpression(1, 20, row.Save));

    [RelayCommand]
    private Task RollSkillAsync(MonsterSkill? skill) =>
        skill is null ? Task.CompletedTask : Roll($"{Who}: {Bestiary.SkillName(skill.Name)}", new DiceExpression(1, 20, skill.Bonus));

    [RelayCommand]
    private Task RollInitiativeAsync() => Roll($"{Who}: iniciativa", new DiceExpression(1, 20, Monster.Initiative));

    /// <summary>The attack roll: d20 plus the attack's bonus, at the chosen target if there is one.</summary>
    [RelayCommand]
    private Task AttackAsync(MonsterAttack? attack)
    {
        if (attack is null)
            return Task.CompletedTask;
        var target = _target();
        // The board knows how far the target is: an attack that does not reach it says so (the DM decides).
        var problem = target is not null && _distance() is { } feet ? attack.DistanceProblem(feet) : null;
        Status = problem is null ? null : $"⚠ {attack.Name}: {problem}.";
        var label = target is null ? $"{Who}: {attack.Name}" : $"{Who} → {target}: {attack.Name}";
        return Roll(problem is null ? label : $"{label} ({problem})", new DiceExpression(1, 20, attack.Bonus));
    }

    [RelayCommand]
    private Task DamageAsync(MonsterAttack? attack)
    {
        if (attack?.Damage is not { } damage || !DiceExpression.TryParse(damage, out var expression))
            return Task.CompletedTask;
        return Roll($"{Who}: daño de {attack.Name}{(attack.DamageType.Length > 0 ? $" ({attack.DamageType})" : "")}", expression);
    }

    // --- The DM's version ---------------------------------------------------------------------------------------------------

    public bool CanCustomize => _save is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartEditing), nameof(ShowsAbilities), nameof(ShowsNotes))]
    private bool _isEditing;

    public bool CanStartEditing => CanCustomize && !IsEditing;

    public bool ShowsAbilities => HasAbilities && !IsEditing;

    public bool ShowsNotes => HasNotes && !IsEditing;

    // A translation that arrived while the DM was typing shows once they are done.
    partial void OnIsEditingChanged(bool value)
    {
        if (!value && !_translated && _translator?.Known(Monster) is { } translation)
        {
            Shown = CreatureSpanish.Show(Monster, translation);
            _translated = true;
            TranslationStatus = null;
        }
    }

    [ObservableProperty]
    private string _editName = "";

    [ObservableProperty]
    private string _editKind = "";

    [ObservableProperty]
    private int _editArmorClass;

    [ObservableProperty]
    private int _editHitPoints;

    [ObservableProperty]
    private string _editHitDice = "";

    [ObservableProperty]
    private int _editSpeed;

    [ObservableProperty]
    private int _editInitiative;

    [ObservableProperty]
    private string _editChallenge = "";

    [ObservableProperty]
    private int _editExperience;

    [ObservableProperty]
    private string _editNotes = "";

    public ObservableCollection<EditableScore> EditScores { get; } = [];

    public ObservableCollection<EditableAttack> EditAttacks { get; } = [];

    public ObservableCollection<EditableTrait> EditTraits { get; } = [];

    /// <summary>The traits and actions, by section, with boxes while the DM changes the creature.</summary>
    public IReadOnlyList<IGrouping<string, EditableTrait>> EditTraitGroups => EditTraits.GroupBy(t => t.Section).ToList();

    [RelayCommand]
    private void StartEditing()
    {
        if (_save is null)
            return;
        var m = Monster;
        EditName = Shown.Name;
        EditKind = Shown.Kind;
        EditArmorClass = m.ArmorClass;
        EditHitPoints = m.HitPoints;
        EditHitDice = m.HitDice;
        EditSpeed = m.Speed;
        EditInitiative = m.Initiative;
        EditChallenge = m.Challenge;
        EditExperience = m.Experience;
        EditNotes = m.Notes;
        EditScores.Clear();
        var scores = m.Abilities.Count == 6 ? m.Abilities : [10, 10, 10, 10, 10, 10];
        for (var i = 0; i < 6; i++)
            EditScores.Add(new EditableScore(Shorts[i], scores[i]));
        EditAttacks.Clear();
        foreach (var attack in Shown.Attacks)
            EditAttacks.Add(EditableAttack.From(attack));
        EditTraits.Clear();
        foreach (var trait in Shown.Traits)
            EditTraits.Add(new EditableTrait(trait.Section, trait.Name, trait.Text));
        OnPropertyChanged(nameof(EditTraitGroups));
        Status = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelEditing()
    {
        Status = null;
        IsEditing = false;
    }

    [RelayCommand]
    private void AddAttack() => EditAttacks.Add(new EditableAttack { Name = "Ataque", Bonus = 3, Damage = "1d6+1", Reach = 5 });

    [System.Text.RegularExpressions.GeneratedRegex(@"^\d{1,4}(/\d{1,4})?$")]
    private static partial System.Text.RegularExpressions.Regex RangePattern();

    [RelayCommand]
    private void RemoveAttack(EditableAttack? attack)
    {
        if (attack is not null)
            EditAttacks.Remove(attack);
    }

    /// <summary>The creature as typed, or why not.</summary>
    public (Monster? Monster, string? Problem) Build()
    {
        var name = EditName.Trim();
        // The name the sheet shows in Spanish is still that creature: it keeps its own (so it replaces it in this campaign).
        if (string.Equals(name, Shown.Name, StringComparison.OrdinalIgnoreCase))
            name = Monster.Name;
        if (name.Length == 0 || name.Length > MaxName || name.Contains('`'))
            return (null, $"El nombre tiene que tener entre 1 y {MaxName} caracteres.");
        var attacks = new List<MonsterAttack>();
        foreach (var a in EditAttacks)
        {
            var attackName = a.Name.Trim();
            if (attackName.Length == 0)
                continue;
            var damage = a.Damage.Replace(" ", "").Replace('−', '-');
            if (damage.Length > 0 && !DiceExpression.TryParse(damage, out _))
                return (null, $"El daño de «{attackName}» tiene que ser como 1d6+2.");
            var range = a.Range.Replace(" ", "");
            if (range.Length > 0 && !RangePattern().IsMatch(range))
                return (null, $"La distancia de «{attackName}» tiene que ser como 80/320 o 60.");
            attacks.Add(new MonsterAttack(attackName.Length > MaxName ? attackName[..MaxName] : attackName, Math.Clamp(a.Bonus, -10, 30),
                damage.Length > 0 ? damage : null, a.DamageType.Trim().ToLowerInvariant(),
                a.Reach > 0 ? Math.Clamp(a.Reach, 5, 120) : null, range.Length > 0 ? range : null));
        }
        var old = Monster;
        var scores = EditScores.Select(s => Math.Clamp(s.Value, 1, 30)).ToList();
        // A save the creature is proficient in keeps its bonus over the new modifier.
        var saves = Enumerable.Range(0, 6).Select(i =>
        {
            var mod = Characters.AbilityScores.Modifier(scores[i]);
            var extra = old.Abilities.Count == 6 && old.Saves.Count == 6 ? old.Saves[i] - Characters.AbilityScores.Modifier(old.Abilities[i]) : 0;
            return mod + extra;
        }).ToList();
        var hitPoints = Math.Clamp(EditHitPoints, 1, 9999);
        var hitDice = EditHitDice.Trim();
        var notes = EditNotes.Trim();
        var kind = EditKind.Trim();
        var traits = EditTraits.Select(t => new MonsterTrait(t.Section, Cut(t.Name.Trim(), 120), Cut(t.Text.Replace("\r\n", "\n").Trim(), 6000)))
            .Where(t => t.Name.Length > 0 || t.Text.Length > 0).ToList();
        var monster = old with
        {
            Name = name,
            Kind = kind.Length == 0 || string.Equals(kind, Shown.Kind, StringComparison.Ordinal) ? old.Kind : Cut(kind, 120),
            ArmorClass = Math.Clamp(EditArmorClass, 0, 40),
            HitPoints = hitPoints,
            HitDice = hitDice.Length > 30 ? hitDice[..30] : hitDice,
            Speed = Math.Clamp(EditSpeed, 0, 300),
            Initiative = Math.Clamp(EditInitiative, -10, 30),
            Challenge = EditChallenge.Trim().Length > 0 ? EditChallenge.Trim() : old.Challenge,
            Experience = Math.Clamp(EditExperience, 0, 1_000_000),
            Abilities = scores,
            Saves = saves,
            Attacks = attacks,
            Notes = notes.Length > MaxNotes ? notes[..MaxNotes] : notes,
            Traits = traits,
            // What the DM saw is what is kept: Claude's Spanish (or the DM's words) needs no new translation.
            Translated = _translated,
            IsCustom = true,
            Base = old.Base ?? (old.IsCustom ? null : old.Name),
        };
        return (monster, null);
    }

    private static string Cut(string text, int max) => text.Length > max ? text[..max] : text;

    /// <summary>Keeps the DM's version in the campaign; a token that showed this creature now shows the new one.</summary>
    [RelayCommand]
    private void SaveEditing()
    {
        if (_save is null)
            return;
        var (monster, problem) = Build();
        if (monster is null)
        {
            Status = problem;
            return;
        }
        if (_save(monster) is { } refused)
        {
            Status = refused;
            return;
        }
        IsEditing = false;
        Monster = monster;
        Status = $"Guardada en la campaña como «{Shown.Name}».";
    }
}
