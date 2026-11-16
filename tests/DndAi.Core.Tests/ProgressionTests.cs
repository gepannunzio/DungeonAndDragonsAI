using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class ProgressionTests
{
    [Fact]
    public void Features_grow_with_the_level_and_stronger_versions_replace_weaker_ones()
    {
        var one = ClassProgression.Features("rogue", 1);
        Assert.Contains(one, l => l.StartsWith("Ataque furtivo (1d6)"));
        Assert.DoesNotContain(one, l => l.StartsWith("Acción astuta"));

        var seven = ClassProgression.Features("rogue", 7);
        Assert.Single(seven, l => l.StartsWith("Ataque furtivo"));
        Assert.Contains(seven, l => l.StartsWith("Ataque furtivo (4d6)"));
        Assert.Contains(seven, l => l.StartsWith("Acción astuta"));
        Assert.Contains(seven, l => l.StartsWith("Evasión"));
        Assert.Contains(seven, l => l == "Pericia: el doble de competencia en cuatro habilidades.");
        Assert.Contains(seven, l => l.StartsWith("Mejoras de característica: 1"));

        var fighter = ClassProgression.Features("fighter", 11);
        Assert.Single(fighter, l => l.StartsWith("Ataque adicional"));
        Assert.Contains("Ataque adicional (3 ataques por acción).", fighter);

        var barbarian = ClassProgression.Features("barbarian", 9);
        Assert.Single(barbarian, l => l.StartsWith("Furia ("));
        Assert.Contains(barbarian, l => l.StartsWith("Furia (4 por descanso largo)") && l.Contains("+3 al daño"));
    }

    [Fact]
    public void Every_class_has_something_new_at_every_tier()
    {
        foreach (var cls in Srd5e.Classes)
        {
            var counts = new[] { 1, 3, 5, 11, 20 }.Select(l => string.Join("\n", ClassProgression.Features(cls.Id, l))).ToList();
            for (var i = 1; i < counts.Count; i++)
                Assert.NotEqual(counts[i - 1], counts[i]);
        }
    }

    [Theory]
    [InlineData("wizard", 1, "2 de 1.º")]
    [InlineData("wizard", 5, "4 de 1.º, 3 de 2.º, 2 de 3.º")]
    [InlineData("paladin", 5, "4 de 1.º, 2 de 2.º")]
    [InlineData("ranger", 2, "2 de 1.º")]
    public void Spell_slots_follow_the_caster_tables(string cls, int level, string expected)
    {
        Assert.Equal("Espacios de conjuro por descanso largo: " + expected, ClassProgression.SpellSlotsText(cls, level));
    }

    [Fact]
    public void Non_casters_have_no_slots_and_warlocks_have_pact_slots()
    {
        Assert.Null(ClassProgression.SpellSlotsText("fighter", 10));
        Assert.Null(ClassProgression.SpellSlotsText("paladin", 1));
        Assert.Equal("Espacios de pacto: 2 de 3.º nivel, vuelven con descanso corto.", ClassProgression.SpellSlotsText("warlock", 5));
        Assert.Equal("Espacios de pacto: 4 de 5.º nivel, vuelven con descanso corto.", ClassProgression.SpellSlotsText("warlock", 20));
    }

    [Theory]
    [InlineData("wizard", 3, 0)]
    [InlineData("wizard", 4, 1)]
    [InlineData("wizard", 19, 5)]
    [InlineData("fighter", 6, 2)]
    [InlineData("fighter", 20, 7)]
    [InlineData("rogue", 10, 3)]
    public void Ability_score_improvements_come_at_the_right_levels(string cls, int level, int expected)
    {
        Assert.Equal(expected, ClassProgression.AbilityScoreImprovements(cls, level));
    }

    [Fact]
    public void Improvements_go_to_the_main_ability_first_and_never_past_twenty()
    {
        var scores = new AbilityScores(17, 13, 15, 8, 12, 10);
        var bonus = ClassProgression.DistributeImprovements(scores, ClassProgression.AbilityPriority("fighter"), 6);
        Assert.Equal(new AbilityScores(3, 0, 3, 0, 0, 0), bonus);

        var back = ClassProgression.TakeOffImprovements(new AbilityScores(20, 13, 18, 8, 12, 10), new AbilityScores(2, 0, 1, 0, 0, 0),
            ClassProgression.AbilityPriority("fighter"), 6);
        Assert.Equal(bonus, back);
    }

    [Fact]
    public void Starting_experience_matches_the_level()
    {
        Assert.Equal(0, Srd5e.ExperienceAtLevel(1));
        Assert.Equal(6500, Srd5e.ExperienceAtLevel(5));
        Assert.Equal(355000, Srd5e.ExperienceAtLevel(20));
    }

    private static CharacterEditorViewModel Editor(Func<CampaignSettings> settings, FakeGenerators? generators = null) =>
        new(1, generators ?? new FakeGenerators(), new DiceRoller(), settings, () => [], CharacterController.Player);

    [Fact]
    public void The_editor_uses_the_starting_level_for_everything()
    {
        var settings = new CampaignSettings { Name = "Niebla", StartingLevel = 1 };
        var editor = Editor(() => settings);
        Assert.False(editor.HasImprovements);
        Assert.DoesNotContain("Acción súbita", editor.Features);
        var strengthAtOne = editor.Abilities.First(a => a.Ability == Ability.Strength).Score;

        settings = settings with { StartingLevel = 5 };
        editor.OnLevelChanged();

        Assert.True(editor.HasImprovements);
        Assert.Equal(2, editor.ImprovementPoints);
        Assert.Equal(0, editor.ImprovementPointsLeft);
        Assert.Contains("Acción súbita", editor.Features);
        Assert.Contains("Ataque adicional (2 ataques por acción).", editor.Features);
        var character = editor.ToCharacter();
        Assert.Equal(5, character.Level);
        Assert.Equal(6500, character.Experience);
        Assert.Equal(Math.Min(20, strengthAtOne + 2), character.Abilities.Strength);
        Assert.Equal(Srd5e.SuggestedHitPoints("fighter", 5, character.Abilities.Constitution), character.MaxHitPoints);
    }

    [Fact]
    public void The_player_can_move_improvement_points_but_not_past_twenty_or_the_total()
    {
        var editor = Editor(() => new CampaignSettings { Name = "Niebla", StartingLevel = 8 });
        var strength = editor.Abilities.First(a => a.Ability == Ability.Strength);
        var wisdom = editor.Abilities.First(a => a.Ability == Ability.Wisdom);
        Assert.Equal(6, editor.ImprovementPoints);
        Assert.Equal(0, wisdom.LevelBonus);

        editor.RaiseAbilityCommand.Execute(wisdom);
        Assert.Equal(0, wisdom.LevelBonus);

        editor.LowerAbilityCommand.Execute(strength);
        Assert.Equal(1, editor.ImprovementPointsLeft);
        editor.RaiseAbilityCommand.Execute(wisdom);
        Assert.Equal(1, wisdom.LevelBonus);
        Assert.Equal(0, editor.ImprovementPointsLeft);
        Assert.Equal(wisdom.Score, editor.ToCharacter().Abilities.Wisdom);
        Assert.Contains("+1 nivel", wisdom.BonusText);

        while (strength.Score < 20 && editor.ImprovementPointsLeft == 0)
        {
            editor.LowerAbilityCommand.Execute(wisdom);
            editor.RaiseAbilityCommand.Execute(strength);
            if (wisdom.LevelBonus == 0)
                break;
        }
        Assert.True(strength.Score <= 20);
    }

    [Fact]
    public void Loading_a_finished_character_keeps_its_scores_and_shows_the_improvements_apart()
    {
        var editor = Editor(() => new CampaignSettings { Name = "Niebla", StartingLevel = 4 });
        var bram = CharacterTests.Bram() with { Level = 4, Abilities = new AbilityScores(19, 14, 16, 11, 13, 9) };

        editor.Load(bram);

        Assert.Equal(bram.Abilities, editor.ToCharacter().Abilities);
        Assert.Equal(2, editor.Abilities.First(a => a.Ability == Ability.Strength).LevelBonus);
        Assert.Equal(0, editor.ImprovementPointsLeft);
    }

    [Fact]
    public void Claude_characters_get_the_level_too()
    {
        var request = new CharacterRequest(new CampaignSettings { Name = "Niebla", StartingLevel = 8 }, "", CharacterController.Player, []);
        var json = """
            {"name":"Ilse","race":"dwarf","class":"cleric","background":"Acólita",
             "abilities":{"strength":14,"dexterity":8,"constitution":15,"intelligence":10,"wisdom":17,"charisma":12},
             "armor_class":18,"skills":["medicine","religion"],"equipment":"Maza","backstory":"Gruñona."}
            """;

        var ilse = CharacterPrompt.Parse(json, request);

        Assert.Equal(20, ilse.Abilities.Wisdom);
        // 15 + 2 (dwarf) = 17, and the second improvement takes it to 19.
        Assert.Equal(19, ilse.Abilities.Constitution);
        Assert.Equal(34000, ilse.Experience);
        Assert.Contains("Golpe divino (1d8 radiante)", ilse.Features);
        Assert.Contains("Espacios de conjuro por descanso largo: 4 de 1.º, 3 de 2.º, 3 de 3.º, 2 de 4.º", ilse.Features);
        Assert.Contains("level 8", CharacterPrompt.UserPrompt(request));
        Assert.Contains("ability score improvements", CharacterPrompt.SystemPrompt);
    }
}

