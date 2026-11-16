using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>Character creation follows the campaign's rules edition: 2014 (SRD 5.1) as before, 2024 (SRD 5.2) for new campaigns.</summary>
public class CreationRulesTests
{
    private const RulesEdition Old = RulesEdition.Classic2014;
    private const RulesEdition New = RulesEdition.Revised2024;

    private static CampaignSettings Settings(RulesEdition edition, int level = 1) => new() { Name = "Niebla", StartingLevel = level, Edition = edition };

    private static CharacterEditorViewModel Editor(Func<CampaignSettings> settings, FakeGenerators? generators = null) =>
        new(1, generators ?? new FakeGenerators(), new DiceRoller(), settings, () => [], CharacterController.Player);

    private static int Bonus(CharacterEditorViewModel editor, Ability ability) => editor.Abilities.First(a => a.Ability == ability).RacialBonus;

    private static bool HasSkill(CharacterEditorViewModel editor, string id) => editor.Skills.First(s => s.Skill.Id == id).IsSelected;

    [Fact]
    public void The_2024_species_replace_the_races_and_keep_their_own_speeds()
    {
        var species = Srd5e.RacesFor(New).Select(r => r.Id).ToList();
        Assert.Contains("goliath", species);
        Assert.Contains("orc", species);
        Assert.DoesNotContain("half-elf", species);
        Assert.Equal(35, Srd5e.RaceById("goliath", New)!.Speed);
        Assert.Equal(30, Srd5e.RaceById("dwarf", New)!.Speed);
        Assert.Equal(25, Srd5e.RaceById("dwarf")!.Speed);
        // Sheets and validation know both editions' ids.
        Assert.Equal("Orco", Srd5e.RaceName("orc"));
        Assert.Equal("Semielfo", Srd5e.RaceName("half-elf"));
        Assert.Contains(Srd5e.TraitsOf("dwarf", New), t => t.StartsWith("Dureza enana"));
    }

    [Fact]
    public void A_background_spreads_its_increases_where_the_class_needs_them()
    {
        var options = Rules2024.OriginOptions(Rules2024.OriginAbilities("Soldier", "fighter"), "fighter");

        Assert.Equal(7, options.Count);
        Assert.Equal("+2 FUE · +1 CON", options[0].Label);
        Assert.Equal(new AbilityScores(1, 1, 1, 0, 0, 0), options[^1].Bonus);
        Assert.Equal(new AbilityScores(0, 0, 1, 2, 0, 0), Rules2024.DefaultOrigin("Sabio", "wizard"));
        // A background of the player's own raises the three the class needs most.
        Assert.Equal([Ability.Charisma, Ability.Constitution, Ability.Dexterity], Rules2024.OriginAbilities("Domador de dragones", "sorcerer"));
        Assert.Equal("Noble", Rules2024.FindBackground("noble")!.Name);
        Assert.False(Rules2024.FindBackground("Noble")!.IsSrd);
        Assert.True(Rules2024.FindBackground("acolyte")!.IsSrd);
    }

    [Fact]
    public void The_2024_classes_have_their_own_features_slots_and_improvements()
    {
        Assert.Contains("Espacios de conjuro por descanso largo: 2 de 1.º", ClassProgression.Features("paladin", 1, null, New));
        Assert.DoesNotContain(ClassProgression.Features("paladin", 1), l => l.StartsWith("Espacios"));
        Assert.Contains(ClassProgression.Features("fighter", 1, null, New), l => l.StartsWith("Maestría con armas (3)"));
        Assert.Contains(ClassProgression.Features("barbarian", 20, null, New), l => l.StartsWith("Furia (6 por descanso largo"));
        Assert.Contains(ClassProgression.Features("monk", 6, null, New), l => l.StartsWith("Concentración (6 puntos"));
        Assert.Contains(ClassProgression.Features("wizard", 19, null, New), l => l.StartsWith("Don épico"));

        Assert.Equal(4, ClassProgression.AbilityScoreImprovements("wizard", 19, New));
        Assert.Equal(5, ClassProgression.AbilityScoreImprovements("wizard", 19));
        Assert.Equal(6, ClassProgression.AbilityScoreImprovements("fighter", 20, New));
    }

