using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>A character one level up, as the app works it out, and what changes, for the DM to approve.</summary>
public sealed record LevelUpProposal(Character Next, IReadOnlyList<string> Changes)
{
    public string Summary => string.Join(" · ", Changes);
}

public enum HitPointMethod
{
    /// <summary>The class's average (half the hit die plus one).</summary>
    Average,

    /// <summary>The hit die rolled on the DM's app when the DM approves.</summary>
    Roll,
}

public enum ImprovementKind
{
    /// <summary>+2 to one ability.</summary>
    PlusTwo,

    /// <summary>+1 to two different abilities.</summary>
    PlusOneOne,

    /// <summary>A feat instead, by name: the DM applies it.</summary>
    Feat,
}

/// <summary>
/// What the player (or the DM) picks when a character goes up a level: how the hit points go up, the ability score improvement
/// or a feat when the level grants one, the subclass when the level reaches it, and the new cantrips and spells. Spells are
/// stored by their SRD English name, as on the sheet.
/// </summary>
public sealed record LevelUpChoice
{
    public HitPointMethod HitPoints { get; init; } = HitPointMethod.Average;
    public ImprovementKind Improvement { get; init; } = ImprovementKind.PlusTwo;
    public Ability? First { get; init; }
    public Ability? Second { get; init; }
    public string Feat { get; init; } = "";
    public string Subclass { get; init; } = "";
    public IReadOnlyList<string> NewCantrips { get; init; } = [];
    public IReadOnlyList<string> NewSpells { get; init; } = [];

    /// <summary>A known spell swapped out (classes that know their spells may change one per level), and what replaces it.</summary>
    public string ReplacedSpell { get; init; } = "";
    public string ReplacementSpell { get; init; } = "";

    /// <summary>Skill ids that gain expertise at this level (the rogue's at 6, the bard's at 10 or 9...).</summary>
    public IReadOnlyList<string> Expertise { get; init; } = [];

    public const int MaxTextLength = 80;
    public const int MaxSpells = 12;

    /// <summary>Every text the player typed, for the input guard.</summary>
    public IEnumerable<string> Texts => new[] { Feat, Subclass, ReplacedSpell, ReplacementSpell }.Concat(NewCantrips).Concat(NewSpells).Concat(Expertise ?? []);
}

