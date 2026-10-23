using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The tabletop sheet: racial bonuses, weapons as attacks, play-time tracking, step-by-step creation and themes.</summary>
public sealed class SheetTests
{
    private static Character Bram => CharacterTests.Bram();

    private static CampaignSettings Settings(int level = 1) => new() { Name = "Niebla", StartingLevel = level };

    private static CharacterEditorViewModel Editor(FakeGenerators? generators = null, DiceRoller? roller = null) =>
        new(1, generators ?? new FakeGenerators(), roller ?? new DiceRoller(), () => Settings(), () => [], CharacterController.Player);

    [Fact]
    public void Races_add_their_ability_increases()
    {
        var scores = new AbilityScores(15, 14, 13, 12, 10, 8);

        Assert.Equal(new AbilityScores(0, 0, 2, 0, 0, 0), Srd5e.RacialBonuses("dwarf", scores));
        Assert.Equal(new AbilityScores(1, 1, 1, 1, 1, 1), Srd5e.RacialBonuses("human", scores));
        Assert.Equal(new AbilityScores(2, 0, 0, 0, 0, 1), Srd5e.RacialBonuses("dragonborn", scores));
        // Half-elves: +2 Charisma and +1 to the two highest of the rest.
        Assert.Equal(new AbilityScores(1, 1, 0, 0, 0, 2), Srd5e.RacialBonuses("half-elf", scores));
        Assert.Equal("+2 CON", Srd5e.RacialBonusText("dwarf"));
        Assert.Equal("+2 FUE, +1 CON", Srd5e.RacialBonusText("half-orc"));
    }

    [Fact]
    public void Every_race_and_class_has_its_sheet_texts()
    {
        Assert.All(Srd5e.Races, r => Assert.NotEmpty(Srd5e.RaceTraits[r.Id]));
        Assert.All(Srd5e.Classes, c =>
        {
            Assert.NotEmpty(Srd5e.ClassFeatures[c.Id]);
            Assert.True(Srd5e.ClassBlurbs.ContainsKey(c.Id));
        });
        Assert.Contains("Tomar aliento", Srd5e.DefaultFeatures("human", "fighter"));
        Assert.Equal(300, Srd5e.ExperienceForNextLevel(1));
        Assert.Null(Srd5e.ExperienceForNextLevel(20));
    }

    [Fact]
    public void Weapons_are_found_in_the_equipment_text()
    {
        var found = Weapons.FindIn("Cota de malla, espada larga, ballesta ligera y 20 virotes, 2 hachas de mano");
        Assert.Equal(["Espada larga", "Ballesta ligera", "Hacha de mano"], found.Select(w => w.Name));

        // The longer name wins, and plurals or missing accents still match.
        Assert.Equal(["Gran hacha", "Daga"], Weapons.FindIn("Gran hacha y una daga").Select(w => w.Name));
        Assert.Equal(["Látigo"], Weapons.FindIn("dos latigos").Select(w => w.Name));
        Assert.Equal(["Espada corta", "Arco corto"], Weapons.FindIn("Shortsword, shortbow and 20 arrows").Select(w => w.Name));
        Assert.Empty(Weapons.FindIn("Mochila, cuerda y antorcha"));
        Assert.Empty(Weapons.FindIn(null));
    }

    [Fact]
    public void Attacks_use_the_right_ability_and_proficiency()
    {
        // Bram: level 5 (proficiency +3), FUE 16, DES 13.
        var bram = Bram with { Equipment = "Espada larga, ballesta ligera" };
        var attacks = bram.Attacks();
        Assert.Equal(6, attacks[0].AttackBonus);
        Assert.Equal(new DiceExpression(1, 8, 3), attacks[0].Damage);
        Assert.Equal("cortante", attacks[0].DamageType);
        Assert.Equal(4, attacks[1].AttackBonus);
        Assert.Contains("Distancia 80/320", attacks[1].Notes);

        // Finesse takes the better of FUE and DES; a wizard is not trained with a longsword.
        var rogue = Bram with { Class = "rogue", Abilities = new AbilityScores(8, 16, 12, 12, 10, 14), Equipment = "estoque" };
        Assert.Equal(3 + 3, rogue.Attacks().Single().AttackBonus);
        var wizard = Bram with { Class = "wizard", Equipment = "espada larga" };
        Assert.Equal(3, wizard.Attacks().Single().AttackBonus);
        Assert.Contains("sin competencia", wizard.Attacks().Single().Notes);
        var elf = wizard with { Race = "elf" };
        Assert.Equal(6, elf.Attacks().Single().AttackBonus);
    }

