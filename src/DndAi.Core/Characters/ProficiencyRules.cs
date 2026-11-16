using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>
/// What a character is proficient in from their race or species, background and class: the skills those give on their own,
/// the free picks they add, expertise, and the armor, weapons, tools and languages the sheet lists. SRD 5.1 (2014) and SRD 5.2
/// (2024) facts; the Player's Handbook's backgrounds appear only with the plain facts a player picks them by (skills, tools,
/// how many languages), never with their rules text.
/// </summary>
public static class ProficiencyRules
{
    /// <summary>A 2014 background: the two skills it gives, its tools and how many languages of the player's choice.</summary>
    public sealed record Background2014(string Name, string EnglishName, string[] Skills, string Tools, int Languages);

    /// <summary>The backgrounds the 2014 background step offers (the SRD's Acolyte and the Player's Handbook's common ones).</summary>
    public static readonly IReadOnlyList<Background2014> Backgrounds2014 =
    [
        new("Acólito", "Acolyte", ["insight", "religion"], "", 2),
        new("Soldado", "Soldier", ["athletics", "intimidation"], "un juego de apuestas, vehículos terrestres", 0),
        new("Criminal", "Criminal", ["deception", "stealth"], "un juego de apuestas, herramientas de ladrón", 0),
        new("Sabio", "Sage", ["arcana", "history"], "", 2),
        new("Noble", "Noble", ["history", "persuasion"], "un juego de apuestas", 1),
        new("Forastero", "Outlander", ["athletics", "survival"], "un instrumento musical", 1),
        new("Artesano", "Guild Artisan", ["insight", "persuasion"], "unas herramientas de artesano", 1),
        new("Artista", "Entertainer", ["acrobatics", "performance"], "útiles de disfraz, un instrumento musical", 0),
        new("Ermitaño", "Hermit", ["medicine", "religion"], "útiles de herborista", 1),
        new("Héroe del pueblo", "Folk Hero", ["animal-handling", "survival"], "unas herramientas de artesano, vehículos terrestres", 0),
        new("Huérfano", "Urchin", ["sleight-of-hand", "stealth"], "útiles de disfraz, herramientas de ladrón", 0),
        new("Marinero", "Sailor", ["athletics", "perception"], "herramientas de navegante, vehículos acuáticos", 0),
        new("Charlatán", "Charlatan", ["deception", "sleight-of-hand"], "útiles de disfraz, útiles de falsificación", 0),
    ];

    /// <summary>A 2014 background by its Spanish or English name, whatever the case or accents.</summary>
    public static Background2014? FindBackground2014(string? name)
    {
        var wanted = Weapons.Normalize((name ?? "").Trim());
        return wanted.Length == 0 ? null
            : Backgrounds2014.FirstOrDefault(b => Weapons.Normalize(b.Name) == wanted || Weapons.Normalize(b.EnglishName) == wanted);
    }

    /// <summary>The skills the race gives on its own in 2014: the elf's Perception, the half-orc's Intimidation.</summary>
    private static IReadOnlyList<string> RaceSkills(string? raceId, RulesEdition edition) => edition == RulesEdition.Revised2024 ? [] : raceId switch
    {
        "elf" => ["perception"],
        "half-orc" => ["intimidation"],
        _ => [],
    };

    /// <summary>The background's two skills, when the app knows the background.</summary>
    public static IReadOnlyList<string> BackgroundSkills(string? background, RulesEdition edition) => edition == RulesEdition.Revised2024
        ? Rules2024.FindBackground(background)?.Skills ?? []
        : FindBackground2014(background)?.Skills ?? [];

    /// <summary>The skills the race and a known background mark by themselves.</summary>
    public static IReadOnlyList<string> GrantedSkills(string? raceId, string? background, RulesEdition edition) =>
        RaceSkills(raceId, edition).Concat(BackgroundSkills(background, edition)).Distinct().ToList();

    /// <summary>
    /// The skills a character of level 1 has in all: the class's picks, the background's two (its own or picked by the player for
    /// a background of their own), the race's (fixed and free: the half-elf's two, the 2024 human's and elf's one) and the three
    /// of the Skilled origin feat (2024). When two sources give the same skill, the player picks another one, so the count holds.
    /// </summary>
    public static int ExpectedSkills(string? raceId, string? background, string? classId, RulesEdition edition)
    {
        var cls = Srd5e.ClassById(classId);
        var count = (cls?.SkillChoices ?? 2) + 2 + RaceSkills(raceId, edition).Count;
        if (edition == RulesEdition.Revised2024)
        {
            count += Rules2024.SpeciesById(raceId)?.ExtraSkills ?? 0;
            if (Rules2024.FindBackground(background)?.Feat.EnglishName == "Skilled")
                count += 3;
        }
        else if (raceId == "half-elf")
            count += 2;
        return count;
    }

