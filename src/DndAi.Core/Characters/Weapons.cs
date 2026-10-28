using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Dice;

namespace DndAi.Core.Characters;

[Flags]
public enum WeaponProperty
{
    None = 0,
    Finesse = 1,
    Light = 2,
    TwoHanded = 4,
    Thrown = 8,
    Ranged = 16,
    Versatile = 32,
}

/// <summary>A row of the attacks table on the sheet: "Espada larga +5, 1d8+3 cortante".</summary>
public sealed record Attack(string Name, int AttackBonus, DiceExpression Damage, string DamageType, string Notes);

/// <summary>The SRD weapons, so the sheet can turn the equipment text into attacks.</summary>
public static class Weapons
{
    public sealed record WeaponInfo(string Id, string Name, bool Martial, int DiceCount, int DieSides, string DamageType,
        WeaponProperty Properties, string? Range = null, string? VersatileDamage = null, string[]? Aliases = null);

    public static readonly IReadOnlyList<WeaponInfo> All =
    [
        // Simple melee
        new("club", "Garrote", false, 1, 4, "contundente", WeaponProperty.Light, Aliases: ["club"]),
        new("dagger", "Daga", false, 1, 4, "perforante", WeaponProperty.Finesse | WeaponProperty.Light | WeaponProperty.Thrown, "20/60", Aliases: ["puñal", "dagger"]),
        new("greatclub", "Gran clava", false, 1, 8, "contundente", WeaponProperty.TwoHanded, Aliases: ["greatclub"]),
        new("handaxe", "Hacha de mano", false, 1, 6, "cortante", WeaponProperty.Light | WeaponProperty.Thrown, "20/60", Aliases: ["handaxe"]),
        new("javelin", "Jabalina", false, 1, 6, "perforante", WeaponProperty.Thrown, "30/120", Aliases: ["javelin"]),
        new("light-hammer", "Martillo ligero", false, 1, 4, "contundente", WeaponProperty.Light | WeaponProperty.Thrown, "20/60", Aliases: ["light hammer"]),
        new("mace", "Maza", false, 1, 6, "contundente", WeaponProperty.None, Aliases: ["mace"]),
        new("quarterstaff", "Bastón", false, 1, 6, "contundente", WeaponProperty.Versatile, VersatileDamage: "1d8", Aliases: ["baston de combate", "quarterstaff"]),
        new("sickle", "Hoz", false, 1, 4, "cortante", WeaponProperty.Light, Aliases: ["sickle"]),
        new("spear", "Lanza", false, 1, 6, "perforante", WeaponProperty.Thrown | WeaponProperty.Versatile, "20/60", "1d8", ["spear"]),
        // Simple ranged
        new("light-crossbow", "Ballesta ligera", false, 1, 8, "perforante", WeaponProperty.Ranged | WeaponProperty.TwoHanded, "80/320", Aliases: ["light crossbow"]),
        new("dart", "Dardo", false, 1, 4, "perforante", WeaponProperty.Finesse | WeaponProperty.Thrown, "20/60", Aliases: ["dart"]),
        new("shortbow", "Arco corto", false, 1, 6, "perforante", WeaponProperty.Ranged | WeaponProperty.TwoHanded, "80/320", Aliases: ["shortbow"]),
        new("sling", "Honda", false, 1, 4, "contundente", WeaponProperty.Ranged, "30/120", Aliases: ["sling"]),
        // Martial melee
        new("battleaxe", "Hacha de batalla", true, 1, 8, "cortante", WeaponProperty.Versatile, VersatileDamage: "1d10", Aliases: ["hacha de guerra", "battleaxe"]),
        new("flail", "Mangual", true, 1, 8, "contundente", WeaponProperty.None, Aliases: ["flail"]),
        new("glaive", "Guja", true, 1, 10, "cortante", WeaponProperty.TwoHanded, Aliases: ["glaive"]),
        new("greataxe", "Gran hacha", true, 1, 12, "cortante", WeaponProperty.TwoHanded, Aliases: ["hacha a dos manos", "greataxe"]),
        new("greatsword", "Mandoble", true, 2, 6, "cortante", WeaponProperty.TwoHanded, Aliases: ["espadon", "gran espada", "greatsword"]),
        new("halberd", "Alabarda", true, 1, 10, "cortante", WeaponProperty.TwoHanded, Aliases: ["halberd"]),
        new("lance", "Lanza de caballería", true, 1, 12, "perforante", WeaponProperty.None, Aliases: ["lance"]),
        new("longsword", "Espada larga", true, 1, 8, "cortante", WeaponProperty.Versatile, VersatileDamage: "1d10", Aliases: ["longsword"]),
        new("maul", "Mazo", true, 2, 6, "contundente", WeaponProperty.TwoHanded, Aliases: ["maul"]),
        new("morningstar", "Lucero del alba", true, 1, 8, "perforante", WeaponProperty.None, Aliases: ["morningstar"]),
        new("pike", "Pica", true, 1, 10, "perforante", WeaponProperty.TwoHanded, Aliases: ["pike"]),
        new("rapier", "Estoque", true, 1, 8, "perforante", WeaponProperty.Finesse, Aliases: ["rapier"]),
        new("scimitar", "Cimitarra", true, 1, 6, "cortante", WeaponProperty.Finesse | WeaponProperty.Light, Aliases: ["scimitar"]),
        new("shortsword", "Espada corta", true, 1, 6, "perforante", WeaponProperty.Finesse | WeaponProperty.Light, Aliases: ["shortsword", "short sword"]),
        new("trident", "Tridente", true, 1, 6, "perforante", WeaponProperty.Thrown | WeaponProperty.Versatile, "20/60", "1d8", ["trident"]),
        new("war-pick", "Pico de guerra", true, 1, 8, "perforante", WeaponProperty.None, Aliases: ["war pick"]),
        new("warhammer", "Martillo de guerra", true, 1, 8, "contundente", WeaponProperty.Versatile, VersatileDamage: "1d10", Aliases: ["warhammer"]),
        new("whip", "Látigo", true, 1, 4, "cortante", WeaponProperty.Finesse, Aliases: ["whip"]),
        // Martial ranged
        new("hand-crossbow", "Ballesta de mano", true, 1, 6, "perforante", WeaponProperty.Ranged | WeaponProperty.Light, "30/120", Aliases: ["hand crossbow"]),
        new("heavy-crossbow", "Ballesta pesada", true, 1, 10, "perforante", WeaponProperty.Ranged | WeaponProperty.TwoHanded, "100/400", Aliases: ["heavy crossbow"]),
        new("longbow", "Arco largo", true, 1, 8, "perforante", WeaponProperty.Ranged | WeaponProperty.TwoHanded, "150/600", Aliases: ["longbow"]),
    ];