/// <summary>What the next level offers a character: what is fixed by the rules and what is the player's to pick.</summary>
public sealed record LevelUpPlan(
    Character Character,
    RulesEdition Edition,
    int Level,
    int HitDie,
    bool ImprovementDue,
    bool SubclassDue,
    ClassProgression.SubclassInfo? SrdSubclass,
    IReadOnlyList<ClassProgression.SubclassInfo> HandbookSubclasses,
    int NewCantrips,
    int MaxSpellLevel,
    bool CanReplaceSpell,
    int NewExpertise = 0)
{
    /// <summary>The proficient skills without expertise yet that this level's expertise can go to.</summary>
    public IReadOnlyList<string> ExpertiseOptions => Character.SkillProficiencies
        .Where(s => !Character.Expertise.Contains(s) && ProficiencyRules.ExpertiseAllowed(Character.Class, s, Edition) && Srd5e.SkillById(s) is not null)
        .ToList();

    /// <summary>The average hit points the level adds before the Constitution modifier.</summary>
    public int AverageDie => HitDie / 2 + 1;

    /// <summary>How many new spells of 1st level or more, which can depend on the improvement (prepared spells follow the ability).</summary>
    public int NewSpells(AbilityScores abilities) => Math.Max(0,
        SrdSpells.SpellsToPick(Character.Class, Level, abilities, Edition) - SrdSpells.SpellsToPick(Character.Class, Character.Level, Character.Abilities, Edition));

    /// <summary>The cantrips the character can still learn.</summary>
    public IReadOnlyList<SrdSpells.SpellInfo> CantripOptions => SrdSpells.ForClass(Character.Class, 0, Edition).Where(s => !Knows(s)).ToList();

    /// <summary>The spells of 1st level up to the highest the new level casts, not known yet, lowest level first.</summary>
    public IReadOnlyList<SrdSpells.SpellInfo> SpellOptions => Enumerable.Range(1, MaxSpellLevel)
        .SelectMany(l => SrdSpells.ForClass(Character.Class, l, Edition)).Where(s => !Knows(s)).ToList();

    /// <summary>The known spells of 1st level or more, which a swap can take out.</summary>
    public IReadOnlyList<string> KnownSpells => Character.Spells.Where(n => SrdSpells.Find(n, Edition) is { Level: > 0 }).ToList();

    private bool Knows(SrdSpells.SpellInfo spell) =>
        Character.Spells.Any(n => string.Equals(SrdSpells.Find(n, Edition)?.Name ?? n, spell.Name, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Levelling up at a table a person runs: the next level's hit points (the class's average, or a roll), features, spell slots,
/// ability score improvement or feat, subclass, and new cantrips and spells, by the edition's SRD. The player picks with a
/// <see cref="LevelUpChoice"/>, the DM reviews it and approves it.
/// </summary>
public static class LevelUp
{
    /// <summary>Whether the character has the experience for the next level.</summary>
    public static bool HasExperience(Character c) => c.Level < 20 && c.Experience >= Srd5e.ExperienceAtLevel(c.Level + 1);

    /// <summary>What the next level offers; null at level 20.</summary>
    public static LevelUpPlan? Plan(Character c, RulesEdition edition)
    {
        if (c.Level >= 20)
            return null;
        var level = c.Level + 1;
        var srd = ClassProgression.SrdSubclass(c.Class, edition);
        var maxSpell = SrdSpells.MaxSpellLevel(c.Class, level, edition);
        // Classes that know their spells may swap one each level (in 2024 they prepare, and swap the same way).
        var swaps = c.Class is "bard" or "ranger" or "sorcerer" or "warlock" && maxSpell > 0;
        return new LevelUpPlan(c, edition, level,
            Srd5e.ClassById(c.Class)?.HitDie ?? 8,
            ClassProgression.AbilityScoreImprovements(c.Class, level, edition) > ClassProgression.AbilityScoreImprovements(c.Class, c.Level, edition),
            srd is not null && c.Level < srd.Level && level >= srd.Level,
            srd,
            ClassProgression.HandbookSubclassOptions(c.Class, edition),
            Math.Max(0, SrdSpells.Cantrips(c.Class, level) - SrdSpells.Cantrips(c.Class, c.Level)),
            maxSpell,
            swaps,
            Math.Max(0, ProficiencyRules.ExpertiseCount(c.Class, level, edition) - ProficiencyRules.ExpertiseCount(c.Class, c.Level, edition)));
    }

    /// <summary>
    /// The choice the app suggests: the average, the improvement where the class needs it most (+2, or +1 and +1 when the best
    /// ability is at 19), the SRD subclass and no spells (those are the player's).
    /// </summary>
    public static LevelUpChoice DefaultChoice(LevelUpPlan plan)
    {
        var scores = plan.Character.Abilities;
        var open = ClassProgression.AbilityPriority(plan.Character.Class).Where(a => scores[a] < 20).ToList();
        var first = open.FirstOrDefault();
        var plusTwo = open.Count > 0 && scores[first] <= 18;
        return new LevelUpChoice
        {
            Improvement = plusTwo || open.Count < 2 ? ImprovementKind.PlusTwo : ImprovementKind.PlusOneOne,
            First = open.Count > 0 ? first : null,
            Second = !plusTwo && open.Count > 1 ? open[1] : null,
            Subclass = plan.SubclassDue ? plan.SrdSubclass?.Name ?? "" : "",
            Expertise = plan.NewExpertise > 0
                ? ProficiencyRules.SuggestExpertise(plan.Character with { SkillProficiencies = plan.ExpertiseOptions }, plan.NewExpertise, plan.Edition)
                : [],
        };
    }

    /// <summary>The scores after the choice's improvement (none when the level grants none, or the player took a feat).</summary>
    public static AbilityScores Abilities(LevelUpPlan plan, LevelUpChoice choice)
    {
        var scores = plan.Character.Abilities;
        if (!plan.ImprovementDue || choice.Improvement == ImprovementKind.Feat)
            return scores;
        void Raise(Ability? ability, int by)
        {
            if (ability is { } a)
                scores = scores.With(a, Math.Min(20, scores[a] + by));
        }
        if (choice.Improvement == ImprovementKind.PlusTwo)
            Raise(choice.First, 2);
        else
        {
            Raise(choice.First, 1);
            if (choice.Second != choice.First)
                Raise(choice.Second, 1);
        }
        return scores;
    }

    /// <summary>What is wrong with a choice, in words for the player, or null when it can be applied.</summary>
    public static string? Check(LevelUpPlan plan, LevelUpChoice choice)
    {
        if (choice.Texts.Any(t => t.Length > LevelUpChoice.MaxTextLength))
            return "Hay un nombre demasiado largo.";
        if (plan.ImprovementDue)
        {
            switch (choice.Improvement)
            {
                case ImprovementKind.Feat when choice.Feat.Trim().Length == 0:
                    return "Escribí qué dote tomás.";
                case ImprovementKind.PlusTwo when choice.First is null:
                    return "Elegí qué característica sube 2.";
                case ImprovementKind.PlusOneOne when choice.First is null || choice.Second is null || choice.First == choice.Second:
                    return "Elegí dos características distintas para el +1.";
            }
            var raised = choice.Improvement switch
            {
                ImprovementKind.PlusTwo => new[] { choice.First },
                ImprovementKind.PlusOneOne => [choice.First, choice.Second],
                _ => [],
            };
            if (raised.Any(a => a is { } x && plan.Character.Abilities[x] >= 20))
                return "Una característica ya está en 20, que es el máximo.";
        }
        if (plan.SubclassDue && choice.Subclass.Trim().Length == 0)
            return "Elegí tu subclase.";
        var expertise = choice.Expertise ?? [];
        if (expertise.Count > plan.NewExpertise)
            return $"Este nivel da pericia en {plan.NewExpertise} habilidad(es).";
        if (expertise.Distinct().Count() != expertise.Count || expertise.Any(s => !plan.ExpertiseOptions.Contains(s)))
            return "La pericia va en habilidades en las que ya sos competente y que todavía no la tienen.";
        if (choice.NewCantrips.Count > plan.NewCantrips)
            return $"Este nivel da {plan.NewCantrips} truco(s) nuevo(s).";
        var cantrips = plan.CantripOptions.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (choice.NewCantrips.Any(n => !cantrips.Contains(SrdSpells.Find(n, plan.Edition)?.Name ?? n)) || HasRepeats(choice.NewCantrips, plan.Edition))
            return "Hay un truco que no es de tu lista o que ya sabés.";
        var allowed = plan.NewSpells(Abilities(plan, choice));
        if (choice.NewSpells.Count > allowed)
            return $"Este nivel da {allowed} conjuro(s) nuevo(s).";
        var spells = plan.SpellOptions.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (choice.NewSpells.Any(n => !spells.Contains(SrdSpells.Find(n, plan.Edition)?.Name ?? n)) || HasRepeats(choice.NewSpells, plan.Edition))
            return "Hay un conjuro que no es de tu lista, que ya sabés o que todavía no podés lanzar.";
        var replacing = choice.ReplacedSpell.Trim().Length > 0 || choice.ReplacementSpell.Trim().Length > 0;
        if (replacing)
        {
            if (!plan.CanReplaceSpell)
                return "Tu clase no cambia conjuros al subir de nivel: los prepara.";
            if (!plan.KnownSpells.Any(n => Same(n, choice.ReplacedSpell, plan.Edition)))
                return "Elegí qué conjuro que sabés cambiás.";
            if (!spells.Contains(SrdSpells.Find(choice.ReplacementSpell, plan.Edition)?.Name ?? choice.ReplacementSpell)
                || choice.NewSpells.Any(n => Same(n, choice.ReplacementSpell, plan.Edition)))
                return "Elegí por qué conjuro de tu lista lo cambiás.";
        }
        return null;
    }

    private static bool Same(string a, string b, RulesEdition edition) =>
        string.Equals(SrdSpells.Find(a, edition)?.Name ?? a.Trim(), SrdSpells.Find(b, edition)?.Name ?? b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool HasRepeats(IReadOnlyList<string> names, RulesEdition edition) =>
        names.Select(n => SrdSpells.Find(n, edition)?.Name ?? n.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count;

    /// <summary>The character at the next level with the app's own choice; null at level 20.</summary>
    public static LevelUpProposal? Propose(Character c, RulesEdition edition) =>
        Plan(c, edition) is { } plan ? Apply(plan, DefaultChoice(plan)) : null;

    /// <summary>
    /// The character at the next level with the choice. <paramref name="rolled"/> is the hit die's roll when the choice is to
    /// roll; until it is rolled the preview counts the average and says so.
    /// </summary>
    public static LevelUpProposal Apply(LevelUpPlan plan, LevelUpChoice choice, int? rolled = null)
    {
        var c = plan.Character;
        var edition = plan.Edition;
        var level = plan.Level;
        var changes = new List<string> { $"Nivel {c.Level} → {level}" };

        var abilities = Abilities(plan, choice);
        if (plan.ImprovementDue)
        {
            if (choice.Improvement == ImprovementKind.Feat)
                changes.Add($"Dote: {choice.Feat.Trim()} (la aplica el DM)");
            else if (Enum.GetValues<Ability>().Where(a => abilities[a] != c.Abilities[a]).ToList() is { Count: > 0 } raised)
                changes.Add("Mejora de característica: " + string.Join(", ", raised.Select(a => $"{Srd5e.AbilityName(a)} {c.Abilities[a]} → {abilities[a]}")));
        }

        var subclass = plan.SubclassDue ? ClassProgression.SubclassName(c.Class, choice.Subclass, edition) : c.Subclass;
        if (plan.SubclassDue)
            changes.Add($"Subclase: {subclass}" + (ClassProgression.IsSrdSubclass(c.Class, subclass, edition) ? "" : " (sus rasgos los aplica el DM)"));
        string? oldSub = c.Subclass.Length > 0 ? c.Subclass : null;
        string? newSub = subclass.Length > 0 ? subclass : null;

        // The class's figures per level, with the new Constitution if it went up (which raises every earlier level too).
        var before = Srd5e.SuggestedHitPoints(c.Class, c.Level, c.Abilities.Constitution, oldSub, edition, c.Race, c.Background);
        var after = Srd5e.SuggestedHitPoints(c.Class, level, abilities.Constitution, newSub, edition, c.Race, c.Background);
        var averageGain = after - before;
        var con = abilities.ModifierOf(Ability.Constitution);
        var gain = choice.HitPoints == HitPointMethod.Roll && rolled is { } roll
            ? averageGain - Math.Max(1, plan.AverageDie + con) + Math.Max(1, roll + con)
            : averageGain;
        gain = Math.Max(1, gain);
        var how = choice.HitPoints == HitPointMethod.Average ? $"promedio d{plan.HitDie}"
            : rolled is { } r ? $"tirada d{plan.HitDie}: {r}"
            : $"d{plan.HitDie} a tirar cuando el DM apruebe; con el promedio sería";
        changes.Add($"PV máximos {c.MaxHitPoints} → {c.MaxHitPoints + gain} ({how} +{gain})");

        var oldFeatures = Srd5e.DefaultFeatures(c.Race, c.Class, c.Level, oldSub, edition, c.Background);
        var newFeatures = Srd5e.DefaultFeatures(c.Race, c.Class, level, newSub, edition, c.Background);
        var added = Lines(newFeatures).Except(Lines(oldFeatures)).ToList();
        if (plan.ImprovementDue && choice.Improvement == ImprovementKind.Feat)
            added.Add($"Dote: {choice.Feat.Trim()}");
        if (plan.SubclassDue && !ClassProgression.IsSrdSubclass(c.Class, subclass, edition))
            added.Add($"Subclase {subclass}: rasgos según el manual (los aplica el DM).");
        // A sheet with the app's own features gets the new list; one the player wrote keeps their text plus the new lines.
        var own = Lines(c.Features);
        var features = own.SequenceEqual(Lines(oldFeatures)) || own.Count == 0
            ? string.Join("\n", Lines(newFeatures).Concat(added.Where(a => !Lines(newFeatures).Contains(a))))
            : string.Join("\n", own.Concat(added.Where(a => !own.Contains(a))));
        // The improvements' count line is said above, with what was picked.
        changes.AddRange(added.Where(a => !a.StartsWith("Mejoras de característica", StringComparison.Ordinal))
            .Select(a => "Nuevo: " + (a.Length > 120 ? a[..120] + "…" : a)));

        var spells = c.Spells.ToList();
        string Stored(string name) => SrdSpells.Find(name, edition)?.Name ?? name.Trim();
        if (choice.ReplacedSpell.Trim().Length > 0 && choice.ReplacementSpell.Trim().Length > 0)
        {
            spells.RemoveAll(n => Same(n, choice.ReplacedSpell, edition));
            spells.Add(Stored(choice.ReplacementSpell));
            changes.Add($"Cambia {SrdSpells.Display(choice.ReplacedSpell)} por {SrdSpells.Display(choice.ReplacementSpell)}");
        }
        if (choice.NewCantrips.Count > 0)
            changes.Add("Trucos nuevos: " + string.Join(", ", choice.NewCantrips.Select(SrdSpells.Display)));
        if (choice.NewSpells.Count > 0)
            changes.Add("Conjuros nuevos: " + string.Join(", ", choice.NewSpells.Select(SrdSpells.Display)));
        spells.AddRange(choice.NewCantrips.Concat(choice.NewSpells).Select(Stored));
        var newExpertise = (choice.Expertise ?? []).Where(plan.ExpertiseOptions.Contains).Distinct().Take(plan.NewExpertise).ToList();
        if (newExpertise.Count > 0)
            changes.Add("Pericia en: " + string.Join(", ", newExpertise.Select(s => Srd5e.SkillById(s)!.Name)));
        if (plan.NewExpertise > newExpertise.Count)
            changes.Add($"Queda por elegir: pericia en {plan.NewExpertise - newExpertise.Count} habilidad(es)");
        var missingCantrips = plan.NewCantrips - choice.NewCantrips.Count;
        var missingSpells = plan.NewSpells(abilities) - choice.NewSpells.Count;
        if (missingCantrips > 0 || missingSpells > 0)
            changes.Add($"Quedan por elegir: {Pending(missingCantrips, "truco", "trucos")}{(missingCantrips > 0 && missingSpells > 0 ? " y " : "")}{Pending(missingSpells, "conjuro", "conjuros")}");

        var next = c with
        {
            Level = level,
            Abilities = abilities,
            Subclass = subclass,
            MaxHitPoints = c.MaxHitPoints + gain,
            CurrentHitPoints = c.CurrentHitPoints is { } hp ? hp + gain : null,
            Features = features,
            Spells = spells.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            Expertise = c.Expertise.Concat(newExpertise).Distinct().ToList(),
            Experience = Math.Max(c.Experience, Srd5e.ExperienceAtLevel(level)),
        };
        return new LevelUpProposal(next, changes);
    }

    private static string Pending(int count, string one, string many) => count <= 0 ? "" : $"{count} {(count == 1 ? one : many)}";

    private static List<string> Lines(string text) => text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
}
