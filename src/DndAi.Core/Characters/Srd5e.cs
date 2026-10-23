namespace DndAi.Core.Characters;

/// <summary>The races, classes and skills of the 5e SRD, with Spanish names for the UI.</summary>
public static class Srd5e
{
    public sealed record RaceInfo(string Id, string Name, int Speed);

    public sealed record ClassInfo(string Id, string Name, int HitDie, IReadOnlyList<Ability> SavingThrows, int SkillChoices, IReadOnlyList<string> SkillOptions);

    public sealed record SkillInfo(string Id, string Name, Ability Ability);

    public static readonly IReadOnlyList<RaceInfo> Races =
    [
        new("dwarf", "Enano", 25),
        new("elf", "Elfo", 30),
        new("halfling", "Mediano", 25),
        new("human", "Humano", 30),
        new("dragonborn", "Dracónido", 30),
        new("gnome", "Gnomo", 25),
        new("half-elf", "Semielfo", 30),
        new("half-orc", "Semiorco", 30),
        new("tiefling", "Tiflin", 30),
    ];

    public static readonly IReadOnlyList<SkillInfo> Skills =
    [
        new("acrobatics", "Acrobacias", Ability.Dexterity),
        new("animal-handling", "Trato con animales", Ability.Wisdom),
        new("arcana", "Arcanos", Ability.Intelligence),
        new("athletics", "Atletismo", Ability.Strength),
        new("deception", "Engaño", Ability.Charisma),
        new("history", "Historia", Ability.Intelligence),
        new("insight", "Perspicacia", Ability.Wisdom),
        new("intimidation", "Intimidación", Ability.Charisma),
        new("investigation", "Investigación", Ability.Intelligence),
        new("medicine", "Medicina", Ability.Wisdom),
        new("nature", "Naturaleza", Ability.Intelligence),
        new("perception", "Percepción", Ability.Wisdom),
        new("performance", "Interpretación", Ability.Charisma),
        new("persuasion", "Persuasión", Ability.Charisma),
        new("religion", "Religión", Ability.Intelligence),
        new("sleight-of-hand", "Juego de manos", Ability.Dexterity),
        new("stealth", "Sigilo", Ability.Dexterity),
        new("survival", "Supervivencia", Ability.Wisdom),
    ];

    private static readonly string[] AllSkills = Skills.Select(s => s.Id).ToArray();

    public static readonly IReadOnlyList<ClassInfo> Classes =
    [
        new("barbarian", "Bárbaro", 12, [Ability.Strength, Ability.Constitution], 2, ["animal-handling", "athletics", "intimidation", "nature", "perception", "survival"]),
        new("bard", "Bardo", 8, [Ability.Dexterity, Ability.Charisma], 3, AllSkills),
        new("cleric", "Clérigo", 8, [Ability.Wisdom, Ability.Charisma], 2, ["history", "insight", "medicine", "persuasion", "religion"]),
        new("druid", "Druida", 8, [Ability.Intelligence, Ability.Wisdom], 2, ["arcana", "animal-handling", "insight", "medicine", "nature", "perception", "religion", "survival"]),
        new("fighter", "Guerrero", 10, [Ability.Strength, Ability.Constitution], 2, ["acrobatics", "animal-handling", "athletics", "history", "insight", "intimidation", "perception", "survival"]),
        new("monk", "Monje", 8, [Ability.Strength, Ability.Dexterity], 2, ["acrobatics", "athletics", "history", "insight", "religion", "stealth"]),
        new("paladin", "Paladín", 10, [Ability.Wisdom, Ability.Charisma], 2, ["athletics", "insight", "intimidation", "medicine", "persuasion", "religion"]),
        new("ranger", "Explorador", 10, [Ability.Strength, Ability.Dexterity], 3, ["animal-handling", "athletics", "insight", "investigation", "nature", "perception", "stealth", "survival"]),
        new("rogue", "Pícaro", 8, [Ability.Dexterity, Ability.Intelligence], 4, ["acrobatics", "athletics", "deception", "insight", "intimidation", "investigation", "perception", "performance", "persuasion", "sleight-of-hand", "stealth"]),
        new("sorcerer", "Hechicero", 6, [Ability.Constitution, Ability.Charisma], 2, ["arcana", "deception", "insight", "intimidation", "persuasion", "religion"]),
        new("warlock", "Brujo", 8, [Ability.Wisdom, Ability.Charisma], 2, ["arcana", "deception", "history", "intimidation", "investigation", "nature", "religion"]),
        new("wizard", "Mago", 6, [Ability.Intelligence, Ability.Wisdom], 2, ["arcana", "history", "insight", "investigation", "medicine", "religion"]),
    ];

    /// <summary>The scores every character can take instead of rolling.</summary>
    public static readonly IReadOnlyList<int> StandardArray = [15, 14, 13, 12, 10, 8];

    public static readonly IReadOnlyList<(Ability Ability, string Name, string Short)> AbilityNames =
    [
        (Ability.Strength, "Fuerza", "FUE"),
        (Ability.Dexterity, "Destreza", "DES"),
        (Ability.Constitution, "Constitución", "CON"),
        (Ability.Intelligence, "Inteligencia", "INT"),
        (Ability.Wisdom, "Sabiduría", "SAB"),
        (Ability.Charisma, "Carisma", "CAR"),
    ];

    public static RaceInfo? RaceById(string? id) => Races.FirstOrDefault(r => r.Id == id);

    public static ClassInfo? ClassById(string? id) => Classes.FirstOrDefault(c => c.Id == id);

    public static SkillInfo? SkillById(string? id) => Skills.FirstOrDefault(s => s.Id == id);

    public static string RaceName(string id) => RaceById(id)?.Name ?? id;

    public static string ClassName(string id) => ClassById(id)?.Name ?? id;

    public static string AbilityName(Ability ability) => AbilityNames.First(a => a.Ability == ability).Name;

    public static int ProficiencyBonus(int level) => 2 + (Math.Clamp(level, 1, 20) - 1) / 4;

    /// <summary>Hit points with the class's hit die: the maximum at level 1, then the rounded-up average per level.</summary>
    public static int SuggestedHitPoints(string classId, int level, int constitutionScore)
    {
        var hitDie = ClassById(classId)?.HitDie ?? 8;
        var con = AbilityScores.Modifier(constitutionScore);
        var perLevel = hitDie / 2 + 1;
        return Math.Max(1, hitDie + con + (Math.Clamp(level, 1, 20) - 1) * Math.Max(1, perLevel + con));
    }
}