    [Fact]
    public void Old_characters_load_with_blank_new_fields_and_full_health()
    {
        var json = """{"Name":"Ilse","Race":"dwarf","Class":"cleric","MaxHitPoints":10}""";

        var ilse = JsonSerializer.Deserialize<Character>(json, JsonCampaignStore.JsonOptions)!;

        Assert.Equal("", ilse.Alignment);
        Assert.Equal("", ilse.Ideals);
        Assert.Equal(Coins.None, ilse.Coins);
        Assert.Null(ilse.CurrentHitPoints);
        Assert.Equal(10, ilse.HitPoints);
        Assert.False(ilse.Inspiration);
        Assert.DoesNotContain("\"HitPoints\"", JsonSerializer.Serialize(ilse, JsonCampaignStore.JsonOptions));
    }

    [Fact]
    public void The_generator_asks_for_and_reads_the_new_fields()
    {
        var schema = CharacterPrompt.Schema();
        Assert.Contains("\"alignment\"", schema);
        Assert.Contains("\"flaws\"", schema);

        var request = new CharacterRequest(Settings(), "", CharacterController.Player, []);
        var full = CharacterPrompt.Parse("""{"name":"Ilse","race":"dwarf","class":"cleric","background":"Acólita","abilities":{"strength":14,"dexterity":8,"constitution":16,"intelligence":10,"wisdom":17,"charisma":12},"armor_class":18,"skills":["medicine"],"equipment":"Maza","backstory":"","alignment":"lawful-good","personality_traits":"Cita escrituras.","ideals":"Fe.","bonds":"Su templo.","flaws":"Terca.","extra":1}""", request);
        Assert.Equal("lawful-good", full.Alignment);
        Assert.Equal("Fe.", full.Ideals);
        Assert.Contains("Visión en la oscuridad", full.Features);

        var older = CharacterPrompt.Parse("""{"name":"Ilse","race":"dwarf","class":"cleric","abilities":{"strength":14,"dexterity":8,"constitution":16,"intelligence":10,"wisdom":17,"charisma":12},"alignment":"muy bueno"}""", request);
        Assert.Equal("", older.Alignment);
        Assert.Equal("", older.Flaws);
    }

    [Fact]
    public void The_party_prompt_includes_alignment_and_personality()
    {
        var text = SystemPromptBuilder.DescribeCharacter(Bram with { Alignment = "neutral-good", Ideals = "Responsabilidad.", Features = "Uno.\nDos." });

        Assert.Contains("- Alignment: neutral-good", text);
        Assert.Contains("- Ideals: Responsabilidad.", text);
        Assert.Contains("- Features: Uno. Dos.", text);
        Assert.DoesNotContain("Flaws", text);
    }

    [Fact]
    public void Damage_takes_temporary_points_first_and_healing_resets_death_saves()
    {
        var changes = new List<Character>();
        var sheet = new CharacterSheetViewModel(Bram with { TemporaryHitPoints = 5 }, changes.Add) { Amount = 8 };

        sheet.DamageCommand.Execute(null);
        Assert.Equal(0, sheet.TemporaryHitPoints);
        Assert.Equal(41, sheet.HitPoints);

        sheet.Amount = 100;
        sheet.DamageCommand.Execute(null);
        Assert.Equal(0, sheet.HitPoints);
        Assert.True(sheet.IsDown);
        sheet.MarkDeathFailureCommand.Execute(null);
        sheet.MarkDeathSuccessCommand.Execute(null);
        Assert.Equal(1, sheet.DeathSaveFailures);

        sheet.Amount = 3;
        sheet.HealCommand.Execute(null);
        Assert.Equal(3, sheet.HitPoints);
        Assert.Equal(0, sheet.DeathSaveFailures);
        Assert.Equal(0, sheet.DeathSaveSuccesses);
        Assert.Equal("3 / 44", sheet.HitPointsText);

        sheet.Amount = 100;
        sheet.HealCommand.Execute(null);
        // Full health is stored as "no current hit points", like an untouched sheet.
        Assert.Null(sheet.Character.CurrentHitPoints);
        Assert.Equal(sheet.Character, changes[^1]);
    }