    /// <summary>The free skills the race or the origin feat add, in words for the skills step ("más 2 de tu raza").</summary>
    public static string ExtraSkillsText(string? raceId, string? background, RulesEdition edition)
    {
        var parts = new List<string>();
        if (edition == RulesEdition.Revised2024)
        {
            if (Rules2024.SpeciesById(raceId)?.ExtraSkills is > 0 and var species)
                parts.Add($"{species} de tu especie");
            if (Rules2024.FindBackground(background)?.Feat.EnglishName == "Skilled")
                parts.Add("3 de la dote Habilidoso (o herramientas)");
        }
        else
        {
            if (RaceSkills(raceId, edition).Count > 0)
                parts.Add($"{string.Join(" y ", RaceSkills(raceId, edition).Select(s => Srd5e.SkillById(s)!.Name))} de tu raza (ya marcada)");
            if (raceId == "half-elf")
                parts.Add("2 a elección de tu raza");
        }
        return parts.Count == 0 ? "" : ", más " + string.Join(" y ", parts);
    }

    /// <summary>
    /// How many skills a class has expertise in at a level (double proficiency): the rogue's from level 1, the bard's from 3 (2014)
    /// or 2 (2024), the 2024 ranger's (Deft Explorer, then Expertise at 9) and the 2024 wizard's Scholar.
    /// </summary>
    public static int ExpertiseCount(string? classId, int level, RulesEdition edition) => (classId, edition) switch
    {
        ("rogue", _) => level >= 6 ? 4 : 2,
        ("bard", RulesEdition.Revised2024) => level >= 9 ? 4 : level >= 2 ? 2 : 0,
        ("bard", _) => level >= 10 ? 4 : level >= 3 ? 2 : 0,
        ("ranger", RulesEdition.Revised2024) => level >= 9 ? 3 : level >= 2 ? 1 : 0,
        ("wizard", RulesEdition.Revised2024) => level >= 2 ? 1 : 0,
        _ => 0,
    };

    /// <summary>The skills expertise may go to, of those the character is proficient in: any, or the 2024 wizard's scholarly ones.</summary>
    public static bool ExpertiseAllowed(string? classId, string skillId, RulesEdition edition) =>
        !(classId == "wizard" && edition == RulesEdition.Revised2024) || ScholarSkills.Contains(skillId);

    private static readonly string[] ScholarSkills = ["arcana", "history", "investigation", "medicine", "nature", "religion"];

    /// <summary>Picks expertise the way a player usually would: the class's favorite skills first, then the highest modifiers.</summary>
    public static IReadOnlyList<string> SuggestExpertise(Character c, int count, RulesEdition edition)
    {
        string[] favorites = c.Class switch
        {
            "rogue" => ["stealth", "sleight-of-hand", "perception", "acrobatics"],
            "bard" => ["performance", "persuasion", "deception", "insight"],
            "ranger" => ["perception", "stealth", "survival"],
            "wizard" => ["arcana", "history"],
            _ => [],
        };
        return c.SkillProficiencies.Where(s => ExpertiseAllowed(c.Class, s, edition))
            .OrderBy(s => Array.IndexOf(favorites, s) is var i and >= 0 ? i : 99)
            .ThenByDescending(s => c.Abilities.ModifierOf(Srd5e.SkillById(s)?.Ability ?? Ability.Strength))
            .Take(count).ToList();
    }

    /// <summary>
    /// Completes a skill list (from Claude, or an old one): the race's and background's own skills first, then the picks in order,
    /// up to the expected count, and when picks are missing (or doubled with a granted one), the class's options by what the
    /// class leans on.
    /// </summary>
    public static IReadOnlyList<string> CompleteSkills(IEnumerable<string> picks, string raceId, string? background, string classId, RulesEdition edition)
    {
        var expected = ExpectedSkills(raceId, background, classId, edition);
        var skills = GrantedSkills(raceId, background, edition).ToList();
        foreach (var pick in picks.Where(p => Srd5e.SkillById(p) is not null))
        {
            if (skills.Count >= expected)
                break;
            if (!skills.Contains(pick))
                skills.Add(pick);
        }
        var priority = ClassProgression.AbilityPriority(classId).ToList();
        var options = (Srd5e.ClassById(classId, edition)?.SkillOptions ?? [])
            .OrderBy(s => priority.IndexOf(Srd5e.SkillById(s)!.Ability) is var i and >= 0 ? i : 9).ToList();
        foreach (var option in options)
        {
            if (skills.Count >= expected)
                break;
            if (!skills.Contains(option))
                skills.Add(option);
        }
        return skills;
    }

    // ---- Armor, weapons, tools and languages ----

    private static string Armor(string classId, RulesEdition edition, string? subclass) => (classId, edition) switch
    {
        ("fighter" or "paladin", _) => "todas y escudos",
        ("barbarian" or "ranger", _) => "ligeras, medias y escudos",
        ("cleric", RulesEdition.Classic2014) when ClassProgression.IsSrdSubclass("cleric", subclass, edition)
            => "todas (dominio de la vida) y escudos",
        ("cleric", _) => "ligeras, medias y escudos",
        ("druid", RulesEdition.Revised2024) => "ligeras y escudos",
        ("druid", _) => "ligeras, medias y escudos (nunca de metal)",
        ("bard" or "rogue" or "warlock", _) => "ligeras",
        _ => "ninguna",
    };

