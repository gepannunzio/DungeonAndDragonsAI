using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Combat;
using DndAi.Core.Dice;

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

    public static EditableAttack From(MonsterAttack attack) => new()
    {
        Name = attack.Name, Bonus = attack.Bonus, Damage = attack.Damage ?? "", DamageType = attack.DamageType,
    };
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
    private readonly Func<Monster, string?>? _save;

    /// <param name="roll">Rolls with the DM's dice: a label and the dice.</param>
    /// <param name="who">Who rolls: the token's name ("Goblin 2"), or the creature's.</param>
    /// <param name="target">Whom an attack goes at ("Lira (CA 15)"), or null.</param>
    /// <param name="save">Keeps the DM's version of the creature; returns why not, or null.</param>
    public CreatureSheetViewModel(Monster monster, Func<string, DiceExpression, Task>? roll = null, Func<string>? who = null,
        Func<string?>? target = null, Func<Monster, string?>? save = null)
    {
        _monster = monster;
        _roll = roll;
        _who = who ?? (() => Monster.Name);
        _target = target ?? (() => null);
        _save = save;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(Subtitle), nameof(ArmorClassText), nameof(HitPointsText), nameof(SpeedText), nameof(InitiativeText),
        nameof(Abilities), nameof(HasAbilities), nameof(Skills), nameof(HasSkills), nameof(Attacks), nameof(HasAttacks), nameof(TraitGroups),
        nameof(HasTraits), nameof(Notes), nameof(HasNotes), nameof(IsCustom))]
    private Monster _monster;

    public string Name => Monster.Name;

    /// <summary>"Small Fey (Goblinoid) · VD 1/4 · 50 PX".</summary>
    public string Subtitle => $"{Monster.Kind} · VD {Monster.Challenge} · {Monster.Experience:N0} PX" + (Monster.IsCustom ? " · versión tuya" : "");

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

    public IReadOnlyList<MonsterAttack> Attacks => Monster.Attacks;

    public bool HasAttacks => Attacks.Count > 0;

    public IReadOnlyList<CreatureTraitGroup> TraitGroups => Monster.Traits.GroupBy(t => t.Section)
        .Select(g => new CreatureTraitGroup(g.Key, g.ToList())).ToList();

    public bool HasTraits => Monster.Traits.Count > 0;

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
        return Roll(target is null ? $"{Who}: {attack.Name}" : $"{Who} → {target}: {attack.Name}", new DiceExpression(1, 20, attack.Bonus));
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
    private bool _isEditing;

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

    [RelayCommand]
    private void StartEditing()
    {
        if (_save is null)
            return;
        var m = Monster;
        EditName = m.Name;
        EditKind = m.Kind;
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
        foreach (var attack in m.Attacks)
            EditAttacks.Add(EditableAttack.From(attack));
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
    private void AddAttack() => EditAttacks.Add(new EditableAttack { Name = "Ataque", Bonus = 3, Damage = "1d6+1" });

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
            attacks.Add(new MonsterAttack(attackName.Length > MaxName ? attackName[..MaxName] : attackName, Math.Clamp(a.Bonus, -10, 30),
                damage.Length > 0 ? damage : null, a.DamageType.Trim().ToLowerInvariant()));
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
        var monster = old with
        {
            Name = name,
            Kind = EditKind.Trim().Length > 0 ? EditKind.Trim() : old.Kind,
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
            IsCustom = true,
            Base = old.Base ?? (old.IsCustom ? null : old.Name),
        };
        return (monster, null);
    }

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
        Monster = monster;
        Status = $"Guardada en la campaña como «{monster.Name}».";
        IsEditing = false;
    }
}
