using DndAi.Core.Characters;
using DndAi.Core.Dice;

namespace DndAi.Core.ViewModels;

/// <summary>A roll the sheet offers with one click, such as "Sigilo +5".</summary>
public sealed record SheetRoll(string Name, string Label, DiceExpression Expression, bool Proficient = false)
{
    public string ModifierText => AbilityScoreViewModel.Signed(Expression.Modifier);
}

/// <summary>A party member's sheet in the chat, with its checks and saves ready to roll.</summary>
public sealed class CharacterSheetViewModel
{
    public CharacterSheetViewModel(Character character)
    {
        Character = character;
        Abilities = Srd5e.AbilityNames
            .Select(a => new SheetRoll($"{a.Short} {character.Abilities[a.Ability]}", $"{character.Name}, prueba de {a.Name}",
                D20(character.Abilities.ModifierOf(a.Ability))))
            .ToList();
        SavingThrows = Srd5e.AbilityNames
            .Select(a => new SheetRoll(a.Name, $"{character.Name}, salvación de {a.Name}", D20(character.SavingThrowModifier(a.Ability)),
                Srd5e.ClassById(character.Class)?.SavingThrows.Contains(a.Ability) == true))
            .ToList();
        Skills = Srd5e.Skills
            .Select(s => new SheetRoll(s.Name, $"{character.Name}, {s.Name}", D20(character.SkillModifier(s)), character.SkillProficiencies.Contains(s.Id)))
            .ToList();
    }

    public Character Character { get; }

    public string Name => Character.Name;

    public string Subtitle => $"{Srd5e.RaceName(Character.Race)} · {Srd5e.ClassName(Character.Class)} {Character.Level}";

    public string Stats => $"PV {Character.MaxHitPoints} · CA {Character.ArmorClass} · {Character.Speed} pies · Competencia +{Character.ProficiencyBonus}";

    public bool IsCompanion => Character.Controller == CharacterController.Claude;

    public string ControllerLabel => IsCompanion ? "Lo maneja el DM" : "Lo manejás vos";

    public IReadOnlyList<SheetRoll> Abilities { get; }

    public IReadOnlyList<SheetRoll> SavingThrows { get; }

    public IReadOnlyList<SheetRoll> Skills { get; }

    public string Equipment => Character.Equipment;

    public string Backstory => Character.Backstory;

    private static DiceExpression D20(int modifier) => new(1, 20, modifier);
}
