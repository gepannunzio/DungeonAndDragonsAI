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

/// <summary>A party member's sheet, laid out like the paper one: rolls on every number, and hit points kept up to date in play.</summary>
public sealed partial class CharacterSheetViewModel : ObservableObject
{
    private readonly Action<Character> _onChanged;

    /// <param name="onChanged">Called with the updated character when something changes in play (hit points, death saves...).</param>
    public CharacterSheetViewModel(Character character, Action<Character>? onChanged = null)
    {
        _character = character;
        _onChanged = onChanged ?? (_ => { });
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
                Srd5e.AbilityNames.First(a => a.Ability == s.Ability).Short))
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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HitPoints), nameof(HitPointsText), nameof(HitPointsFraction), nameof(TemporaryHitPoints),
        nameof(HitDiceText), nameof(Inspiration), nameof(DeathSaveSuccesses), nameof(DeathSaveFailures), nameof(IsDown))]
    private Character _character;

    /// <summary>How many points the damage and heal buttons apply.</summary>
    [ObservableProperty]
    private int _amount = 1;

    public string Name => Character.Name;

    public string RaceName => Srd5e.RaceName(Character.Race);

    public string ClassAndLevel => $"{Srd5e.ClassName(Character.Class)} {Character.Level}";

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

    public IReadOnlyList<SheetAbility> Abilities { get; }

    public IReadOnlyList<SheetRoll> SavingThrows { get; }

    public IReadOnlyList<SheetRoll> Skills { get; }

    public IReadOnlyList<SheetAttack> Attacks { get; }

    public bool HasAttacks => Attacks.Count > 0;

    public SheetRoll Initiative { get; }

    public SheetRoll HitDie { get; }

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

    public string HitDiceText => $"{Character.Level - Character.HitDiceUsed} de {Character.Level}d{HitDie.Expression.Sides}";

    public bool Inspiration => Character.Inspiration;

    public int DeathSaveSuccesses => Character.DeathSaveSuccesses;

    public int DeathSaveFailures => Character.DeathSaveFailures;

    public string Equipment => Character.Equipment;

    public IReadOnlyList<SheetValue> Coins =>
    [
        new("PC", Character.Coins.Copper.ToString()),
        new("PP", Character.Coins.Silver.ToString()),
        new("PE", Character.Coins.Electrum.ToString()),
        new("PO", Character.Coins.Gold.ToString()),
        new("PPT", Character.Coins.Platinum.ToString()),
    ];

    public IReadOnlyList<string> Features => Character.Features
        .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public string PersonalityTraits => Character.PersonalityTraits;

    public string Ideals => Character.Ideals;

    public string Bonds => Character.Bonds;

    public string Flaws => Character.Flaws;

    public string Backstory => Character.Backstory;

    /// <summary>Sets hit points from outside, such as a token on the combat board. Does nothing when they already match.</summary>
    public void SetHitPoints(int hitPoints)
    {
        var value = Math.Clamp(hitPoints, 0, MaxHitPoints);
        if (value != HitPoints)
            Change(Character with { CurrentHitPoints = value });
    }

    /// <summary>Takes damage from temporary hit points first, as the rules say.</summary>
    [RelayCommand]
    private void Damage()
    {
        var damage = Math.Max(0, Amount);
        var fromTemporary = Math.Min(damage, TemporaryHitPoints);
        Change(Character with
        {
            TemporaryHitPoints = TemporaryHitPoints - fromTemporary,
            CurrentHitPoints = Math.Max(0, HitPoints - (damage - fromTemporary)),
        });
    }

    /// <summary>Heals up to the maximum. Any healing brings a dying character back, so the death saves reset.</summary>
    [RelayCommand]
    private void Heal()
    {
        var healed = Math.Min(MaxHitPoints, HitPoints + Math.Max(0, Amount));
        Change(Character with
        {
            CurrentHitPoints = healed,
            DeathSaveSuccesses = healed > 0 ? 0 : DeathSaveSuccesses,
            DeathSaveFailures = healed > 0 ? 0 : DeathSaveFailures,
        });
    }

    /// <summary>Temporary hit points do not stack: the new amount replaces the old one if it is higher.</summary>
    [RelayCommand]
    private void AddTemporaryHitPoints() =>
        Change(Character with { TemporaryHitPoints = Math.Max(TemporaryHitPoints, Math.Max(0, Amount)) });

    [RelayCommand]
    private void ToggleInspiration() => Change(Character with { Inspiration = !Inspiration });

    /// <summary>Each click marks one more success; after the third it clears them.</summary>
    [RelayCommand]
    private void MarkDeathSuccess() => Change(Character with { DeathSaveSuccesses = (DeathSaveSuccesses + 1) % 4 });

    [RelayCommand]
    private void MarkDeathFailure() => Change(Character with { DeathSaveFailures = (DeathSaveFailures + 1) % 4 });

    /// <summary>Marks one hit die as spent, after rolling it.</summary>
    [RelayCommand]
    private void SpendHitDie()
    {
        if (Character.HitDiceUsed < Character.Level)
            Change(Character with { HitDiceUsed = Character.HitDiceUsed + 1 });
    }

    /// <summary>A long rest: full hit points, half the hit dice back (at least one), no temporary points or death saves.</summary>
    [RelayCommand]
    private void LongRest() => Change(Character with
    {
        CurrentHitPoints = null,
        TemporaryHitPoints = 0,
        HitDiceUsed = Math.Max(0, Character.HitDiceUsed - Math.Max(1, Character.Level / 2)),
        DeathSaveSuccesses = 0,
        DeathSaveFailures = 0,
    });

    private void Change(Character updated)
    {
        if (updated.CurrentHitPoints == updated.MaxHitPoints)
            updated = updated with { CurrentHitPoints = null };
        if (updated == Character)
            return;
        Character = updated;
        _onChanged(updated);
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
