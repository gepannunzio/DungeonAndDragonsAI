using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The level up's choices: hit points, improvement or feat, subclass, cantrips and spells.</summary>
public class LevelUpTests
{
    private static Character Wizard(int level = 1) => new()
    {
        Name = "Ilse",
        Race = "human",
        Class = "wizard",
        Level = level,
        Abilities = new AbilityScores(8, 14, 13, 16, 12, 10),
        MaxHitPoints = Srd5e.SuggestedHitPoints("wizard", level, 13),
        Spells = ["Light", "Mage Hand", "Ray of Frost", "Magic Missile", "Shield", "Sleep", "Mage Armor", "Detect Magic", "Burning Hands"],
        Experience = Srd5e.ExperienceAtLevel(level + 1),
    };

    [Fact]
    public void A_wizard_picks_the_school_and_two_spells_at_level_2()
    {
        var plan = LevelUp.Plan(Wizard(), RulesEdition.Classic2014)!;
        Assert.True(plan.SubclassDue);
        Assert.False(plan.ImprovementDue);
        Assert.Equal(0, plan.NewCantrips);
        Assert.Equal(2, plan.NewSpells(plan.Character.Abilities));
        Assert.Equal(1, plan.MaxSpellLevel);
        Assert.DoesNotContain(plan.SpellOptions, s => s.Name == "Shield");

        var choice = LevelUp.DefaultChoice(plan) with { NewSpells = ["Thunderwave", "Feather Fall"] };
        Assert.Equal("Escuela de evocación", choice.Subclass);
        Assert.Null(LevelUp.Check(plan, choice));
        var next = LevelUp.Apply(plan, choice).Next;
        Assert.Equal(2, next.Level);
        Assert.Equal("Escuela de evocación", next.Subclass);
        Assert.Contains("Thunderwave", next.Spells);
        Assert.Contains("Feather Fall", next.Spells);
        Assert.Equal(Wizard().MaxHitPoints + 4 + 1, next.MaxHitPoints);

        Assert.NotNull(LevelUp.Check(plan, choice with { NewSpells = ["Thunderwave", "Feather Fall", "Fog Cloud"] }));
        Assert.NotNull(LevelUp.Check(plan, choice with { NewSpells = ["Fireball"] }));
        Assert.NotNull(LevelUp.Check(plan, choice with { NewSpells = ["Shield"] }));
        Assert.NotNull(LevelUp.Check(plan, choice with { Subclass = "" }));
    }

    [Fact]
    public void A_handbook_school_goes_by_name_and_leaves_its_features_to_the_dm()
    {
        var plan = LevelUp.Plan(Wizard(), RulesEdition.Classic2014)!;
        var proposal = LevelUp.Apply(plan, LevelUp.DefaultChoice(plan) with { Subclass = "School of Divination" });
        Assert.Equal("Escuela de adivinación", proposal.Next.Subclass);
        Assert.Contains(proposal.Changes, c => c.Contains("los aplica el DM"));
        Assert.Contains(proposal.Changes, c => c.StartsWith("Quedan por elegir: 2 conjuros"));
    }

    [Fact]
    public void Level_4_brings_a_cantrip_and_the_improvement_or_a_feat()
    {
        var plan = LevelUp.Plan(Wizard(3) with { Subclass = "Escuela de evocación" }, RulesEdition.Classic2014)!;
        Assert.True(plan.ImprovementDue);
        Assert.Equal(1, plan.NewCantrips);
        Assert.Equal(2, plan.MaxSpellLevel);

        var choice = LevelUp.DefaultChoice(plan);
        Assert.Equal(ImprovementKind.PlusTwo, choice.Improvement);
        Assert.Equal(Ability.Intelligence, choice.First);
        Assert.Equal(18, LevelUp.Apply(plan, choice).Next.Abilities.Intelligence);

        var feat = choice with { Improvement = ImprovementKind.Feat, Feat = "Alerta", NewCantrips = ["Prestidigitation"] };
        Assert.Null(LevelUp.Check(plan, feat));
        var withFeat = LevelUp.Apply(plan, feat).Next;
        Assert.Equal(16, withFeat.Abilities.Intelligence);
        Assert.Contains("Dote: Alerta", withFeat.Features);
        Assert.Contains("Prestidigitation", withFeat.Spells);

        Assert.NotNull(LevelUp.Check(plan, choice with { Improvement = ImprovementKind.PlusOneOne, Second = Ability.Intelligence }));
        Assert.NotNull(LevelUp.Check(plan, choice with { Improvement = ImprovementKind.Feat, Feat = " " }));
        Assert.NotNull(LevelUp.Check(plan, choice with { NewCantrips = ["Light"] }));
    }

    [Fact]
    public void A_sorcerer_can_swap_a_known_spell()
    {
        var sorcerer = Wizard(2) with { Class = "sorcerer", Spells = ["Light", "Shield", "Magic Missile", "Sleep"], Subclass = "Linaje dracónico" };
        var plan = LevelUp.Plan(sorcerer, RulesEdition.Classic2014)!;
        Assert.True(plan.CanReplaceSpell);
        var choice = LevelUp.DefaultChoice(plan) with { ReplacedSpell = "Sleep", ReplacementSpell = "Burning Hands", NewSpells = ["Thunderwave"] };
        Assert.Null(LevelUp.Check(plan, choice));
        var next = LevelUp.Apply(plan, choice).Next;
        Assert.DoesNotContain("Sleep", next.Spells);
        Assert.Contains("Burning Hands", next.Spells);
        Assert.NotNull(LevelUp.Check(LevelUp.Plan(Wizard(2), RulesEdition.Classic2014)!, LevelUp.DefaultChoice(plan) with { ReplacedSpell = "Sleep", ReplacementSpell = "Burning Hands" }));
    }

    [Fact]
    public void The_wizard_screen_never_ticks_more_spells_than_the_level_gives()
    {
        var plan = LevelUp.Plan(Wizard(), RulesEdition.Classic2014)!;
        var screen = new LevelUpViewModel(plan);
        Assert.True(screen.HasSubclass);
        Assert.Equal("Escuela de evocación", screen.Subclass);
        foreach (var spell in screen.Spells.Take(3))
            spell.IsSelected = true;
        Assert.Equal(2, screen.Spells.Count(s => s.IsSelected));
        Assert.True(screen.IsReady);
        Assert.Equal(2, screen.Choice.NewSpells.Count);

        screen.Subclass = "";
        Assert.False(screen.IsReady);
        Assert.Equal("Elegí tu subclase.", screen.Problem);

        // A choice sent from elsewhere is shown as it came.
        var again = new LevelUpViewModel(plan, screen.Choice with { Subclass = "Escuela de ilusión" });
        Assert.Equal(2, again.Spells.Count(s => s.IsSelected));
        Assert.Equal("Escuela de ilusión", again.Subclass);
    }

    [Fact]
    public void A_2024_fighter_picks_the_subclass_at_level_3()
    {
        var fighter = CharacterTests.Bram() with { Level = 2 };
        var plan = LevelUp.Plan(fighter, RulesEdition.Revised2024)!;
        Assert.True(plan.SubclassDue);
        Assert.Equal(ClassProgression.SrdSubclass("fighter", RulesEdition.Revised2024)!.Name, LevelUp.DefaultChoice(plan).Subclass);
        Assert.Null(LevelUp.Plan(fighter with { Level = 20 }, RulesEdition.Revised2024));
    }
}