    [Fact]
    public void The_2024_subclasses_come_at_level_3_and_the_handbook_ones_by_name()
    {
        Assert.Equal(3, ClassProgression.SrdSubclass("cleric", New)!.Level);
        Assert.Equal(1, ClassProgression.SrdSubclass("cleric")!.Level);
        Assert.Equal("Hechicería dracónica", ClassProgression.SubclassName("sorcerer", "Draconic Sorcery", New));
        Assert.NotNull(ClassProgression.FindHandbookSubclass("druid", "Circle of the Stars", New));
        Assert.Null(ClassProgression.FindHandbookSubclass("druid", "Circle of the Stars"));
        Assert.Contains(ClassProgression.Features("druid", 3, "Círculo de las estrellas", New),
            l => l.Contains("Circle of the Stars, Manual del Jugador 2024"));
    }

    [Fact]
    public void Hit_points_add_the_dwarf_the_tough_feat_and_the_draconic_sorcerer_from_level_3()
    {
        Assert.Equal(13, Srd5e.SuggestedHitPoints("fighter", 1, 14, null, New, "dwarf"));
        Assert.Equal(15, Srd5e.SuggestedHitPoints("fighter", 1, 14, null, New, "dwarf", "Granjero"));
        // The 2014 hill dwarf (the SRD's) has its own toughness; the Tough feat is 2024's.
        Assert.Equal(13, Srd5e.SuggestedHitPoints("fighter", 1, 14, null, Old, "dwarf", "Granjero"));
        // d6 sorcerer, CON 10: 6 + 4 + 4 = 14 at level 3, plus 3 from Draconic Resilience; nothing at level 2.
        Assert.Equal(17, Srd5e.SuggestedHitPoints("sorcerer", 3, 10, "", New));
        Assert.Equal(10, Srd5e.SuggestedHitPoints("sorcerer", 2, 10, "", New));
    }

    [Fact]
    public void The_2024_spells_and_prepared_counts_are_used()
    {
        var abilities = new AbilityScores(10, 10, 10, 10, 16, 10);
        Assert.Equal(4, SrdSpells.SpellsToPick("cleric", 1, abilities, New));
        Assert.Equal(4, SrdSpells.SpellsToPick("cleric", 1, abilities));
        Assert.Equal(2, SrdSpells.SpellsToPick("ranger", 1, abilities, New));
        Assert.Equal(0, SrdSpells.SpellsToPick("ranger", 1, abilities));
        Assert.Contains(SrdSpells.ForClass("sorcerer", 0, New), s => s.Name == "Sorcerous Burst");
        Assert.DoesNotContain(SrdSpells.ForClass("sorcerer", 0), s => s.Name == "Sorcerous Burst");
        Assert.Contains(SrdSpells.ForClass("ranger", 1, New), s => s.Name == "Hunter's Mark");
        Assert.Equal("Estallido hechicero", SrdSpells.Display("Sorcerous Burst"));
        Assert.Same(SrdSpells.All2024.First(s => s.Name == "Aid"), SrdSpells.Find("Aid", New));
        Assert.Same(SrdSpells.All.First(s => s.Name == "Aid"), SrdSpells.Find("Aid"));
    }

    [Fact]
    public void The_2024_starting_gear_comes_with_gold_and_the_draconic_armor_class()
    {
        var fighter = StartingGear.ForClass("fighter", New)!;
        Assert.Equal(3, fighter.Choices[0].Count);
        var a = fighter.Choices[0][0];
        Assert.StartsWith("Cota de mallas, mandoble", StartingGear.Compose("fighter", [(a, null)], New));
        Assert.Equal(4, StartingGear.Gold([a]));
        Assert.Equal(155, StartingGear.Gold([fighter.Choices[0][2]]));
        Assert.Equal(2, Rules2024.BackgroundGear("Soldado")!.Count);
        Assert.Null(Rules2024.BackgroundGear("Noble"));

        var scores = new AbilityScores(8, 14, 14, 10, 10, 16);
        Assert.Equal(15, StartingGear.ArmorClass("sorcerer", "", 3, scores, "daga", New).ArmorClass);
        Assert.Equal(12, StartingGear.ArmorClass("sorcerer", "", 2, scores, "daga", New).ArmorClass);
        Assert.Equal(15, StartingGear.ArmorClass("sorcerer", "", 1, scores, "daga").ArmorClass);
    }

    [Fact]
    public void A_2014_editor_works_as_before()
    {
        var editor = Editor(() => Settings(Old));

        Assert.False(editor.IsRevised);
        Assert.Contains(editor.RaceOptions, r => r.Value == "half-elf");
        Assert.Equal("Raza", editor.Steps[1].Title);
        editor.Race = editor.RaceOptions.First(r => r.Value == "dwarf");
        Assert.Equal(2, Bonus(editor, Ability.Constitution));
        Assert.Equal(25, editor.ToCharacter().Speed);
        Assert.Contains("Acólito", editor.BackgroundIdeas);
        Assert.Equal("", editor.BackgroundDetail);
    }

