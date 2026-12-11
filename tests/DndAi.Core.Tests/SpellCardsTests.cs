using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dm;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class SpellCardsTests
{
    [Fact]
    public void The_srd_spells_are_read_with_their_header_and_text_in_both_editions()
    {
        var arrow = SpellTexts.Find("Acid Arrow", RulesEdition.Classic2014)!;
        Assert.Equal("2nd-level evocation", arrow.Kind);
        Assert.Equal("1 action", arrow.CastingTime);
        Assert.Equal("90 feet", arrow.Range);
        Assert.StartsWith("V, S, M (powdered rhubarb leaf", arrow.Components);
        Assert.Equal("Instantaneous", arrow.Duration);
        Assert.Contains("4d4 acid damage", arrow.Description);
        // The emphasis marks go; "At Higher Levels" stays as words.
        Assert.Contains("At Higher Levels.", arrow.Description);
        Assert.DoesNotContain("*", arrow.Description);

        var aid = SpellTexts.Find("Aid", RulesEdition.Revised2024)!;
        Assert.Equal("Level 2 Abjuration (Bard, Cleric, Druid, Paladin, Ranger)", aid.Kind);
        Assert.Equal("Action", aid.CastingTime);
        Assert.Equal("30 feet", aid.Range);
        Assert.Equal("8 hours", aid.Duration);
        Assert.Contains("Hit Point maximum", aid.Description);
        Assert.Contains("Using a Higher-Level Spell Slot.", aid.Description);

        // A Spanish name finds it too, and each edition reads its own text.
        Assert.Equal("Aid", SpellTexts.Find("Ayuda", RulesEdition.Classic2014)!.Name);
        Assert.NotEqual(SpellTexts.Find("Aid", RulesEdition.Classic2014)!.Description, aid.Description);
        Assert.Null(SpellTexts.Find("Rayo de Bigby", RulesEdition.Revised2024));
    }

    [Fact]
    public void Every_spell_the_sheets_can_hold_has_its_card_and_no_markdown_is_left()
    {
        foreach (var edition in new[] { RulesEdition.Classic2014, RulesEdition.Revised2024 })
        {
            var texts = SpellTexts.For(edition);
            Assert.True(texts.Count > 300, $"{edition}: {texts.Count}");
            var missing = SrdSpells.For(edition).Where(s => !texts.Any(t => t.Name.Equals(s.Name, StringComparison.OrdinalIgnoreCase))).Select(s => s.Name).ToList();
            Assert.True(missing.Count == 0, $"{edition}: {string.Join(", ", missing)}");
            Assert.All(texts, t =>
            {
                Assert.True(t.Description.Length > 20, t.Name);
                Assert.DoesNotContain("**", t.Description);
                Assert.DoesNotContain("#", t.Description);
                Assert.False(string.IsNullOrWhiteSpace(t.Range) || string.IsNullOrWhiteSpace(t.Duration), t.Name);
            });
        }
    }

    [Fact]
    public void The_chapter_reads_the_same_with_windows_line_ends()
    {
        const string Chapter = "#### Light\n\n*Evocation cantrip*\n\n**Casting Time:** 1 action\n\n**Range:** Touch\n\n**Components:** V, M (a firefly)\n\n" +
            "**Duration:** 1 hour\n\nYou touch one object.\n\n* First point\n* Second point\n\n\n\n***At Higher Levels.*** More.\n\n#### Not a spell\n\nText.\n";
        var unix = Assert.Single(SpellTexts.Read(Chapter));
        var windows = Assert.Single(SpellTexts.Read(Chapter.Replace("\n", "\r\n")));
        Assert.Equal(unix, windows);
        Assert.Equal("You touch one object.\n\n• First point\n• Second point\n\nAt Higher Levels. More.", unix.Description);
    }

    [Theory]
    [InlineData("1 action", "1 acción")]
    [InlineData("Action", "1 acción")]
    [InlineData("Bonus Action", "1 acción adicional")]
    [InlineData("1 bonus action", "1 acción adicional")]
    [InlineData("10 minutes", "10 minutos")]
    [InlineData("1 minute or Ritual", "1 minuto o ritual")]
    [InlineData("60 feet", "60 pies")]
    [InlineData("1 mile", "1 milla")]
    [InlineData("Self (15-foot cone)", "Personal (cono de 15 pies)")]
    [InlineData("Self (10-foot-radius sphere)", "Personal (esfera de 10 pies de radio)")]
    [InlineData("Touch", "Toque")]
    [InlineData("Concentration, up to 1 minute", "Concentración, hasta 1 minuto")]
    [InlineData("Up to 8 hours", "Hasta 8 horas")]
    [InlineData("Instantaneous", "Instantánea")]
    [InlineData("Until dispelled", "Hasta que se disipe")]
    [InlineData("1 reaction, which you take when you are hit", "1 reaction, which you take when you are hit")]
    public void The_usual_header_words_have_their_spanish(string english, string spanish) =>
        Assert.Equal(spanish, SpellTexts.Spanish(english));

    private static string Answer(SpellText spell, string? text = null, string? range = "27 metros") => JsonSerializer.Serialize(new
    {
        name = "Flecha ácida",
        castingTime = "1 acción",
        range,
        components = "V, S, M (hoja de ruibarbo en polvo y el estómago de una víbora)",
        duration = "Instantánea",
        text = text ?? "Una flecha verde vuela hacia un objetivo: 4d4 de daño de ácido al impactar y 2d4 al final de su siguiente turno.\n\n" +
            "En niveles superiores. El daño aumenta en 1d4 por cada nivel de espacio por encima de 2.º.",
    });

    [Fact]
    public void A_translation_keeps_every_die_and_every_field_or_it_is_not_kept()
    {
        var arrow = SpellTexts.Find("Acid Arrow", RulesEdition.Classic2014)!;
        var read = SpellTranslator.Read("Acá va:\n" + Answer(arrow) + "\nListo.", arrow)!;
        Assert.Equal("1 acción", read.CastingTime);
        Assert.Equal("Instantánea", read.Duration);
        Assert.Contains("4d4 de daño de ácido", read.Text);

        Assert.Null(SpellTranslator.Read(Answer(arrow, text: "Una flecha verde hace 4d4 de daño de ácido."), arrow));
        Assert.Null(SpellTranslator.Read(Answer(arrow, range: null), arrow));
        Assert.Null(SpellTranslator.Read("No sé.", arrow));
        Assert.Null(SpellTranslator.Read("{ roto", arrow));
    }

    private sealed class FakeClaude
    {
        public List<AssistantRequest> Requests { get; } = [];

        public Func<AssistantRequest, string> Reply { get; set; } = _ => "";

        public TaskCompletionSource? Gate { get; set; }

        public async Task<string> AskAsync(AssistantRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Gate is not null)
                await Gate.Task;
            return Reply(request);
        }
    }

    [Fact]
    public async Task A_spell_is_asked_once_and_kept_on_this_pc()
    {
        var arrow = SpellTexts.Find("Acid Arrow", RulesEdition.Classic2014)!;
        var claude = new FakeClaude { Reply = _ => Answer(arrow), Gate = new TaskCompletionSource() };
        var folder = Path.Combine(Path.GetTempPath(), "dndai-conjuros-" + Guid.NewGuid().ToString("N"));
        var translator = new SpellTranslator(claude.AskAsync, new SpellTranslationStore(folder));

        // Two cards opened at once wait for the same answer.
        var first = translator.TranslateAsync(arrow, RulesEdition.Classic2014);
        var second = translator.TranslateAsync(arrow, RulesEdition.Classic2014);
        claude.Gate.SetResult();
        Assert.Same(await first, await second);
        var asked = Assert.Single(claude.Requests);
        Assert.Equal(AssistantTopic.TranslateSpell, asked.Topic);
        Assert.False(asked.ForDm);
        Assert.Contains("rhubarb", asked.Reference);
        Assert.Contains("4d4 acid damage", asked.Reference);

        // The next session reads it from the disk.
        var next = new SpellTranslator(new FakeClaude().AskAsync, new SpellTranslationStore(folder));
        Assert.Equal("Instantánea", next.Known(arrow, RulesEdition.Classic2014)!.Duration);
        Assert.Equal("Instantánea", (await next.TranslateAsync(arrow, RulesEdition.Classic2014))!.Duration);
        Assert.True(File.Exists(Path.Combine(folder, SpellTranslationStore.FileName)));
        Directory.Delete(folder, true);
    }

    [Fact]
    public void The_translation_prompt_asks_for_the_same_keys_in_spanish()
    {
        var prompt = AssistantPrompt.SystemPrompt(AssistantTopic.TranslateSpell, forDm: false);
        Assert.Contains("castingTime", prompt);
        Assert.Contains("\"pies\"", prompt);
        Assert.Contains("only help with the game", prompt);
        // No books and no rule citations for a translation.
        Assert.DoesNotContain("```rules", prompt);
    }

    private static Character Wizard() => CharacterTests.Bram() with
    {
        Class = "wizard",
        Spells = ["Fire Bolt", "Light", "Magic Missile", "Shield", "Hechizo de mi abuela"],
    };

    [Fact]
    public void The_sheet_lists_the_spells_by_level_each_one_a_link()
    {
        var sheet = new CharacterSheetViewModel(Wizard());
        Assert.StartsWith("CD ", sheet.SpellcastingLine);
        Assert.Equal(["Trucos", "1.º", "Otros"], sheet.SpellBook.Select(g => g.Label));
        var cantrips = sheet.SpellBook[0].Spells;
        Assert.Equal("Light", cantrips.Last().Name);
        Assert.EndsWith(",", cantrips[0].Display);
        Assert.False(cantrips.Last().Display.EndsWith(','));
        Assert.Equal("Hechizo de mi abuela", sheet.SpellBook[2].Spells.Single().Display);
        // The lobby page keeps its lines.
        Assert.Equal(sheet.Spells.Count, sheet.SpellBook.Count + 1);
        Assert.Null(new CharacterSheetViewModel(CharacterTests.Bram() with { Spells = [] }).SpellcastingLine);
    }

    [Fact]
    public async Task A_card_opens_in_english_with_a_spanish_header_and_turns_spanish_when_claude_answers()
    {
        var arrow = SpellTexts.Find("Acid Arrow", RulesEdition.Classic2014)!;
        var claude = new FakeClaude { Reply = _ => Answer(arrow), Gate = new TaskCompletionSource() };
        var cards = new SpellCardsViewModel { Translator = new SpellTranslator(claude.AskAsync, SpellTranslationStore.InMemory()) };

        cards.OpenCommand.Execute("flecha ácida");
        var card = cards.Card!;
        Assert.Equal("Flecha ácida", card.Title);
        Assert.Equal("Acid Arrow", card.Subtitle);
        Assert.StartsWith("Evocación de 2.º nivel", card.Details);
        Assert.Equal(["Tiempo de lanzamiento: 1 acción", "Alcance: 90 pies", "Duración: Instantánea"],
            card.Lines.Where(l => l.Label != "Componentes").Select(l => $"{l.Label}: {l.Value}"));
        Assert.False(card.InSpanish);
        Assert.Equal(SpellCardsViewModel.Translating, cards.Status);
        Assert.False(cards.CanTranslate);

        claude.Gate.SetResult();
        await WaitFor(() => cards.Card!.InSpanish);
        Assert.Null(cards.Status);
        Assert.Equal("27 metros", cards.Card!.Lines.Single(l => l.Label == "Alcance").Value);
        Assert.Contains("4d4 de daño de ácido", cards.Card.Text);

        // Opened again, it is already in Spanish without asking.
        cards.CloseCommand.Execute(null);
        Assert.Null(cards.Card);
        cards.OpenCommand.Execute("Acid Arrow");
        Assert.True(cards.Card!.InSpanish);
        Assert.Single(claude.Requests);
    }

    [Fact]
    public async Task Without_claude_the_card_stays_in_english_and_offers_to_try_again()
    {
        var cards = new SpellCardsViewModel
        {
            Edition = RulesEdition.Revised2024,
            Translator = new SpellTranslator((_, _) => throw new DmModelException("Claude no está disponible en esta PC."), SpellTranslationStore.InMemory()),
        };
        cards.OpenCommand.Execute("Aid");
        await WaitFor(() => cards.CanTranslate);
        Assert.Equal("Ayuda", cards.Card!.Title);
        Assert.Contains("Hit Point maximum", cards.Card.Text);
        Assert.Contains("no está disponible", cards.Status);

        // After a failure the next card does not ask by itself; the button does.
        cards.OpenCommand.Execute("Light");
        Assert.True(cards.CanTranslate);
        Assert.Null(cards.Status);

        // A spell the SRD lacks says so, with no button.
        cards.OpenCommand.Execute("Hechizo de mi abuela");
        Assert.Equal("Hechizo de mi abuela", cards.Card!.Title);
        Assert.Equal(SpellCardsViewModel.NotInSrd, cards.Card.Text);
        Assert.False(cards.CanTranslate);
        Assert.Empty(cards.Card.Lines);
    }

    [Fact]
    public void Every_screen_opens_the_cards_in_its_campaign_edition()
    {
        var campaign = TestData.NewCampaign();
        campaign.Settings = campaign.Settings with { Edition = RulesEdition.Revised2024 };
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), settings: () => new Settings.AppSettings());
        Assert.Equal(RulesEdition.Revised2024, chat.SpellCards.Edition);
        Assert.IsAssignableFrom<ISpellCardsHost>(chat);
    }

    private sealed class FakeAssistants(FakeClaude claude) : ITableAssistantFactory, ITableAssistant
    {
        public AssistantAvailability CreateAssistant() => new(this, null);

        public Task<string> AskAsync(AssistantRequest request, CancellationToken cancellationToken = default) => claude.AskAsync(request, cancellationToken);
    }

    [Fact]
    public async Task The_app_gives_every_screen_one_translator_that_asks_claude_on_this_pc()
    {
        var root = Path.Combine(Path.GetTempPath(), "dndai-conjuros-main-" + Guid.NewGuid().ToString("N"));
        var arrow = SpellTexts.Find("Acid Arrow", RulesEdition.Classic2014)!;
        var claude = new FakeClaude { Reply = _ => Answer(arrow) };
        var store = new InMemoryCampaignStore();
        var settings = new InMemorySettingsStore();
        var keys = new Settings.ApiKeyProvider(settings, new ReverseProtector(), () => null);
        var main = new MainViewModel(store, new CampaignFactory(TestData.Content, settings, Rules.RulesFolders.Under(root)), settings, keys,
            new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude", assistants: new FakeAssistants(claude),
            spellTranslations: new SpellTranslationStore(Path.Combine(root, "conjuros")));
        await main.InitializeAsync();
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(Wizard());
        await store.SaveAsync(campaign);
        await main.RefreshAsync();
        await main.OpenCampaignCommand.ExecuteAsync(Assert.Single(main.Campaigns));
        var chat = Assert.IsType<ChatViewModel>(main.CurrentPage);

        chat.SpellCards.OpenCommand.Execute("Acid Arrow");
        await WaitFor(() => chat.SpellCards.Card!.InSpanish);
        Assert.Equal(AssistantTopic.TranslateSpell, Assert.Single(claude.Requests).Topic);
        Assert.True(File.Exists(Path.Combine(root, "conjuros", SpellTranslationStore.FileName)));
        Directory.Delete(root, true);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(25);
        Assert.True(condition());
    }
}