    private static string Weapons2014(string classId) => classId switch
    {
        "barbarian" or "fighter" or "paladin" or "ranger" => "sencillas y marciales",
        "bard" or "rogue" => "sencillas, ballestas de mano, espadas largas, estoques y espadas cortas",
        "cleric" or "warlock" => "sencillas",
        "druid" => "clavas, dagas, dardos, jabalinas, mazas, bastones, cimitarras, hoces, hondas y lanzas",
        "monk" => "sencillas y espadas cortas",
        _ => "dagas, dardos, hondas, bastones y ballestas ligeras",
    };

    private static string Weapons2024(string classId) => classId switch
    {
        "barbarian" or "fighter" or "paladin" or "ranger" => "sencillas y marciales",
        "monk" => "sencillas y marciales con la propiedad ligera",
        "rogue" => "sencillas y marciales con la propiedad sutil o ligera",
        _ => "sencillas",
    };

    private static string ClassTools(string classId) => classId switch
    {
        "bard" => "tres instrumentos musicales a elección",
        "druid" => "útiles de herborista",
        "monk" => "unas herramientas de artesano o un instrumento musical",
        "rogue" => "herramientas de ladrón",
        _ => "",
    };

    private static readonly Dictionary<string, string> Tools2024 = new()
    {
        ["Acolyte"] = "útiles de caligrafía",
        ["Criminal"] = "herramientas de ladrón",
        ["Sage"] = "útiles de caligrafía",
        ["Soldier"] = "un juego de apuestas",
        ["Artisan"] = "unas herramientas de artesano",
        ["Charlatan"] = "útiles de falsificación",
        ["Entertainer"] = "un instrumento musical",
        ["Farmer"] = "herramientas de carpintero",
        ["Guard"] = "un juego de apuestas",
        ["Guide"] = "herramientas de cartógrafo",
        ["Hermit"] = "útiles de herborista",
        ["Merchant"] = "herramientas de navegante",
        ["Noble"] = "un juego de apuestas",
        ["Sailor"] = "herramientas de navegante",
        ["Scribe"] = "útiles de caligrafía",
        ["Wayfarer"] = "herramientas de ladrón",
    };

    private static readonly Dictionary<string, string[]> RaceLanguages = new()
    {
        ["dwarf"] = ["enano"],
        ["elf"] = ["élfico"],
        ["halfling"] = ["mediano"],
        ["human"] = [],
        ["dragonborn"] = ["dracónico"],
        ["gnome"] = ["gnomo"],
        ["half-elf"] = ["élfico"],
        ["half-orc"] = ["orco"],
        ["tiefling"] = ["infernal"],
    };

    private static string Join(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " y " + items[^1],
    };

    /// <summary>
    /// The sheet's proficiencies and languages from the race or species, background and class, one line each: armor, weapons,
    /// tools and languages. Choices the rules leave to the player ("un instrumento musical") stay in words.
    /// </summary>
    public static string Default(string raceId, string classId, string? background, int level = 1, string? subclass = null,
        RulesEdition edition = RulesEdition.Classic2014)
    {
        var revised = edition == RulesEdition.Revised2024;
        var weapons = revised ? Weapons2024(classId) : Weapons2014(classId);
        if (!revised && raceId == "dwarf")
            weapons += "; hachas de batalla, hachas de mano, martillos ligeros y martillos de guerra";
        if (!revised && raceId == "elf")
            weapons += "; espadas largas, espadas cortas, arcos cortos y arcos largos";

        var tools = new List<string>();
        if (ClassTools(classId) is { Length: > 0 } classTools)
            tools.Add(classTools);
        if (revised)
        {
            if (Rules2024.FindBackground(background) is { } known && Tools2024.GetValueOrDefault(known.EnglishName) is { } own)
                tools.Add(own);
        }
        else
        {
            if (raceId == "dwarf")
                tools.Add("herramientas de herrero, de cervecero o de albañil (a elección)");
            if (raceId == "gnome")
                tools.Add("herramientas de manitas");
            if (FindBackground2014(background) is { Tools.Length: > 0 } known)
                tools.Add(known.Tools);
        }

        var languages = new List<string> { "común" };
        var free = 0;
        if (revised)
            free = 2;
        else
        {
            languages.AddRange(RaceLanguages.GetValueOrDefault(raceId) ?? []);
            free += raceId is "human" or "half-elf" or "elf" ? 1 : 0;
            free += FindBackground2014(background)?.Languages ?? 0;
        }
        if (classId == "druid")
            languages.Add("druídico");
        if (classId == "rogue")
            languages.Add("jerga de ladrones");
        if (revised && classId == "rogue")
            free += 1;
        if (revised && classId == "ranger" && level >= 2)
            free += 2;
        var languageText = Join(languages) + (free > 0 ? $", más {free} a elección" : "");

        return string.Join("\n",
            $"Armaduras: {Armor(classId, edition, subclass)}.",
            $"Armas: {weapons}.",
            $"Herramientas: {(tools.Count == 0 ? "ninguna" : string.Join("; ", tools))}.",
            $"Idiomas: {languageText}.");
    }
}