public class SubclassTests
{
    private static CharacterEditorViewModel Editor(int level) =>
        new(1, new FakeGenerators(), new DiceRoller(), () => new CampaignSettings { Name = "Niebla", StartingLevel = level }, () => [], CharacterController.Player);

    [Fact]
    public void The_class_step_offers_the_subclass_once_the_level_reaches_it()
    {
        var low = Editor(2);
        Assert.False(low.HasSubclass);
        Assert.Equal("A nivel 3 elegís tu subclase (Campeón en el SRD).", low.SubclassLaterHint);
        Assert.Equal("", low.ToCharacter().Subclass);

        var cleric = Editor(1);
        cleric.PickClassCommand.Execute(cleric.ClassOptions.First(c => c.Value == "cleric"));
        Assert.True(cleric.HasSubclass);
        Assert.Equal("Dominio de la vida", cleric.ToCharacter().Subclass);
        Assert.Equal("AL NIVEL 1", cleric.ClassFeaturesHeading);

        var fighter = Editor(7);
        Assert.True(fighter.HasSubclass);
        Assert.Null(fighter.SubclassLaterHint);
        Assert.Equal("Campeón", fighter.SrdSubclassName);
        Assert.Contains(fighter.SrdSubclassFeatures, l => l.StartsWith("Atleta notable"));
        Assert.Equal("Campeón", fighter.ToCharacter().Subclass);
        Assert.Contains("Guerrero 7 (Campeón)", fighter.Preview.Subtitle);
    }