    [Fact]
    public void A_long_rest_restores_the_sheet()
    {
        var sheet = new CharacterSheetViewModel(Bram with { CurrentHitPoints = 4, HitDiceUsed = 4, TemporaryHitPoints = 2 });
        Assert.Equal("1 de 5d10", sheet.HitDiceText);

        sheet.SpendHitDieCommand.Execute(null);
        sheet.SpendHitDieCommand.Execute(null);
        Assert.Equal("0 de 5d10", sheet.HitDiceText);

        sheet.LongRestCommand.Execute(null);
        Assert.Equal(44, sheet.HitPoints);
        Assert.Equal(0, sheet.TemporaryHitPoints);
        Assert.Equal("2 de 5d10", sheet.HitDiceText);
    }

    [Fact]
    public void The_sheet_lists_rolls_like_the_paper_one()
    {
        var sheet = new CharacterSheetViewModel(Bram with { Alignment = "neutral-good", Experience = 6500, Coins = new Coins(Gold: 10) });

        Assert.Equal("Guerrero 5", sheet.ClassAndLevel);
        Assert.Equal("Neutral bueno", sheet.AlignmentName);
        Assert.Equal("6500 / 14000", sheet.ExperienceText);
        Assert.Equal("+3", sheet.Abilities[0].ModifierText);
        Assert.Equal("Fuerza", sheet.Abilities[0].Name);
        Assert.Equal("Acrobacias", sheet.Skills[0].Name);
        Assert.Equal("DES", sheet.Skills[0].Detail);
        Assert.Equal(14, sheet.PassivePerception);
        Assert.Equal("+1", sheet.Initiative.ModifierText);
        Assert.Equal("1d10+2", sheet.HitDie.DiceText);
        Assert.Equal("Espada larga", sheet.Attacks.Single().Name);
        Assert.Equal("1d8+3 cortante", sheet.Attacks.Single().DamageText);
        Assert.Equal("Bram, ataque con espada larga", sheet.Attacks.Single().Hit.Label);
        Assert.Equal("10", sheet.Coins.Single(c => c.Label == "PO").Value);
    }

