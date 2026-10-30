using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>A character one level up, as the app works it out, and what changes, for the DM to approve.</summary>
public sealed record LevelUpProposal(Character Next, IReadOnlyList<string> Changes)
{
    public string Summary => string.Join(" · ", Changes);
}

/// <summary>
/// Levelling up at a table a person runs: the next level's hit points (the class's average), features, spell slots and
/// ability score improvement, by the edition's SRD. New spells and other choices are left to the player and the DM.
/// </summary>
public static class LevelUp
{
    /// <summary>Whether the character has the experience for the next level.</summary>
    public static bool HasExperience(Character c) => c.Level < 20 && c.Experience >= Srd5e.ExperienceAtLevel(c.Level + 1);

    /// <summary>The character at the next level; null at level 20.</summary>
    public static LevelUpProposal? Propose(Character c, RulesEdition edition)
    {
        if (c.Level >= 20)
            return null;
        var level = c.Level + 1;
        var changes = new List<string> { $"nivel {c.Level} → {level}" };

        var abilities = c.Abilities;
        var improvements = ClassProgression.AbilityScoreImprovements(c.Class, level, edition) - ClassProgression.AbilityScoreImprovements(c.Class, c.Level, edition);
        if (improvements > 0)
        {
            // The improvement goes where the class needs it most, never past 20.
            var bonus = ClassProgression.DistributeImprovements(abilities, ClassProgression.AbilityPriority(c.Class), 2 * improvements);
            foreach (var ability in Enum.GetValues<Ability>())
                abilities = abilities.With(ability, abilities[ability] + bonus[ability]);
            var raised = Enum.GetValues<Ability>().Where(a => abilities[a] != c.Abilities[a]).Select(a => $"{Srd5e.AbilityName(a)} {c.Abilities[a]} → {abilities[a]}");
            changes.Add("mejora de característica: " + string.Join(", ", raised) + " (se puede cambiar por otra con el DM)");
        }

        // The class's average per level, with the new Constitution if it went up (which raises every earlier level too).
        string? subclass = c.Subclass.Length > 0 ? c.Subclass : null;
        var before = Srd5e.SuggestedHitPoints(c.Class, c.Level, c.Abilities.Constitution, subclass, edition, c.Race, c.Background);
        var after = Srd5e.SuggestedHitPoints(c.Class, level, abilities.Constitution, subclass, edition, c.Race, c.Background);
        var gain = Math.Max(1, after - before);
        changes.Add($"PV máximos {c.MaxHitPoints} → {c.MaxHitPoints + gain}");

        var oldFeatures = Srd5e.DefaultFeatures(c.Race, c.Class, c.Level, subclass, edition, c.Background);
        var newFeatures = Srd5e.DefaultFeatures(c.Race, c.Class, level, subclass, edition, c.Background);
        var added = Lines(newFeatures).Except(Lines(oldFeatures)).ToList();
        // A sheet with the app's own features gets the new list; one the player wrote keeps their text plus the new lines.
        var features = Lines(c.Features).SequenceEqual(Lines(oldFeatures)) || string.IsNullOrWhiteSpace(c.Features)
            ? newFeatures
            : string.Join("\n", Lines(c.Features).Concat(added.Where(a => !Lines(c.Features).Contains(a))));
        changes.AddRange(added.Select(a => "nuevo: " + (a.Length > 90 ? a[..90] + "…" : a)));
        if (SrdSpells.MaxSpellLevel(c.Class, level, edition) > 0)
            changes.Add("conjuros nuevos: elegilos con el DM");

        var next = c with
        {
            Level = level,
            Abilities = abilities,
            MaxHitPoints = c.MaxHitPoints + gain,
            CurrentHitPoints = c.CurrentHitPoints is { } hp ? hp + gain : null,
            Features = features,
            Experience = Math.Max(c.Experience, Srd5e.ExperienceAtLevel(level)),
        };
        return new LevelUpProposal(next, changes);
    }

    private static List<string> Lines(string text) => text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
}