    [Fact]
    public void A_2024_editor_takes_the_increases_skills_and_feat_from_the_background()
    {
        var editor = Editor(() => Settings(New));
        Assert.True(editor.IsRevised);
        Assert.Equal("Especie", editor.Steps[1].Title);
        Assert.Contains(editor.RaceOptions, r => r.Value == "goliath");
        Assert.Contains("Vagabundo", editor.BackgroundIdeas);

        editor.Race = editor.RaceOptions.First(r => r.Value == "dwarf");
        // The species adds nothing; a background of your own raises what the class needs most.
        Assert.Equal(2, Bonus(editor, Ability.Strength));
        Assert.Equal(1, Bonus(editor, Ability.Constitution));
        editor.PickBackgroundCommand.Execute("Soldado");

        Assert.Equal(2, Bonus(editor, Ability.Strength));
        Assert.Equal(1, Bonus(editor, Ability.Constitution));
        Assert.Contains("+2 trasfondo", editor.Abilities.First(a => a.Ability == Ability.Strength).BonusText);
        Assert.True(HasSkill(editor, "athletics"));
        Assert.True(HasSkill(editor, "intimidation"));
        Assert.Contains("Dote de origen: Atacante salvaje", editor.Features);
        Assert.Contains("Soldado: suma a FUE, DES, CON", editor.BackgroundDetail);

        // Another background takes back the skills the first one marked.
        editor.PickBackgroundCommand.Execute("Criminal");
        Assert.False(HasSkill(editor, "athletics"));
        Assert.True(HasSkill(editor, "stealth"));
        Assert.Equal(0, Bonus(editor, Ability.Strength));
        Assert.Equal(2, Bonus(editor, Ability.Constitution));

        // The player can spread the increases another way.
        editor.Origin = editor.OriginOptions[^1];
        Assert.Equal(1, Bonus(editor, Ability.Dexterity));
        Assert.Equal(1, Bonus(editor, Ability.Intelligence));

        var sheet = editor.ToCharacter();
        Assert.Equal(30, sheet.Speed);
        Assert.Contains("Dureza enana", sheet.Features);
        Assert.Equal(Srd5e.SuggestedHitPoints("fighter", 1, sheet.Abilities.Constitution, "", New, "dwarf", "Criminal"), sheet.MaxHitPoints);
    }

    [Fact]
    public void A_2024_editor_offers_the_class_and_background_packages_with_their_gold()
    {
        var editor = Editor(() => Settings(New));
        editor.PickBackgroundCommand.Execute("Soldado");

        Assert.Equal(2, editor.GearChoices.Count);
        Assert.Equal("", editor.GearFixed);
        editor.UseStartingGearCommand.Execute(null);
        Assert.Contains("mandoble", editor.Equipment);
        Assert.Contains("arco corto", editor.Equipment);
        Assert.Equal(4 + 14, editor.Gold);

        editor.PickBackgroundCommand.Execute("Noble");
        Assert.Single(editor.GearChoices);
        Assert.Contains("Manual del Jugador", editor.GearFixed);
    }

    [Fact]
    public void A_2024_paladin_casts_from_level_1_with_the_2024_lists()
    {
        var editor = Editor(() => Settings(New));
        editor.Class = editor.ClassOptions.First(c => c.Value == "paladin");

        Assert.True(editor.IsCaster);
        Assert.Equal(2, editor.SpellsToPick);
        Assert.Contains(editor.SpellGroups.SelectMany(g => g.Spells), s => s.Spell.Name == "Divine Smite");
    }

    [Fact]
    public void A_2024_character_loads_back_with_the_same_scores()
    {
        var level = 8;
        var editor = Editor(() => Settings(New, level));
        editor.Class = editor.ClassOptions.First(c => c.Value == "wizard");
        editor.PickBackgroundCommand.Execute("Sabio");
        editor.Name = "Ilse";
        var sheet = editor.ToCharacter();

        var again = Editor(() => Settings(New, level));
        again.Load(sheet);

        Assert.Equal(sheet.Abilities, again.ToCharacter().Abilities);
        Assert.Equal("+2 INT · +1 CON", again.Origin!.Label);
        Assert.Equal(2, Bonus(again, Ability.Intelligence));
        Assert.Equal(4, again.Abilities.Sum(a => a.LevelBonus));
    }