    [Fact]
    public void Another_subclass_drops_the_srd_features_and_names_it_for_the_dm()
    {
        var editor = Editor(7);
        editor.UsesOtherSubclass = true;
        Assert.False(editor.UsesSrdSubclass);
        editor.OtherSubclass = "Maestro de batalla";

        var character = editor.ToCharacter();
        Assert.Equal("Maestro de batalla", character.Subclass);
        Assert.DoesNotContain("Crítico mejorado", character.Features);
        Assert.DoesNotContain("Atleta notable", character.Features);
        Assert.Contains("Subclase: Maestro de batalla (Battle Master, Manual del Jugador).", character.Features);
        Assert.Contains("Acción súbita", character.Features);
        Assert.Contains(editor.ClassFeaturesAtLevel, l => l.StartsWith("Subclase: Maestro de batalla"));
        Assert.Contains("(Maestro de batalla)", Dm.SystemPromptBuilder.DescribeCharacter(character));

        var again = Editor(7);
        again.Load(character);
        Assert.True(again.UsesOtherSubclass);
        Assert.Equal("Maestro de batalla", again.OtherSubclass);
    }

    [Fact]
    public void An_empty_other_subclass_falls_back_to_the_srd_one_and_is_flagged()
    {
        var editor = Editor(3);
        editor.UsesOtherSubclass = true;
        Assert.Equal("Campeón", editor.ToCharacter().Subclass);
        editor.CurrentStep = editor.Steps[^1];
        Assert.Contains(editor.Problems, p => p.Contains("escribí tu subclase"));
    }

    [Fact]
    public void The_handbook_subclasses_are_offered_by_name_at_the_srd_level()
    {
        var all = Srd5e.Classes.SelectMany(c => ClassProgression.HandbookSubclassOptions(c.Id).Select(s => (Class: c.Id, Subclass: s))).ToList();
        Assert.Equal(28, all.Count);
        Assert.Equal(all.Count, all.Select(a => a.Subclass.EnglishName).Distinct().Count());
        foreach (var (classId, subclass) in all)
        {
            Assert.Equal(ClassProgression.SrdSubclass(classId)!.Level, subclass.Level);
            Assert.False(ClassProgression.IsSrdSubclass(classId, subclass.Name));
            Assert.False(string.IsNullOrWhiteSpace(subclass.Summary));
        }
        Assert.Equal(6, ClassProgression.HandbookSubclassOptions("cleric").Count);
        Assert.Equal(7, ClassProgression.HandbookSubclassOptions("wizard").Count);

        Assert.Equal("Maestro de batalla", ClassProgression.FindHandbookSubclass("fighter", " battle master ")!.Name);
        Assert.Equal("Señor de las bestias", ClassProgression.FindHandbookSubclass("ranger", "senor de las bestias")!.Name);
        Assert.Null(ClassProgression.FindHandbookSubclass("wizard", "Battle Master"));
        Assert.Equal("Escuela de ilusión", ClassProgression.SubclassName("wizard", "School of Illusion"));
        Assert.Equal("Escuela de evocación", ClassProgression.SubclassName("wizard", "School of Evocation"));
        Assert.Equal("Escuela casera", ClassProgression.SubclassName("wizard", " Escuela casera "));
        Assert.Contains(ClassProgression.Features("wizard", 2, "Escuela casera"), l => l.StartsWith("Subclase: Escuela casera. No está en el SRD"));
    }