    private static readonly string[] AllSimple = All.Where(w => !w.Martial).Select(w => w.Id).ToArray();
    private static readonly string[] AllMartial = All.Where(w => w.Martial).Select(w => w.Id).ToArray();

    /// <summary>The weapons each class is trained with at level 1.</summary>
    private static readonly Dictionary<string, string[]> ClassTraining = new()
    {
        ["barbarian"] = [.. AllSimple, .. AllMartial],
        ["fighter"] = [.. AllSimple, .. AllMartial],
        ["paladin"] = [.. AllSimple, .. AllMartial],
        ["ranger"] = [.. AllSimple, .. AllMartial],
        ["bard"] = [.. AllSimple, "hand-crossbow", "longsword", "rapier", "shortsword"],
        ["rogue"] = [.. AllSimple, "hand-crossbow", "longsword", "rapier", "shortsword"],
        ["monk"] = [.. AllSimple, "shortsword"],
        ["cleric"] = AllSimple,
        ["warlock"] = AllSimple,
        ["druid"] = ["club", "dagger", "dart", "javelin", "mace", "quarterstaff", "scimitar", "sickle", "sling", "spear"],
        ["sorcerer"] = ["dagger", "dart", "sling", "quarterstaff", "light-crossbow"],
        ["wizard"] = ["dagger", "dart", "sling", "quarterstaff", "light-crossbow"],
    };

    private static readonly Dictionary<string, string[]> RaceTraining = new()
    {
        ["dwarf"] = ["battleaxe", "handaxe", "light-hammer", "warhammer"],
        ["elf"] = ["longsword", "shortsword", "shortbow", "longbow"],
    };

