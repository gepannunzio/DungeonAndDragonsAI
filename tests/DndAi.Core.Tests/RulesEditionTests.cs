using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace DndAi.Core.Tests;

public sealed class RulesEditionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-rules-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string Root => Directory.CreateDirectory(_root).FullName;

    private const string Zealot =
        "Path of the Zealot\n\nSome deities inspire their followers to pitch themselves into a ferocious battle fury. " +
        "Divine Fury: while raging, the first creature you hit on each of your turns takes extra damage. ";

    // --- The SRD 5.2 content -------------------------------------------------------------------------------------

    [Fact]
    public void The_2024_srd_ships_every_chapter_with_its_attribution()
    {
        var chapters = TestData.Content.Srd2024Chapters;

        Assert.Equal(26, chapters.Count);
        Assert.Equal("00 legal.md", chapters[0].Key);
        Assert.Contains("System Reference Document 5.2", chapters[0].Value);
        Assert.Contains("Creative Commons Attribution 4.0", chapters[0].Value);
        Assert.Contains(chapters, c => c.Key == "03.05 fighter.md");
        Assert.Equal("13 animals.md", chapters[^1].Key);
        Assert.Same(TestData.Content.SrdChapters, TestData.Content.ChaptersFor(RulesEdition.Classic2014));
        Assert.Same(chapters, TestData.Content.ChaptersFor(RulesEdition.Revised2024));
    }

    [Theory]
    [InlineData("Fireball", "Fireball")]
    [InlineData("Grappled", "Grappled [Condition]")]
    [InlineData("Weapon Mastery", "Level 1: Weapon Mastery")]
    public void The_2024_index_finds_entries(string query, string expectedTitle)
    {
        var index = new SrdIndex(TestData.Content.Srd2024Chapters);

        Assert.Contains(index.Search(query), s => s.Title == expectedTitle);
    }

    [Fact]
    public void Both_srds_are_written_to_their_folders_and_kept_in_sync()
    {
        var folders = RulesFolders.Under(Root).EnsureWritten(TestData.Content);

        Assert.Equal(17, Directory.GetFiles(folders.Srd2014, "*.md").Length);
        Assert.Equal(26, Directory.GetFiles(folders.Srd2024, "*.md").Length);
        Assert.True(Directory.Exists(folders.Manuals));
        Assert.Equal(folders.Srd2014, folders.For(RulesEdition.Classic2014));
        Assert.Equal(folders.Rules2024, folders.For(RulesEdition.Revised2024));
        Assert.StartsWith(folders.Rules2024, folders.Srd2024);
        Assert.StartsWith(folders.Rules2024, folders.Manuals);

        var file = Path.Combine(folders.Srd2024, "07 spells.md");
        File.WriteAllText(file, "tampered");
        folders.EnsureWritten(TestData.Content);
        Assert.Contains("Fireball", File.ReadAllText(file));
    }

    // --- Campaigns -----------------------------------------------------------------------------------------------

    [Fact]
    public void Campaigns_saved_before_the_choice_play_by_2014()
    {
        var old = JsonSerializer.Deserialize<Campaign>("""{"Settings":{"Name":"Vieja"},"SystemPrompt":"P"}""", JsonCampaignStore.JsonOptions)!;

        Assert.Equal(RulesEdition.Classic2014, old.Settings.Edition);
    }

    [Fact]
    public void The_edition_survives_a_save()
    {
        var campaign = TestData.NewCampaign();
        campaign = new Campaign { Settings = campaign.Settings with { Edition = RulesEdition.Revised2024 }, SystemPrompt = "P" };

        var json = JsonSerializer.Serialize(campaign, JsonCampaignStore.JsonOptions);
        var back = JsonSerializer.Deserialize<Campaign>(json, JsonCampaignStore.JsonOptions)!;

        Assert.Equal(RulesEdition.Revised2024, back.Settings.Edition);
    }

    [Fact]
    public void A_2024_claude_code_prompt_points_at_the_srd_52_and_the_players_books()
    {
        var folders = RulesFolders.Under(@"C:\Users\G\AppData\Roaming\DndAi");
        var settings = new CampaignSettings { Name = "X", Edition = RulesEdition.Revised2024 };

        var prompt = SystemPromptBuilder.Build(settings, TestData.Content, DmEngine.ClaudeCode, folders.For(settings.Edition));

        Assert.Contains(folders.Srd2024, prompt);
        Assert.Contains(folders.Manuals, prompt);
        Assert.Contains("2024 rules", prompt);
        Assert.Contains("never copy long passages", prompt);
        Assert.DoesNotContain("D&D 5e System Reference Document", prompt);
        Assert.Throws<ArgumentException>(() => SystemPromptBuilder.Build(settings, TestData.Content, DmEngine.ClaudeCode));
    }

    [Fact]
    public void A_2024_api_prompt_says_lookup_srd_also_searches_the_books()
    {
        var prompt = SystemPromptBuilder.Build(new CampaignSettings { Name = "X", Edition = RulesEdition.Revised2024 }, TestData.Content);

        Assert.Contains("SRD 5.2", prompt);
        Assert.Contains("player's own rulebooks", prompt);
        Assert.Contains("`lookup_srd` replaces the rules files", prompt);
    }

    [Fact]
    public void The_2014_prompt_is_unchanged()
    {
        var classic = new CampaignSettings { Name = "X" };

        var prompt = SystemPromptBuilder.Build(classic, TestData.Content, DmEngine.ClaudeCode, "C:/srd");

        Assert.Contains(SystemPromptBuilder.DescribeRulesReference(DmEngine.ClaudeCode, "C:/srd"), prompt);
        Assert.DoesNotContain("2024", prompt);
    }

    [Fact]
    public void The_campaign_factory_gives_each_edition_its_folder()
    {
        var folders = RulesFolders.Under(Root);
        var settings = new InMemorySettingsStore();
        settings.Save(settings.Load() with { Engine = DmEngine.ClaudeCode });
        var factory = new CampaignFactory(TestData.Content, settings, folders);

        var revised = factory.Create(new CampaignSettings { Name = "Nueva", Edition = RulesEdition.Revised2024 });
        var classic = factory.Create(new CampaignSettings { Name = "Vieja" });

        Assert.Contains(folders.Manuals, revised.SystemPrompt);
        Assert.Contains(folders.Srd2014, classic.SystemPrompt);
        Assert.DoesNotContain(folders.Rules2024, classic.SystemPrompt);
    }

    [Fact]
    public async Task Claude_code_may_read_the_folder_of_the_campaigns_edition()
    {
        var folders = RulesFolders.Under(Root);
        var settings = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(settings, new ReverseProtector(), () => null);
        var cli = new FakeCliRunner().Reply("Hola.").Reply("Hola.");
        var factory = new DungeonMasterFactory(keys, settings, new InMemoryCampaignStore(), TestData.Content, cli, folders, Path.Combine(Root, "work"), _ => "claude");

        foreach (var edition in new[] { RulesEdition.Revised2024, RulesEdition.Classic2014 })
        {
            var campaign = new Campaign { Settings = new CampaignSettings { Name = "C", Edition = edition }, Engine = DmEngine.ClaudeCode, SystemPrompt = "P" };
            await factory.Create(campaign).DungeonMaster!.StartCampaignAsync(campaign);
        }

        string AddDir(ClaudeCliRequest r) => r.Arguments[r.Arguments.ToList().IndexOf("--add-dir") + 1];
        Assert.Equal(folders.Rules2024, AddDir(cli.Requests[0]));
        Assert.Equal(folders.Srd2014, AddDir(cli.Requests[1]));
    }

    [Fact]
    public void Lookup_in_a_2024_campaign_searches_books_imported_since_the_app_started()
    {
        var folders = RulesFolders.Under(Root);
        var settings = new InMemorySettingsStore();
        var factory = new DungeonMasterFactory(new ApiKeyProvider(settings, new ReverseProtector(), () => null), settings,
            new InMemoryCampaignStore(), TestData.Content, new FakeCliRunner(), folders, "work");

        Assert.DoesNotContain("Divine Fury", Lookup(factory.ToolsFor(Of(RulesEdition.Revised2024)), "Path of the Zealot"));

        Directory.CreateDirectory(folders.Manuals);
        File.WriteAllText(Path.Combine(folders.Manuals, "Player's Handbook 2024.md"), "# Player's Handbook\n\n[p. 40]\n\n" + Zealot);

        var found = Lookup(factory.ToolsFor(Of(RulesEdition.Revised2024)), "Path of the Zealot");
        Assert.Contains("Divine Fury", found);
        Assert.Contains("Player's Handbook 2024.md", found);
        // A 2024 rulebook stays out of 2014 campaigns; a book for any edition reaches both.
        Assert.DoesNotContain("Divine Fury", Lookup(factory.ToolsFor(Of(RulesEdition.Classic2014)), "Path of the Zealot"));
        new ManualLibrary(folders.Manuals).Classify("Player's Handbook 2024.md", BookKind.Rules, BookEdition.Any);
        Assert.Contains("Divine Fury", Lookup(factory.ToolsFor(Of(RulesEdition.Classic2014)), "Path of the Zealot"));
    }

    private static Campaign Of(RulesEdition edition) => new() { Settings = new CampaignSettings { Name = "x", Edition = edition }, SystemPrompt = "" };

    private static string Lookup(DmTools tools, string query) =>
        tools.Execute(DmTools.LookupSrd, JsonDocument.Parse(JsonSerializer.Serialize(new { query })).RootElement).Content;

    [Fact]
    public void A_book_page_matches_on_its_text_but_only_with_every_word()
    {
        var book = KeyValuePair.Create("phb.md", "# PHB\n\nIntro.\n\n## Barbarian Subclasses\n\nMany paths. " + Zealot);
        var index = new SrdIndex([KeyValuePair.Create("srd.md", "# Barbarian\n\nRage.\n")], [book]);

        Assert.Contains(index.Search("Path of the Zealot"), s => s.Chapter == "phb.md" && s.FromBook);
        Assert.Empty(index.Search("zealot dragon"));
        Assert.False(index.Search("Barbarian")[0].FromBook);
    }

    // --- The player's books --------------------------------------------------------------------------------------

    private ManualLibrary Library() => new(Path.Combine(Root, "manuales"));

    private string Source(string name, string text)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Root, "src")).FullName;
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static string LongText(string words) => string.Concat(Enumerable.Repeat(words + " ", 60));

    [Fact]
    public async Task Markdown_and_text_books_are_copied_with_a_title()
    {
        var library = Library();

        var md = await library.ImportAsync(Source("Guía.md", "# Dungeon Master's Guide\r\n\r\n" + LongText("Traps and treasure.")));
        var txt = await library.ImportAsync(Source("Monstruos.txt", LongText("Beholder eye rays.")));

        Assert.Equal(["Guía", "Monstruos"], library.List().Select(m => m.Title));
        var mdText = File.ReadAllText(Path.Combine(library.Directory, md.FileName));
        Assert.StartsWith("# Dungeon Master's Guide\n", mdText);
        Assert.DoesNotContain("\r", mdText);
        Assert.StartsWith("# Monstruos\n\n", File.ReadAllText(Path.Combine(library.Directory, txt.FileName)));
        Assert.Equal(2, library.Read().Count);
    }

    [Fact]
    public async Task Importing_a_book_again_replaces_it_and_remove_deletes_it()
    {
        var library = Library();
        await library.ImportAsync(Source("PHB.txt", LongText("The old printing of the rules.")));
        await library.ImportAsync(Source("PHB.txt", LongText("The new printing of the rules.")));

        var only = Assert.Single(library.List());
        Assert.Contains("new printing", library.Read()[0].Value);

        library.Remove(only.FileName);
        Assert.Empty(library.List());
        library.Remove("../../not-there.md"); // a name outside the folder is ignored
    }

    [Theory]
    [InlineData("libro.docx", "no es un PDF")]
    [InlineData("corto.txt", "No pude sacar texto")]
    public async Task Bad_books_are_refused_in_spanish(string name, string expected)
    {
        var path = Source(name, "poco texto");

        var e = await Assert.ThrowsAsync<ManualImportException>(() => Library().ImportAsync(path));

        Assert.Contains(expected, e.Message);
        Assert.Empty(Library().List());
    }

    [Theory]
    [InlineData("Player's Handbook 2024", "Player's Handbook 2024")]
    [InlineData("a/b:c*?", "a_b_c__")]
    [InlineData("...", "manual")]
    public void Book_names_become_safe_file_names(string title, string expected) =>
        Assert.Equal(expected, ManualLibrary.SafeName(title));

    private static string Pdf(string path, params Action<PdfPageBuilder, PdfDocumentBuilder.AddedFont>[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var draw in pages)
            draw(builder.AddPage(PageSize.A4), font);
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    [Fact]
    public async Task A_pdf_becomes_markdown_with_headings_from_font_sizes_and_page_markers()
    {
        var path = Pdf(Path.Combine(Root, "Manual del Jugador.pdf"),
            (page, font) =>
            {
                page.AddText("Chapter 3: Classes", 24, new PdfPoint(50, 780), font);
                for (var i = 0; i < 25; i++)
                    page.AddText($"Barbarians are mighty warriors who rage in battle line {i}.", 10, new PdfPoint(50, 740 - i * 13), font);
            },
            (page, font) =>
            {
                page.AddText("Path of the Zealot", 14, new PdfPoint(50, 780), font);
                for (var i = 0; i < 25; i++)
                    page.AddText($"Divine Fury deals extra radiant or necrotic damage line {i}.", 10, new PdfPoint(50, 750 - i * 13), font);
            });
        var pages = new List<(int, int)>();

        var info = await Library().ImportAsync(path, new SyncProgress(pages.Add));
        var markdown = File.ReadAllText(Path.Combine(Library().Directory, info.FileName));

        Assert.Equal("Manual del Jugador", info.Title);
        Assert.StartsWith("# Manual del Jugador\n", markdown.Replace("\r\n", "\n"));
        Assert.Contains("## Chapter 3: Classes", markdown);
        Assert.Contains("### Path of the Zealot", markdown);
        Assert.Contains("[p. 1]", markdown);
        Assert.Contains("[p. 2]", markdown);
        Assert.Contains("Divine Fury deals extra radiant", markdown);
        Assert.True(markdown.IndexOf("[p. 2]", StringComparison.Ordinal) < markdown.IndexOf("Path of the Zealot", StringComparison.Ordinal));
        Assert.Equal([(1, 2), (2, 2)], pages);

        var section = new SrdIndex([], Library().Read()).Search("Path of the Zealot")[0];
        Assert.Equal("Path of the Zealot", section.Title);
        Assert.Contains("Divine Fury", section.Body);
    }

    [Fact]
    public async Task A_pdf_without_text_is_refused()
    {
        var path = Pdf(Path.Combine(Root, "escaneado.pdf"), (_, _) => { }, (_, _) => { });

        var e = await Assert.ThrowsAsync<ManualImportException>(() => Library().ImportAsync(path));

        Assert.Contains("escaneado", e.Message);
    }

    [Fact]
    public async Task A_file_that_is_not_a_pdf_is_refused()
    {
        var path = Source("roto.pdf", "esto no es un PDF");

        var e = await Assert.ThrowsAsync<ManualImportException>(() => Library().ImportAsync(path));

        Assert.Contains("No pude abrir", e.Message);
    }

    private sealed class SyncProgress(Action<(int, int)> report) : IProgress<(int Page, int Pages)>
    {
        public void Report((int Page, int Pages) value) => report(value);
    }

    // --- View models ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_books_page_imports_what_it_can_and_says_what_failed()
    {
        var vm = new ManualsViewModel(Library());
        Assert.False(vm.HasManuals);

        await vm.ImportCommand.ExecuteAsync(new[] { Source("PHB.txt", LongText("Weapon mastery.")), Source("vacío.txt", "") });

        Assert.True(vm.HasManuals);
        Assert.Equal("PHB", Assert.Single(vm.Manuals).Title);
        Assert.Contains("Listo", vm.Status);
        Assert.Contains("vacío.txt", vm.Status);
        Assert.False(vm.IsImporting);

        vm.RemoveCommand.Execute(vm.Manuals[0]);
        Assert.False(vm.HasManuals);
        Assert.Contains("Saqué «PHB»", vm.Status);
    }

    [Fact]
    public void Settings_show_the_books_only_when_the_app_has_a_books_folder()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);

        Assert.Null(new SettingsViewModel(store, keys, () => { }, _ => null).Manuals);
        Assert.NotNull(new SettingsViewModel(store, keys, () => { }, _ => null, manuals: Library()).Manuals);
    }

    [Fact]
    public void New_campaigns_play_by_2024_unless_the_player_picks_2014()
    {
        var vm = new NewCampaignViewModel(new InMemoryCampaignStore(), new CampaignFactory(TestData.Content, new InMemorySettingsStore(), RulesFolders.Under(Root)),
            new FakeGenerators(), new Dice.DiceRoller(_ => 4), _ => Task.CompletedTask, () => { }) { Name = "N" };

        Assert.Equal(RulesEdition.Revised2024, vm.ToSettings().Edition);

        vm.Edition = vm.EditionOptions.Single(o => o.Value == RulesEdition.Classic2014);
        Assert.Equal(RulesEdition.Classic2014, vm.ToSettings().Edition);
    }
}