    [Fact]
    public void Switching_the_campaign_to_2024_rebuilds_the_editor()
    {
        var edition = Old;
        var editor = Editor(() => Settings(edition));
        editor.Race = editor.RaceOptions.First(r => r.Value == "elf");
        editor.Background = "Sabio";
        Assert.Equal(2, Bonus(editor, Ability.Dexterity));

        edition = New;
        editor.OnEditionChanged();

        Assert.True(editor.IsRevised);
        Assert.Equal("elf", editor.Race.Value);
        Assert.Contains(editor.RaceOptions, r => r.Value == "orc");
        Assert.Equal("Especie", editor.Steps[1].Title);
        Assert.Equal(0, Bonus(editor, Ability.Dexterity));
        Assert.Equal(2, Bonus(editor, Ability.Constitution));
        Assert.Contains("Iniciado en la magia (mago)", editor.Features);
    }

    [Fact]
    public void The_new_campaign_form_sends_the_edition_to_every_sheet()
    {
        var form = new NewCampaignViewModel(new InMemoryCampaignStore(), new CampaignFactory(TestData.Content, new InMemorySettingsStore(), RulesFolders.Under("data")),
            new FakeGenerators(), new DiceRoller(), _ => Task.CompletedTask, () => { }) { Name = "Niebla" };
        form.Edition = form.EditionOptions.First(o => o.Value == Old);
        form.NextCommand.Execute(null);
        Assert.All(form.Party, p => Assert.False(p.IsRevised));

        form.Edition = form.EditionOptions.First(o => o.Value == New);

        Assert.All(form.Party, p => Assert.True(p.IsRevised));
    }

    [Fact]
    public void Claude_builds_a_2024_character_with_the_background_increases()
    {
        var request = new CharacterRequest(Settings(New, 3), "una erudita goliat", CharacterController.Player, []);
        var json = """
            {"name":"Thara","race":"goliath","class":"wizard","subclass":"Diviner","background":"Sage",
             "abilities":{"strength":10,"dexterity":13,"constitution":14,"intelligence":15,"wisdom":12,"charisma":8},
             "skills":["investigation","medicine","stealth"],"equipment":"bastón, libro de conjuros",
             "cantrips":["Fire Bolt","Light","Mage Hand"],"spells":["Magic Missile","Shield","Sleep"],
             "backstory":"","alignment":"neutral","personality_traits":"","ideals":"","bonds":"","flaws":""}
            """;

        var c = CharacterPrompt.Parse(json, request);

        Assert.Equal("Sabio", c.Background);
        Assert.Equal(35, c.Speed);
        Assert.Equal(17, c.Abilities.Intelligence);
        Assert.Equal(15, c.Abilities.Constitution);
        Assert.Equal(["arcana", "history", "investigation", "medicine"], c.SkillProficiencies);
        Assert.Equal("Adivinador", c.Subclass);
        Assert.Contains("Fire Bolt", c.Spells);
        Assert.Contains("Dote de origen: Iniciado en la magia (mago)", c.Features);

        Assert.Contains("goliath", CharacterPrompt.Schema(New));
        Assert.DoesNotContain("half-elf", CharacterPrompt.Schema(New));
        Assert.Contains("Backgrounds to choose from: Acolyte", CharacterPrompt.UserPrompt(request));
    }

    [Fact]
    public void Each_engine_asks_for_the_campaign_s_rules()
    {
        var cli = new FakeCliRunner();
        var args = new ClaudeCodeCharacterGenerator(cli, "claude", "m", "w").BuildArguments(New);
        Assert.Equal(CharacterPrompt.SystemPrompt2024, args[args.IndexOf("--system-prompt") + 1]);
        Assert.Equal(CharacterPrompt.Schema(New), args[args.IndexOf("--json-schema") + 1]);
        Assert.Equal(CharacterPrompt.SystemPrompt, CharacterPrompt.SystemPromptFor(Old));
    }

    [Fact]
    public void The_room_host_accepts_a_2024_character_at_its_speed_and_resets_on_a_new_edition()
    {
        var dwarf = new Character
        {
            Name = "Brokk", Race = "dwarf", Class = "cleric", Abilities = new AbilityScores(14, 10, 15, 10, 16, 8), MaxHitPoints = 11, ArmorClass = 16,
            Spells = ["Sorcerous Burst", "Guidance"],
        };

        var (clean, error) = LobbyHost.CleanCharacter(dwarf, Settings(New));

        Assert.Null(error);
        Assert.Equal(30, clean!.Speed);
        Assert.Equal(["Sorcerous Burst", "Guidance"], clean.Spells);
        Assert.Equal(25, LobbyHost.CleanCharacter(dwarf, Settings(Old)).Character!.Speed);
    }
}