    [Fact]
    public async Task Sheet_changes_in_play_are_saved_with_the_campaign()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(Bram);
        var saved = new List<int>();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), new DiceRoller(_ => 10), _ => Task.CompletedTask,
            c => { saved.Add(c.Party[0].HitPoints); return Task.CompletedTask; });
        Assert.Empty(saved);

        chat.SelectedMember!.Amount = 4;
        chat.SelectedMember.DamageCommand.Execute(null);
        await Task.Yield();

        Assert.Equal(40, campaign.Party[0].HitPoints);
        Assert.Equal([40], saved);

        chat.OpenSheetCommand.Execute(null);
        Assert.True(chat.IsSheetOpen);
        await chat.RollFromSheetCommand.ExecuteAsync(chat.SelectedMember.Attacks.Single().Hit);
        Assert.Equal("🎲 Bram, ataque con espada larga: d20+6 = 16 (10+6)", chat.Input);
    }

    [Fact]
    public void Party_hit_points_follow_the_combat_board()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(Bram);
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("""
            ¡Emboscada!
            ```board
            {"map":{"width":8,"height":8},"tokens":[{"id":"bram","name":"Bram","side":"party","pos":"B2","hp":30,"max_hp":44},{"id":"g1","name":"Goblin","side":"enemy","pos":"E5","hp":7,"max_hp":7}]}
            ```
            """)] });

        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null));

        Assert.Equal(30, chat.SelectedMember!.HitPoints);
    }

    [Fact]
    public void Creation_goes_step_by_step_and_the_rail_shows_what_was_chosen()
    {
        var editor = Editor();
        Assert.Equal(CreationStepKind.Idea, editor.CurrentStep.Kind);
        Assert.True(editor.IsFirstStep);
        Assert.Equal("Siguiente: Raza", editor.NextStepLabel);

        editor.Name = "Bram";
        editor.NextStepCommand.Execute(null);
        editor.PickRaceCommand.Execute(editor.RaceOptions.First(r => r.Value == "dwarf"));
        editor.NextStepCommand.Execute(null);

        Assert.Equal(CreationStepKind.Class, editor.CurrentStep.Kind);
        Assert.True(editor.Steps[0].IsDone);
        Assert.True(editor.Steps[2].IsCurrent);
        Assert.Equal("Bram", editor.Steps[0].Summary);
        Assert.Equal("Enano", editor.Steps[1].Summary);
        Assert.Equal(25, editor.Preview.Speed);
        Assert.Contains("Resistencia enana", editor.Features);

        editor.PreviousStepCommand.Execute(null);
        Assert.Equal(CreationStepKind.Race, editor.CurrentStep.Kind);
        editor.GoToStepCommand.Execute(editor.Steps[^1]);
        Assert.True(editor.IsLastStep);
        Assert.Contains(editor.Problems, p => p.Contains("habilidades"));
    }

    [Fact]
    public void Racial_bonuses_move_with_the_race_and_swaps_trade_scores()
    {
        var editor = Editor();
        var str = editor.Abilities.First(a => a.Ability == Ability.Strength);
        var con = editor.Abilities.First(a => a.Ability == Ability.Constitution);
        Assert.True(str.IsKey);
        Assert.Equal("+1 raza = 16", str.BonusText);

        editor.Race = editor.RaceOptions.First(r => r.Value == "dwarf");
        Assert.Equal(15, str.Score);
        Assert.Equal(16, con.Score);

        editor.SwapCommand.Execute(str);
        Assert.True(str.IsSwapSource);
        editor.SwapCommand.Execute(con);
        Assert.False(str.IsSwapSource);
        Assert.Equal(14, str.Score);
        Assert.Equal(17, con.Score);
        Assert.Equal(17, editor.Preview.Abilities.First(a => a.Short == "CON").Score);
    }

    [Fact]
    public void Features_follow_the_class_until_edited()
    {
        var editor = Editor();
        editor.Class = editor.ClassOptions.First(c => c.Value == "rogue");
        Assert.Contains("Ataque furtivo", editor.Features);

        editor.Features = "Mis rasgos";
        editor.Class = editor.ClassOptions.First(c => c.Value == "wizard");
        Assert.Equal("Mis rasgos", editor.Features);

        editor.ResetFeaturesCommand.Execute(null);
        Assert.Contains("Recuperación arcana", editor.Features);
    }

    [Fact]
    public void The_editor_writes_the_new_fields_and_reads_them_back()
    {
        var editor = Editor();
        editor.Name = "Ilse";
        editor.Alignment = Srd5e.Alignments[0];
        editor.Ideals = "Fe.";
        editor.Gold = 15;
        editor.Equipment = "Maza";
        editor.PickBackgroundCommand.Execute("Acólito");

        var ilse = editor.ToCharacter();
        Assert.Equal("lawful-good", ilse.Alignment);
        Assert.Equal("Fe.", ilse.Ideals);
        Assert.Equal(15, ilse.Coins.Gold);
        Assert.Equal("Acólito", ilse.Background);
        Assert.Equal("Maza", editor.DetectedAttacks.Single().Name);

        var other = Editor();
        other.Load(Bram with { Race = "half-elf", Abilities = new AbilityScores(16, 13, 15, 10, 12, 10) });
        Assert.Equal(new AbilityScores(16, 13, 15, 10, 12, 10), other.ToCharacter().Abilities);
        Assert.Equal(8, other.Abilities.First(a => a.Ability == Ability.Charisma).BaseScore);
    }

    [Fact]
    public void The_party_step_edits_one_character_at_a_time()
    {
        var vm = new NewCampaignViewModel(new InMemoryCampaignStore(), new CampaignFactory(TestData.Content, new InMemorySettingsStore(), "srd"),
            new FakeGenerators(), new DiceRoller(), _ => Task.CompletedTask, () => { }) { Name = "Niebla", PartySize = 2 };

        vm.NextCommand.Execute(null);
        Assert.Same(vm.Party[0], vm.SelectedMember);
        Assert.True(vm.HasNextMember);

        vm.NextMemberCommand.Execute(null);
        Assert.Same(vm.Party[1], vm.SelectedMember);
        Assert.False(vm.HasNextMember);
        Assert.Equal("2 · Sin nombre", vm.Party[1].TabLabel);
    }

    [Fact]
    public void Picking_a_theme_previews_it_and_cancel_puts_back_the_saved_one()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var applied = new List<string>();
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add);
        Assert.Equal(UiThemes.DefaultId, vm.Theme.Id);

        vm.Theme = UiThemes.ById("neon");
        vm.CancelCommand.Execute(null);
        Assert.Equal(["neon", "taberna"], applied);
        Assert.Equal("taberna", store.Load().Theme);

        var again = new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add) { Theme = UiThemes.ById("pergamino") };
        again.SaveCommand.Execute(null);
        Assert.Equal("pergamino", store.Load().Theme);
        Assert.Equal("taberna", UiThemes.ById("no-existe").Id);
        Assert.Equal(5, UiThemes.All.Select(t => t.Id).Distinct().Count());
    }
}