    [Fact]
    public void Picking_a_handbook_subclass_writes_its_name_and_another_class_drops_it()
    {
        var editor = Editor(5);
        var battleMaster = editor.HandbookSubclasses.Single(s => s.Info.EnglishName == "Battle Master");
        var knight = editor.HandbookSubclasses.Single(s => s.Info.EnglishName == "Eldritch Knight");
        var changed = new List<string?>();
        knight.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        battleMaster.IsSelected = true;
        Assert.True(editor.UsesOtherSubclass);
        Assert.Equal("Maestro de batalla", editor.OtherSubclass);
        Assert.True(battleMaster.IsSelected);
        Assert.False(knight.IsSelected);
        Assert.Contains(nameof(SubclassChoiceViewModel.IsSelected), changed);
        Assert.Contains("Subclase: Maestro de batalla (Battle Master, Manual del Jugador). No está en el SRD; sus rasgos los aplica el DM según las reglas.",
            editor.ClassFeaturesAtLevel);

        // Typing a known name, even in English, picks it in the list and goes on the sheet in Spanish.
        editor.OtherSubclass = "eldritch knight";
        Assert.True(knight.IsSelected);
        Assert.False(battleMaster.IsSelected);
        Assert.Equal("Caballero arcano", editor.ToCharacter().Subclass);

        editor.UsesSrdSubclass = true;
        Assert.All(editor.HandbookSubclasses, s => Assert.False(s.IsSelected));
        Assert.Equal("Campeón", editor.ToCharacter().Subclass);

        knight.IsSelected = true;
        editor.Class = editor.ClassOptions.First(c => c.Value == "wizard");
        Assert.False(editor.UsesOtherSubclass);
        Assert.Equal("", editor.OtherSubclass);
        Assert.Equal(7, editor.HandbookSubclasses.Count);
        Assert.Equal("Escuela de evocación", editor.ToCharacter().Subclass);

        // A name of the player's own stays when the class changes.
        editor.UsesOtherSubclass = true;
        editor.OtherSubclass = "Escuela casera";
        editor.Class = editor.ClassOptions.First(c => c.Value == "cleric");
        Assert.Equal("Escuela casera", editor.ToCharacter().Subclass);
    }

    [Fact]
    public void Only_the_draconic_sorcerer_gets_bloodline_hit_points()
    {
        Assert.Equal(Srd5e.SuggestedHitPoints("sorcerer", 5, 14, "Magia salvaje") + 5, Srd5e.SuggestedHitPoints("sorcerer", 5, 14));
        Assert.Equal(Srd5e.SuggestedHitPoints("sorcerer", 5, 14, "Linaje dracónico"), Srd5e.SuggestedHitPoints("sorcerer", 5, 14, ""));
    }

    [Fact]
    public void Claude_picks_a_subclass_only_when_the_level_reaches_it()
    {
        string Json(string subclass) => $$"""
            {"name":"Ilse","race":"dwarf","class":"fighter","subclass":"{{subclass}}","background":"Soldado",
             "abilities":{"strength":15,"dexterity":12,"constitution":14,"intelligence":10,"wisdom":13,"charisma":8},
             "armor_class":16,"skills":["athletics"],"equipment":"Hacha","backstory":"Dura."}
            """;
        CharacterRequest Request(int level) => new(new CampaignSettings { Name = "Niebla", StartingLevel = level }, "", CharacterController.Player, []);

        Assert.Equal("", CharacterPrompt.Parse(Json("Champion"), Request(2)).Subclass);
        Assert.Equal("Campeón", CharacterPrompt.Parse(Json(""), Request(3)).Subclass);
        Assert.Equal("Campeón", CharacterPrompt.Parse(Json("Champion"), Request(3)).Subclass);
        var other = CharacterPrompt.Parse(Json("Maestro de batalla"), Request(5));
        Assert.Equal("Maestro de batalla", other.Subclass);
        Assert.DoesNotContain("Crítico mejorado", other.Features);
        Assert.Equal("Caballero arcano", CharacterPrompt.Parse(Json("Eldritch Knight"), Request(5)).Subclass);
        Assert.Equal(60, CharacterPrompt.Parse(Json(new string('x', 90)), Request(5)).Subclass.Length);
        Assert.Contains("\"subclass\"", CharacterPrompt.Schema());
    }
}
