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

/// <summary>
/// A row of the attacks table changed by hand (a magic sword, a better bonus, another damage type) or added by hand. A row
/// of a weapon in the equipment keeps following the sheet in whatever it leaves null.
/// </summary>
public sealed record AttackEdit
{
    public const int MaxEdits = 20;

    /// <summary>The weapon row it changes, by the name the sheet gives it ("Espada larga"); null for a row of its own.</summary>
    public string? Of { get; init; }

    public required string Name { get; init; }

    /// <summary>Added to the attack and to the damage (a +1 weapon).</summary>
    public int MagicBonus { get; init; }

    /// <summary>The attack bonus before the magic bonus; null follows the sheet.</summary>
    public int? AttackBonus { get; init; }

    /// <summary>The damage before the magic bonus, such as "1d8+3"; null follows the sheet.</summary>
    public string? Damage { get; init; }

    public string? DamageType { get; init; }

    public string? Notes { get; init; }

    /// <summary>The weapon row is left off the sheet.</summary>
    public bool Hidden { get; init; }
}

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

    /// <summary>The attack rows the sheet shows: the weapons in the equipment, with the DM's changes, then the rows added by hand.</summary>
    public static IReadOnlyList<Attack> AttacksFor(Character character)
    {
        var edits = character.AttackEdits;
        var attacks = new List<Attack>();
        foreach (var row in WeaponAttacks(character))
        {
            var edit = edits.FirstOrDefault(e => e.Of is { } of && string.Equals(of.Trim(), row.Name, StringComparison.OrdinalIgnoreCase));
            if (edit is null)
                attacks.Add(row);
            else if (!edit.Hidden)
                attacks.Add(Apply(row, edit));
        }
        foreach (var edit in edits.Where(e => e.Of is null && !e.Hidden))
            attacks.Add(Apply(BaseFor(character, edit.Name), edit));
        return attacks;
    }

    /// <summary>The attack rows for the weapons in the equipment text: finesse uses the better of FUE and DES, ranged weapons use DES.</summary>
    public static IReadOnlyList<Attack> WeaponAttacks(Character character) =>
        FindIn(character.Equipment).Select(w => AttackWith(character, w)).ToList();

    /// <summary>What a row added by hand starts from: the SRD weapon its name says ("Daga de plata"), or a bare +0, 1d4.</summary>
    public static Attack BaseFor(Character character, string name) =>
        FindIn(name) is [var weapon] ? AttackWith(character, weapon) with { Name = name.Trim() } : new Attack(name.Trim(), 0, new DiceExpression(1, 4), "", "");

    /// <summary>The attacks table for the DM: "Espada larga +1 +6, 1d8+4 cortante (mágica +1); Daga +5, 1d4+3 perforante".</summary>
    public static string DmText(Character character) => string.Join("; ", AttacksFor(character).Select(a =>
        $"{a.Name} {(a.AttackBonus >= 0 ? "+" : "")}{a.AttackBonus}, {ViewModels.CharacterSheetViewModel.Written(a.Damage)} {a.DamageType}".TrimEnd() + (a.Notes.Length > 0 ? $" ({a.Notes})" : "")));

    private static Attack AttackWith(Character character, WeaponInfo weapon)
    {
        var str = character.Abilities.ModifierOf(Ability.Strength);
        var dex = character.Abilities.ModifierOf(Ability.Dexterity);
        var mod = weapon.Properties.HasFlag(WeaponProperty.Ranged) ? dex
            : weapon.Properties.HasFlag(WeaponProperty.Finesse) ? Math.Max(str, dex)
            : str;
        var trained = IsTrained(character, weapon);
        var bonus = mod + (trained ? character.ProficiencyBonus : 0);
        return new Attack(weapon.Name, bonus, new DiceExpression(weapon.DiceCount, weapon.DieSides, mod), weapon.DamageType, Notes(weapon, trained));
    }

    private static Attack Apply(Attack row, AttackEdit edit)
    {
        var damage = edit.Damage is { } text && DiceExpression.TryParse(text, out var parsed) ? parsed : row.Damage;
        var notes = edit.Notes ?? row.Notes;
        if (edit.MagicBonus != 0)
            notes = string.Join(", ", new[] { $"mágica {(edit.MagicBonus > 0 ? "+" : "")}{edit.MagicBonus}", notes }.Where(n => n.Trim().Length > 0));
        return new Attack(
            edit.Name.Trim().Length > 0 ? edit.Name.Trim() : row.Name,
            (edit.AttackBonus ?? row.AttackBonus) + edit.MagicBonus,
            damage with { Modifier = damage.Modifier + edit.MagicBonus },
            edit.DamageType ?? row.DamageType,
            notes);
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