    /// <summary>Whether the class alone (without racial training) is trained with the weapon.</summary>
    public static bool IsClassTrained(string classId, WeaponInfo weapon) => (ClassTraining.GetValueOrDefault(classId) ?? []).Contains(weapon.Id);

    public static bool IsTrained(Character character, WeaponInfo weapon) =>
        (ClassTraining.GetValueOrDefault(character.Class) ?? []).Contains(weapon.Id)
        || (RaceTraining.GetValueOrDefault(character.Race) ?? []).Contains(weapon.Id);

    /// <summary>Every name a weapon goes by, longest first so "gran hacha" wins over "hacha".</summary>
    private static readonly (WeaponInfo Weapon, Regex Pattern)[] Patterns = All
        .SelectMany(w => new[] { w.Name }.Concat(w.Aliases ?? []).Select(name => (Weapon: w, Name: Normalize(name))))
        .OrderByDescending(x => x.Name.Length)
        .Select(x => (x.Weapon, new Regex(@"\b" + string.Join(@"\s+", x.Name.Split(' ').Select(word => Regex.Escape(word) + "(?:e?s)?")) + @"\b", RegexOptions.CultureInvariant)))
        .ToArray();

    /// <summary>The weapons named in free text, such as "espada larga, 2 hachas de mano y una ballesta ligera", in the order written.</summary>
    public static IReadOnlyList<WeaponInfo> FindIn(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];
        var normalized = new StringBuilder(Normalize(text));
        var found = new List<(int Index, WeaponInfo Weapon)>();
        foreach (var (weapon, pattern) in Patterns)
        {
            foreach (Match match in pattern.Matches(normalized.ToString()))
            {
                if (found.All(f => f.Weapon != weapon))
                    found.Add((match.Index, weapon));
                // Blank the match so a shorter name ("hacha") does not match inside it again.
                for (var i = match.Index; i < match.Index + match.Length; i++)
                    normalized[i] = '_';
            }
        }
        return found.OrderBy(f => f.Index).Select(f => f.Weapon).ToList();
    }

    /// <summary>The attack rows for a character's weapons: finesse uses the better of FUE and DES, ranged weapons use DES.</summary>
    public static IReadOnlyList<Attack> AttacksFor(Character character)
    {
        var attacks = new List<Attack>();
        foreach (var weapon in FindIn(character.Equipment))
        {
            var str = character.Abilities.ModifierOf(Ability.Strength);
            var dex = character.Abilities.ModifierOf(Ability.Dexterity);
            var mod = weapon.Properties.HasFlag(WeaponProperty.Ranged) ? dex
                : weapon.Properties.HasFlag(WeaponProperty.Finesse) ? Math.Max(str, dex)
                : str;
            var trained = IsTrained(character, weapon);
            var bonus = mod + (trained ? character.ProficiencyBonus : 0);
            attacks.Add(new Attack(weapon.Name, bonus, new DiceExpression(weapon.DiceCount, weapon.DieSides, mod), weapon.DamageType, Notes(weapon, trained)));
        }
        return attacks;
    }

    private static string Notes(WeaponInfo weapon, bool trained)
    {
        var notes = new List<string>();
        if (weapon.Properties.HasFlag(WeaponProperty.Ranged))
            notes.Add($"Distancia {weapon.Range}");
        if (weapon.Properties.HasFlag(WeaponProperty.Thrown))
            notes.Add($"Arrojadiza {weapon.Range}");
        if (weapon.Properties.HasFlag(WeaponProperty.Finesse))
            notes.Add("Sutil");
        if (weapon.Properties.HasFlag(WeaponProperty.Light))
            notes.Add("Ligera");
        if (weapon.Properties.HasFlag(WeaponProperty.TwoHanded))
            notes.Add("A dos manos");
        if (weapon.VersatileDamage is not null)
            notes.Add($"Versátil {weapon.VersatileDamage}");
        if (!trained)
            notes.Add("sin competencia");
        return string.Join(", ", notes);
    }

    /// <summary>Lower case without accents, so "Látigo" and "latigos" match.</summary>
    internal static string Normalize(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
