using System.Text.Json.Serialization;

namespace DndAi.Core.Characters;

public enum Ability
{
    Strength,
    Dexterity,
    Constitution,
    Intelligence,
    Wisdom,
    Charisma,
}

/// <summary>Who decides what a party member does.</summary>
public enum CharacterController
{
    /// <summary>The player at the keyboard.</summary>
    Player,

    /// <summary>The DM plays this companion.</summary>
    Claude,
}

public sealed record AbilityScores(int Strength, int Dexterity, int Constitution, int Intelligence, int Wisdom, int Charisma)
{
    public static readonly AbilityScores Average = new(10, 10, 10, 10, 10, 10);

    public int this[Ability ability] => ability switch
    {
        Ability.Strength => Strength,
        Ability.Dexterity => Dexterity,
        Ability.Constitution => Constitution,
        Ability.Intelligence => Intelligence,
        Ability.Wisdom => Wisdom,
        Ability.Charisma => Charisma,
        _ => throw new ArgumentOutOfRangeException(nameof(ability)),
    };

    public AbilityScores With(Ability ability, int score) => ability switch
    {
        Ability.Strength => this with { Strength = score },
        Ability.Dexterity => this with { Dexterity = score },
        Ability.Constitution => this with { Constitution = score },
        Ability.Intelligence => this with { Intelligence = score },
        Ability.Wisdom => this with { Wisdom = score },
        Ability.Charisma => this with { Charisma = score },
        _ => throw new ArgumentOutOfRangeException(nameof(ability)),
    };

    public static int Modifier(int score) => (int)Math.Floor((score - 10) / 2.0);

    public int ModifierOf(Ability ability) => Modifier(this[ability]);
}

/// <summary>Coins by type: copper, silver, electrum, gold and platinum pieces.</summary>
public sealed record Coins(int Copper = 0, int Silver = 0, int Electrum = 0, int Gold = 0, int Platinum = 0)
{
    public static readonly Coins None = new();
}

/// <summary>A party member's sheet, as created before the campaign starts and kept up to date at the table.</summary>
public sealed record Character
{
    public required string Name { get; init; }

    /// <summary>Race id from <see cref="Srd5e.Races"/>, such as "human".</summary>
    public required string Race { get; init; }

    /// <summary>Class id from <see cref="Srd5e.Classes"/>, such as "fighter".</summary>
    public required string Class { get; init; }

    public int Level { get; init; } = 1;

    /// <summary>The subclass once the level reaches it; empty means the SRD's (see <see cref="ClassProgression.SrdSubclass"/>).</summary>
    public string Subclass { get; init; } = "";

    public string Background { get; init; } = "";

    public AbilityScores Abilities { get; init; } = AbilityScores.Average;

    public int MaxHitPoints { get; init; } = 10;

    public int ArmorClass { get; init; } = 10;

    public int Speed { get; init; } = 30;

    /// <summary>Skill ids from <see cref="Srd5e.Skills"/>.</summary>
    public IReadOnlyList<string> SkillProficiencies { get; init; } = [];

    /// <summary>Skill ids, of the proficient ones, where the proficiency bonus counts double (the rogue's and bard's Expertise).</summary>
    public IReadOnlyList<string> Expertise { get; init; } = [];

    /// <summary>
    /// Armor, weapons, tools and languages, one line each (see <see cref="ProficiencyRules.Default"/>). Empty for older
    /// saves, whose sheet then shows what the race, background and class give.
    /// </summary>
    public string Proficiencies { get; init; } = "";

    public string Equipment { get; init; } = "";

    /// <summary>Spells known, prepared or in the spellbook, cantrips first, by their SRD English name (see <see cref="SrdSpells"/>).</summary>
    public IReadOnlyList<string> Spells { get; init; } = [];

    /// <summary>Personality and history, in the player's language.</summary>
    public string Backstory { get; init; } = "";

    public CharacterController Controller { get; init; } = CharacterController.Player;

    /// <summary>Alignment id from <see cref="Srd5e.Alignments"/>; empty when not chosen.</summary>
    public string Alignment { get; init; } = "";

    public int Experience { get; init; }

    public string PersonalityTraits { get; init; } = "";

    public string Ideals { get; init; } = "";

    public string Bonds { get; init; } = "";

    public string Flaws { get; init; } = "";

    /// <summary>Racial traits and class features, one per line.</summary>
    public string Features { get; init; } = "";

    public Coins Coins { get; init; } = Coins.None;

    /// <summary>Magic items the character carries; older saves have none.</summary>
    public IReadOnlyList<MagicItem> MagicItems { get; init; } = [];

    /// <summary>The attacks table changed or added by hand (see <see cref="AttackEdit"/>); older saves have none.</summary>
    public IReadOnlyList<AttackEdit> AttackEdits { get; init; } = [];

    // What changes at the table. Older saves have none of it, which reads as a fresh, unhurt character.

    /// <summary>Current hit points; null means at full health.</summary>
    public int? CurrentHitPoints { get; init; }

    public int TemporaryHitPoints { get; init; }

    public int HitDiceUsed { get; init; }

    public int DeathSaveSuccesses { get; init; }

    public int DeathSaveFailures { get; init; }

    public bool Inspiration { get; init; }

    /// <summary>
    /// Spell slots spent since the last rest, by spell level (the first is 1st level; a warlock's pact slots go under their
    /// level). Older saves have none: every slot is there. See <see cref="SpellSlots"/>.
    /// </summary>
    public IReadOnlyList<int> SpellSlotsUsed { get; init; } = [];

    [JsonIgnore]
    public int ProficiencyBonus => Srd5e.ProficiencyBonus(Level);

    [JsonIgnore]
    public int HitPoints => Math.Clamp(CurrentHitPoints ?? MaxHitPoints, 0, MaxHitPoints);

    [JsonIgnore]
    public int Initiative => Abilities.ModifierOf(Ability.Dexterity);

    [JsonIgnore]
    public int PassivePerception => 10 + SkillModifier(Srd5e.SkillById("perception")!);

    public IReadOnlyList<Attack> Attacks() => Weapons.AttacksFor(this);

    public int SkillModifier(Srd5e.SkillInfo skill) =>
        Abilities.ModifierOf(skill.Ability) + (SkillProficiencies.Contains(skill.Id) ? ProficiencyBonus * (Expertise.Contains(skill.Id) ? 2 : 1) : 0);

    public int SavingThrowModifier(Ability ability) =>
        Abilities.ModifierOf(ability) + (Srd5e.ClassById(Class)?.SavingThrows.Contains(ability) == true ? ProficiencyBonus : 0);

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        var label = string.IsNullOrWhiteSpace(Name) ? "El personaje" : Name.Trim();
        if (string.IsNullOrWhiteSpace(Name))
            errors.Add("El personaje necesita un nombre.");
        if (Srd5e.RaceById(Race) is null)
            errors.Add($"{label}: elegí una raza.");
        if (Srd5e.ClassById(Class) is null)
            errors.Add($"{label}: elegí una clase.");
        if (Level is < 1 or > 20)
            errors.Add($"{label}: el nivel debe estar entre 1 y 20.");
        if (Enum.GetValues<Ability>().Any(a => Abilities[a] is < 1 or > 30))
            errors.Add($"{label}: los atributos deben estar entre 1 y 30.");
        if (MaxHitPoints < 1)
            errors.Add($"{label}: los puntos de vida deben ser al menos 1.");
        if (ArmorClass is < 1 or > 30)
            errors.Add($"{label}: la clase de armadura debe estar entre 1 y 30.");
        return errors;
    }
}
