using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>
/// The races, classes and skills of the 5e SRD, with Spanish names for the UI. The 2024 species and backgrounds live in
/// <see cref="Rules2024"/>; the methods that take a <see cref="RulesEdition"/> pick between both.
/// </summary>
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

    private static readonly IReadOnlyList<RaceInfo> Species2024 = Rules2024.Species.Select(s => new RaceInfo(s.Id, s.Name, s.Speed)).ToList();

    /// <summary>The races of 2014, or the species of 2024.</summary>
    public static IReadOnlyList<RaceInfo> RacesFor(RulesEdition edition) => edition == RulesEdition.Revised2024 ? Species2024 : Races;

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

    /// <summary>Racial ability score increases, the SRD subrace's included. Half-elves also add 1 to two other abilities (see <see cref="RacialBonuses"/>).</summary>
    private static readonly Dictionary<string, (Ability Ability, int Bonus)[]> RaceBonusTable = new()
    {
        // The SRD's subrace of each race comes with it: hill dwarf (+1 WIS), high elf (+1 INT), lightfoot halfling (+1 CHA), rock gnome (+1 CON).
        ["dwarf"] = [(Ability.Constitution, 2), (Ability.Wisdom, 1)],
        ["elf"] = [(Ability.Dexterity, 2), (Ability.Intelligence, 1)],
        ["halfling"] = [(Ability.Dexterity, 2), (Ability.Charisma, 1)],
        ["human"] = [(Ability.Strength, 1), (Ability.Dexterity, 1), (Ability.Constitution, 1), (Ability.Intelligence, 1), (Ability.Wisdom, 1), (Ability.Charisma, 1)],
        ["dragonborn"] = [(Ability.Strength, 2), (Ability.Charisma, 1)],
        ["gnome"] = [(Ability.Intelligence, 2), (Ability.Constitution, 1)],
        ["half-elf"] = [(Ability.Charisma, 2)],
        ["half-orc"] = [(Ability.Strength, 2), (Ability.Constitution, 1)],
        ["tiefling"] = [(Ability.Charisma, 2), (Ability.Intelligence, 1)],
    };

    /// <summary>What the race adds to each ability, given the scores before the bonus.
    /// Half-elves put their two free +1s on their two highest abilities other than Charisma.</summary>
    public static AbilityScores RacialBonuses(string raceId, AbilityScores baseScores)
    {
        var bonus = new AbilityScores(0, 0, 0, 0, 0, 0);
        foreach (var (ability, value) in RaceBonusTable.GetValueOrDefault(raceId) ?? [])
            bonus = bonus.With(ability, bonus[ability] + value);
        if (raceId == "half-elf")
        {
            var picks = Enum.GetValues<Ability>().Where(a => a != Ability.Charisma)
                .OrderByDescending(a => baseScores[a]).ThenBy(a => a).Take(2);
            foreach (var ability in picks)
                bonus = bonus.With(ability, bonus[ability] + 1);
        }
        return bonus;
    }

    /// <summary>The racial increases in words, for the race step: "+2 CON".</summary>
    public static string RacialBonusText(string raceId) => raceId switch
    {
        "human" => "+1 a todos los atributos",
        "half-elf" => "+2 CAR y +1 a tus dos atributos más altos",
        _ => string.Join(", ", (RaceBonusTable.GetValueOrDefault(raceId) ?? []).Select(b => $"+{b.Bonus} {AbilityNames.First(a => a.Ability == b.Ability).Short}")),
    };

    /// <summary>Level 1 racial traits, in short Spanish lines for the sheet.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> RaceTraits = new Dictionary<string, string[]>
    {
        ["dwarf"] = ["Enano de las colinas (la subraza del SRD).", "Visión en la oscuridad (60 pies).", "Resistencia enana: ventaja en salvaciones contra veneno y resistencia al daño de veneno.", "Afinidad con la piedra: competencia doble en Historia sobre trabajos en piedra.", "Dureza enana: +1 PV por nivel (ya sumado)."],
        ["elf"] = ["Alto elfo (la subraza del SRD).", "Visión en la oscuridad (60 pies).", "Sentidos agudos: competencia en Percepción (ya marcada).", "Linaje feérico: ventaja contra ser hechizado; la magia no te puede dormir.", "Trance: descansás meditando 4 horas.", "Truco: uno de la lista del mago, con Inteligencia."],
        ["halfling"] = ["Mediano piesligeros (la subraza del SRD).", "Afortunado: repetís un 1 natural en ataques, pruebas y salvaciones.", "Valiente: ventaja en salvaciones contra el miedo.", "Agilidad de mediano: pasás por el espacio de criaturas más grandes.", "Sigiloso por naturaleza: podés esconderte detrás de una criatura más grande que vos."],
        ["human"] = ["Versátil: +1 a todos los atributos."],
        ["dragonborn"] = ["Ataque de aliento según tu linaje dracónico (2d6, salvación CD 8 + CON + competencia).", "Resistencia al tipo de daño de tu linaje."],
        ["gnome"] = ["Gnomo de las rocas (la subraza del SRD).", "Visión en la oscuridad (60 pies).", "Astucia gnoma: ventaja en salvaciones de INT, SAB y CAR contra la magia.", "Saber del artífice: competencia doble en Historia sobre objetos mágicos y artefactos.", "Manitas: armás pequeños aparatos de relojería con tus herramientas."],
        ["half-elf"] = ["Visión en la oscuridad (60 pies).", "Linaje feérico: ventaja contra ser hechizado; la magia no te puede dormir.", "Versatilidad: dos habilidades más a elección."],
        ["half-orc"] = ["Visión en la oscuridad (60 pies).", "Amenazador: competencia en Intimidación (ya marcada).", "Aguante incansable: una vez por descanso largo, quedás con 1 PV en vez de caer a 0.", "Ataques salvajes: en un crítico cuerpo a cuerpo sumás otro dado de daño."],
        ["tiefling"] = ["Visión en la oscuridad (60 pies).", "Resistencia infernal: resistencia al daño de fuego.", "Legado infernal: conocés el truco taumaturgia."],
    };

    /// <summary>Level 1 class features, in short Spanish lines for the sheet.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> ClassFeatures = new Dictionary<string, string[]>
    {
        ["barbarian"] = ["Furia (2 por descanso largo): acción adicional; ventaja en pruebas y salvaciones de FUE, +2 al daño cuerpo a cuerpo y resistencia a daño contundente, cortante y perforante.", "Defensa sin armadura: CA 10 + DES + CON."],
        ["bard"] = ["Lanzamiento de conjuros (Carisma).", "Inspiración bárdica (d6): acción adicional, un aliado suma el dado a una tirada. Usos: tu modificador de CAR por descanso largo."],
        ["cleric"] = ["Lanzamiento de conjuros (Sabiduría).", "Dominio divino: elegís el dominio de tu dios."],
        ["druid"] = ["Druídico: el idioma secreto de los druidas.", "Lanzamiento de conjuros (Sabiduría)."],
        ["fighter"] = ["Estilo de combate: elegí uno (Arquería, Defensa, Duelo, Gran arma, Protección o Dos armas).", "Tomar aliento: acción adicional, recuperás 1d10 + tu nivel en PV. Una vez por descanso."],
        ["monk"] = ["Defensa sin armadura: CA 10 + DES + SAB.", "Artes marciales: golpes desarmados de 1d4 con DES y un golpe extra como acción adicional."],
        ["paladin"] = ["Sentido divino: detectás celestiales, infernales y no muertos cercanos.", "Imposición de manos: una reserva de 5 × tu nivel en PV para curar al tacto."],
        ["ranger"] = ["Enemigo predilecto: ventaja para rastrearlo y recordar datos sobre él.", "Explorador nato: te movés y rastreás mejor en tu terreno predilecto."],
        ["rogue"] = ["Pericia: el doble de competencia en dos habilidades.", "Ataque furtivo (1d6): una vez por turno, con ventaja o con un aliado al lado del objetivo.", "Jerga de ladrones."],
        ["sorcerer"] = ["Lanzamiento de conjuros (Carisma).", "Origen hechicero: de dónde viene tu magia."],
        ["warlock"] = ["Patrón de otro mundo: quién te da el poder.", "Magia de pacto (Carisma): pocos espacios que vuelven con un descanso corto."],
        ["wizard"] = ["Lanzamiento de conjuros (Inteligencia), con libro de conjuros.", "Recuperación arcana: una vez por día, tras un descanso corto, recuperás espacios de conjuro."],
    };

    /// <summary>The race's traits of 2014, or the species' of 2024.</summary>
    public static IReadOnlyList<string> TraitsOf(string raceId, RulesEdition edition = RulesEdition.Classic2014) =>
        (edition == RulesEdition.Revised2024 ? Rules2024.SpeciesById(raceId)?.Traits : RaceTraits.GetValueOrDefault(raceId)) ?? [];

    /// <summary>
    /// The starting features text: racial traits, then the class features up to the level. In 2024 the background's origin
    /// feat goes between them.
    /// </summary>
    public static string DefaultFeatures(string raceId, string classId, int level = 1, string? subclass = null, RulesEdition edition = RulesEdition.Classic2014, string? background = null)
    {
        var feat = edition == RulesEdition.Revised2024 && Rules2024.FindBackground(background) is { } known ? [Rules2024.FeatLine(known)] : Array.Empty<string>();
        return string.Join("\n", TraitsOf(raceId, edition).Concat(feat).Concat(ClassProgression.Features(classId, level, subclass, edition)));
    }

    public sealed record ClassBlurb(string Summary, Ability KeyAbility);

    /// <summary>One line per class for the class cards, and the ability it leans on.</summary>
    public static readonly IReadOnlyDictionary<string, ClassBlurb> ClassBlurbs = new Dictionary<string, ClassBlurb>
    {
        ["barbarian"] = new("Furia y aguante en primera línea.", Ability.Strength),
        ["bard"] = new("Música, magia y labia.", Ability.Charisma),
        ["cleric"] = new("Sana y castiga en nombre de un dios.", Ability.Wisdom),
        ["druid"] = new("Magia de la naturaleza y formas animales.", Ability.Wisdom),
        ["fighter"] = new("Maestro de armas y armaduras. Aguanta y pega.", Ability.Strength),
        ["monk"] = new("Artes marciales y reflejos sobrenaturales.", Ability.Dexterity),
        ["paladin"] = new("Juramento sagrado, armadura pesada y castigo.", Ability.Strength),
        ["ranger"] = new("Rastreo, arco y terreno salvaje.", Ability.Dexterity),
        ["rogue"] = new("Sigilo, trampas y ataque furtivo.", Ability.Dexterity),
        ["sorcerer"] = new("Magia innata: pocos conjuros, muy fuertes.", Ability.Charisma),
        ["warlock"] = new("Poder prestado por un patrón.", Ability.Charisma),
        ["wizard"] = new("El repertorio de conjuros más amplio.", Ability.Intelligence),
    };

    public sealed record AlignmentInfo(string Id, string Name);

    public static readonly IReadOnlyList<AlignmentInfo> Alignments =
    [
        new("lawful-good", "Legal bueno"),
        new("neutral-good", "Neutral bueno"),
        new("chaotic-good", "Caótico bueno"),
        new("lawful-neutral", "Legal neutral"),
        new("neutral", "Neutral"),
        new("chaotic-neutral", "Caótico neutral"),
        new("lawful-evil", "Legal malvado"),
        new("neutral-evil", "Neutral malvado"),
        new("chaotic-evil", "Caótico malvado"),
    ];

    public static string AlignmentName(string? id) => Alignments.FirstOrDefault(a => a.Id == id)?.Name ?? id ?? "";

    private static readonly int[] XpThresholds = [0, 300, 900, 2700, 6500, 14000, 23000, 34000, 48000, 64000, 85000, 100000, 120000, 140000, 165000, 195000, 225000, 265000, 305000, 355000];

    /// <summary>The experience a character starts with at a level: the least that level needs.</summary>
    public static int ExperienceAtLevel(int level) => XpThresholds[Math.Clamp(level, 1, 20) - 1];

    /// <summary>Experience needed to reach the next level, or null at level 20.</summary>
    public static int? ExperienceForNextLevel(int level) => level is >= 1 and < 20 ? XpThresholds[level] : null;

    /// <summary>A race of 2014 or a species of 2024 (goliath, orc); a race both have comes as 2014 has it.</summary>
    public static RaceInfo? RaceById(string? id) => Races.FirstOrDefault(r => r.Id == id) ?? Species2024.FirstOrDefault(r => r.Id == id);

    /// <summary>The race as the edition has it (a 2024 dwarf walks 30 feet), or as the other one if it lacks it.</summary>
    public static RaceInfo? RaceById(string? id, RulesEdition edition) => RacesFor(edition).FirstOrDefault(r => r.Id == id) ?? RaceById(id);

    public static ClassInfo? ClassById(string? id) => Classes.FirstOrDefault(c => c.Id == id);

    /// <summary>The class as the edition has it: in 2024 the fighter and the wizard have one more skill to choose from.</summary>
    public static ClassInfo? ClassById(string? id, RulesEdition edition) =>
        ClassById(id) is { } cls && edition == RulesEdition.Revised2024 ? cls with { SkillOptions = Rules2024.SkillOptions(cls) } : ClassById(id);

    public static SkillInfo? SkillById(string? id) => Skills.FirstOrDefault(s => s.Id == id);

    public static string RaceName(string id) => RaceById(id)?.Name ?? id;

    public static string ClassName(string id) => ClassById(id)?.Name ?? id;

    public static string AbilityName(Ability ability) => AbilityNames.First(a => a.Ability == ability).Name;

    public static int ProficiencyBonus(int level) => 2 + (Math.Clamp(level, 1, 20) - 1) / 4;

    /// <summary>
    /// Hit points with the class's hit die: the maximum at level 1, then the rounded-up average per level. The SRD sorcerer
    /// (draconic bloodline) adds one per level; in 2024 from level 3 (3, then one more per level), plus the Tough feat's. The
    /// dwarf adds one per level in both (the 2014 hill dwarf's toughness, the 2024 dwarf's).
    /// </summary>
    public static int SuggestedHitPoints(string classId, int level, int constitutionScore, string? subclass = null, RulesEdition edition = RulesEdition.Classic2014,
        string? raceId = null, string? background = null)
    {
        var hitDie = ClassById(classId)?.HitDie ?? 8;
        var con = AbilityScores.Modifier(constitutionScore);
        var perLevel = hitDie / 2 + 1;
        level = Math.Clamp(level, 1, 20);
        var draconic = classId == "sorcerer" && ClassProgression.IsSrdSubclass(classId, subclass, edition);
        var bloodline = edition == RulesEdition.Revised2024
            ? (draconic && level >= 3 ? level : 0) + Rules2024.OriginHitPoints(raceId, background, level)
            : (draconic ? level : 0) + (raceId == "dwarf" ? level : 0);
        return Math.Max(1, hitDie + con + (level - 1) * Math.Max(1, perLevel + con) + bloodline);
    }
}
