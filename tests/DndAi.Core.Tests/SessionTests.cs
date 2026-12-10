using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using DndAi.Core.Story;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>«Previamente en…», ending a session, rests, and the quick game.</summary>
public sealed class SessionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-sessions-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static Campaign Started()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("kickoff", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("La niebla cubre el valle.")] });
        return campaign;
    }

    [Fact]
    public void The_recap_is_the_last_session_entry_or_else_where_the_game_stands()
    {
        Assert.Equal("Sesión 2\n- Cruzaron el puente.", PreviouslyOn.Text("## Sesión 1\n- Llegaron.\n\n## Sesión 2\r\n- Cruzaron el puente.\n", "Estado"));
        Assert.Equal("En la posada.\n- Misión: el molino.", PreviouslyOn.Text("", "# Estado\nEn la posada.\n- Misión: el molino."));
        Assert.Equal("Una entrada sin título.", PreviouslyOn.Text("Una entrada sin título.", ""));
        Assert.Null(PreviouslyOn.Text(" \n", ""));
        var long_ = PreviouslyOn.Text("## Sesión 9\n" + string.Join("\n", Enumerable.Repeat("- Pasó algo bastante largo de contar.", 80)), "")!;
        Assert.True(long_.Length <= PreviouslyOn.MaxLength + 1);
        Assert.EndsWith("…", long_);
    }

    [Fact]
    public async Task A_campaign_opened_again_shows_previously_on_until_the_player_plays()
    {
        var store = new NotebookStore(_root);
        var campaign = Started();
        store.AppendSession(campaign.Id, "## Sesión 1\n- El grupo llegó a Brezal.");
        var speaker = new RecordingSpeaker();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new EndingDm()), notebook: store,
            narrator: new NarratorViewModel(speaker, () => new AppSettings { VoiceEnabled = false }));

        Assert.True(chat.HasRecap);
        Assert.Equal("Sesión 1\n- El grupo llegó a Brezal.", chat.Recap);
        Assert.Equal("Previamente en «La cripta»", chat.RecapTitle);
        // Read aloud on request, even with the replies not read.
        await chat.ListenRecapCommand.ExecuteAsync(null);
        Assert.StartsWith("Previamente en «La cripta».", speaker.Texts[0]);

        chat.Input = "Seguimos.";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.False(chat.HasRecap);

        // A new campaign has nothing to recap, and a notebook without sessions or state shows nothing.
        Assert.False(new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => null), notebook: store).HasRecap);
        Assert.False(new ChatViewModel(Started(), new FakeDmFactory(() => null), notebook: store).HasRecap);
    }

    [Fact]
    public async Task Ending_the_session_asks_the_dm_to_close_and_its_entry_is_the_next_recap()
    {
        var store = new NotebookStore(_root);
        var campaign = Started();
        var dm = new EndingDm();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), notebook: store);
        Assert.True(chat.EndSessionCommand.CanExecute(null));

        await chat.EndSessionCommand.ExecuteAsync(null);

        Assert.Equal(ChatViewModel.EndSessionText, dm.Texts[^1]);
        Assert.Contains(ChatViewModel.EndSessionNote, dm.Notes[^1]);
        Assert.Contains("## Sesión 1", store.Read(campaign.Id, NotebookSection.Sessions));
        chat.Input = "Y al otro día...";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.DoesNotContain(ChatViewModel.EndSessionNote, dm.Notes[^1]);

        var reopened = new ChatViewModel(campaign, new FakeDmFactory(() => null), notebook: store);
        Assert.StartsWith("Sesión 1", reopened.Recap);
        // What the player wrote goes with it, and nothing ends a campaign that has not started.
        Assert.False(new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => dm)).EndSessionCommand.CanExecute(null));
    }

    [Fact]
    public async Task Rests_put_the_hit_die_in_the_tray_and_the_rest_in_the_message()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Tob", Controller = CharacterController.Claude });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), new DiceRoller(_ => 7), delay: _ => Task.CompletedTask);

        chat.ShortRestCommand.Execute(null);
        Assert.Equal("Bram hace un descanso corto y gasta un dado de golpe.", chat.Input);
        Assert.Equal("Dado de golpe de Bram", chat.Dice.Label);
        Assert.Equal(new DiceExpression(1, 10, 2), chat.Dice.Expression);
        await chat.Dice.RollCommand.ExecuteAsync(null);
        Assert.Contains("Dado de golpe de Bram", chat.Input.Split('\n')[^1]);

        chat.Input = "";
        chat.LongRestCommand.Execute(null);
        Assert.Equal("Bram hace un descanso largo.", chat.Input);

        // Without hit dice left there is nothing to roll; a companion rests with the party.
        chat.Party[0].Update(chat.Party[0].Character with { HitDiceUsed = 5 });
        chat.Input = "";
        chat.ShortRestCommand.Execute(null);
        Assert.Equal("Bram hace un descanso corto (no le quedan dados de golpe).", chat.Input);
        chat.SelectedMember = chat.Party[1];
        chat.Input = "";
        chat.LongRestCommand.Execute(null);
        Assert.Equal("", chat.Input);
        Assert.Contains("lo lleva el DM", chat.Status);
    }

    [Fact]
    public void A_long_rest_at_a_table_a_person_runs_restores_the_sheets_and_stays()
    {
        var campaign = HumanCampaign();
        campaign.Party[0] = campaign.Party[0] with { CurrentHitPoints = 20, TemporaryHitPoints = 5, HitDiceUsed = 4, DeathSaveFailures = 1 };
        var table = new DmTableViewModel(campaign, new DiceRoller(_ => 12), _ => Task.CompletedTask, save: _ => Task.CompletedTask);

        table.LongRestCommand.Execute(null);

        var bram = table.Party[0].Character;
        Assert.Equal((44, 0, 2, 0), (bram.HitPoints, bram.TemporaryHitPoints, bram.HitDiceUsed, bram.DeathSaveFailures));
        Assert.Contains(campaign.Table, m => m.Text == "🛏 El grupo hace un descanso largo.");
        Assert.Contains(campaign.Table, m => m.Kind == TableMessageKind.Sheet && m.Sheet!.Name == "Bram");
        // Lira was rested already: nothing to log for her.
        Assert.DoesNotContain(campaign.Table, m => m.Kind == TableMessageKind.Sheet && m.Sheet!.Name == "Lira");

        var again = new DmTableViewModel(campaign);
        Assert.Equal(44, again.Party[0].Character.HitPoints);
        Assert.Equal(new SheetChange("Lira") { HitPoints = 44, TemporaryHitPoints = 0, HitDiceUsed = 0, DeathSaveSuccesses = 0, DeathSaveFailures = 0 },
            DmTableViewModel.LongRestChange(campaign.Party[1]));
    }

    [Fact]
    public async Task The_sessions_summary_can_go_to_the_notebook()
    {
        var store = new NotebookStore(_root);
        var campaign = HumanCampaign();
        var table = new DmTableViewModel(campaign, new DiceRoller(_ => 12), _ => Task.CompletedTask, save: _ => Task.CompletedTask,
            assistant: (_, _) => Task.FromResult("Cruzaron el puente y encontraron la cueva."), notebook: store);
        table.SelectedTopic = table.AssistantTopics.Single(t => t.Topic == AssistantTopic.Summary);
        await table.AskCommand.ExecuteAsync(null);
        Assert.True(table.IsSummaryAnswer);

        table.SaveSummaryCommand.Execute(null);

        var log = store.Read(campaign.Id, NotebookSection.Sessions);
        Assert.StartsWith("## Resumen de la sesión del", log);
        Assert.Contains("Cruzaron el puente y encontraron la cueva.", log);
        Assert.Contains("Sesiones", table.AssistantStatus);
        // Another kind of answer is not a summary.
        table.SelectedTopic = table.AssistantTopics.Single(t => t.Topic == AssistantTopic.Rules);
        table.Question = "¿Cobertura?";
        await table.AskCommand.ExecuteAsync(null);
        Assert.False(table.IsSummaryAnswer);
    }

    [Fact]
    public void The_quick_game_heroes_are_ready_level_3_characters_of_the_2024_rules()
    {
        var heroes = QuickGame.Heroes;
        Assert.Equal(["fighter", "rogue", "wizard", "cleric"], heroes.Select(h => h.Character.Class));
        foreach (var hero in heroes)
        {
            var c = hero.Character;
            Assert.Equal(3, c.Level);
            Assert.True(c.Coins.Gold > 0, c.Name);
            Assert.NotEmpty(c.Equipment);
            Assert.NotEmpty(c.Backstory);
            Assert.NotEmpty(c.Features);
            Assert.Equal(Srd5e.SuggestedHitPoints(c.Class, 3, c.Abilities.Constitution, c.Subclass, QuickGame.Edition, c.Race, c.Background), c.MaxHitPoints);
            var spells = SrdSpells.Cantrips(c.Class, 3) + SrdSpells.SpellsToPick(c.Class, 3, c.Abilities, QuickGame.Edition);
            Assert.Equal(spells, c.Spells.Count);
        }
        var (tavi, ilo, sereth, dalla) = (heroes[0].Character, heroes[1].Character, heroes[2].Character, heroes[3].Character);
        // Chain mail; leather and Dexterity; no armor; chain shirt and shield.
        Assert.Equal((16, 14, 12, 15), (tavi.ArmorClass, ilo.ArmorClass, sereth.ArmorClass, dalla.ArmorClass));
        Assert.Equal(17, tavi.Abilities.Strength);
        Assert.Equal("Soldado", tavi.Background);
        Assert.Contains("stealth", ilo.SkillProficiencies);
        Assert.Equal(2, ilo.Expertise.Count);
        Assert.Contains("Fire Bolt", sereth.Spells);
    }

    [Fact]
    public async Task The_quick_game_makes_a_heroic_one_shot_and_opens_it()
    {
        var factory = new CampaignFactory(TestData.Content, new InMemorySettingsStore(), RulesFolders.Under("data"));
        Campaign? started = null;
        var back = false;
        var page = new QuickGameViewModel(factory, c => { started = c; return Task.CompletedTask; }, () => back = true, pick: _ => 1);
        Assert.Equal(QuickGame.Hooks[1], page.Hook);
        page.Hero = page.Heroes[1];

        await page.StartCommand.ExecuteAsync(null);

        var campaign = started!;
        Assert.Equal("Partida rápida: El faro apagado", campaign.Settings.Name);
        Assert.Equal((CampaignLength.OneShot, 3, RulesEdition.Revised2024, CampaignTone.Heroic, DmKind.Claude, 4),
            (campaign.Settings.Length, campaign.Settings.StartingLevel, campaign.Settings.Edition, campaign.Settings.Tone, campaign.Settings.Dm, campaign.Settings.PartySize));
        Assert.Contains("faro de Punta Gris", campaign.Settings.Premise);
        Assert.Equal(["Ilo Brezal", "Tavi Roca", "Sereth Vaun", "Dalla Piedrahonda"], campaign.Party.Select(c => c.Name));
        Assert.Equal(CharacterController.Player, campaign.Party[0].Controller);
        Assert.All(campaign.Party.Skip(1), c => Assert.Equal(CharacterController.Claude, c.Controller));
        Assert.Contains("Ilo Brezal", campaign.SystemPrompt);
        Assert.Empty(campaign.Settings.Validate());

        // Alone, and with the DM's choice of story.
        page.WithCompanions = false;
        page.Hook = QuickGame.Hooks[^1];
        await page.StartCommand.ExecuteAsync(null);
        Assert.Equal(("Partida rápida", "", 1), (started!.Settings.Name, started.Settings.Premise, started.Party.Count));
        page.BackCommand.Execute(null);
        Assert.True(back);
    }

    private static Campaign HumanCampaign()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "Mina perdida", StartingLevel = 5, Dm = DmKind.Human },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        return campaign;
    }

    private sealed class RecordingSpeaker : ISpeaker
    {
        public List<string> Texts { get; } = [];

        public IReadOnlyList<VoiceInfo> Voices => [];

        public Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public async Task SpeakLinesAsync(IAsyncEnumerable<SpeechLine> lines, double rate, Action<int>? onLine, CancellationToken cancellationToken = default)
        {
            await foreach (var line in lines.WithCancellation(cancellationToken))
                Texts.Add(line.Text);
        }
    }

    /// <summary>Closes the session with a notebook entry when the app note asks for it.</summary>
    private sealed class EndingDm : IDungeonMaster
    {
        public List<string> Texts { get; } = [];

        public List<string> Notes { get; } = [];

        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer("Empieza.");

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default)
        {
            Texts.Add(text);
            Notes.Add(appNote ?? "");
            return Answer(appNote?.Contains("end today's session") == true
                ? "El fuego se apaga y todos duermen.\n```notebook\n{\"session\": \"## Sesión 1\\n- Llegaron a la cueva.\"}\n```"
                : "Amanece.");
        }

        private static Task<DmTurnResult> Answer(string text) => Task.FromResult(new DmTurnResult(text, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
