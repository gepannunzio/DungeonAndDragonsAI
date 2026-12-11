using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Images;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The home page: a card per campaign with its newest scene, the party's faces and the last session.</summary>
public sealed class HomeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-home-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static StoredMessage Dm(string text) => new() { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)] };

    private static string Scene(string prompt) => $"```image\n{{\"kind\":\"scene\",\"title\":\"Escena\",\"prompt\":\"{prompt}\"}}\n```";

    private static string Portrait(string name, string prompt) => $"```image\n{{\"kind\":\"portrait\",\"name\":\"{name}\",\"prompt\":\"{prompt}\"}}\n```";

    private static string KeyOf(ImageKind kind, string prompt) => new ImageRequest(kind, prompt).Key + ".png";

    private static void Touch(string folder, string file)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, file), [0x89, 0x50, 0x4E, 0x47]);
    }

    private static Campaign Played()
    {
        var campaign = TestData.NewCampaign("El faro");
        campaign.Party.AddRange([
            new Character { Name = "Tor", Race = "dwarf", Class = "cleric", Controller = CharacterController.Claude, Level = 3 },
            new Character { Name = "Bram Hierro", Race = "human", Class = "fighter", Level = 3 },
            new Character { Name = "Lira", Race = "elf", Class = "wizard", Level = 3 },
        ]);
        campaign.Transcript.Add(StoredMessage.UserText("Empezamos."));
        campaign.Transcript.Add(Dm("El faro se alza en la niebla.\n" + Scene("A lighthouse in the fog") + "\n" + Portrait("Bram", "A bearded fighter")));
        campaign.Transcript.Add(StoredMessage.UserText("Subimos."));
        campaign.Transcript.Add(Dm("La escalera cruje.\r\n```image\r\n{\"kind\":\"scene\",\"prompt\":\"A spiral staircase\"}\r\n```"));
        campaign.LevelUps.Add(new CampaignLevelUp { At = 4, Sheet = campaign.Party[1] with { Level = 4 } });
        return campaign;
    }

    [Fact]
    public void A_card_shows_the_newest_scene_already_drawn_and_each_character_s_portrait()
    {
        var campaign = Played();
        var summary = CampaignSummary.Of(campaign);

        // Newest first, the replies' CRLF included; the party with the players' characters first.
        Assert.Equal([KeyOf(ImageKind.Scene, "A spiral staircase"), KeyOf(ImageKind.Scene, "A lighthouse in the fog")], summary.SceneFiles);
        Assert.Equal(["Bram Hierro", "Lira", "Tor"], summary.Party);
        Assert.Equal(4, summary.Level);
        Assert.True(summary.HasStarted);
        Assert.Equal("Dirige Claude · 5e · nivel 4", summary.Details);
        Assert.Equal(4, summary.MessageCount);

        var folder = Path.Combine(_root, "pictures");
        // Nothing drawn yet: no cover, the name's initial instead, and every face is an initial.
        var bare = summary.Pictured(folder);
        Assert.Null(bare.Cover);
        Assert.Equal("E", bare.Initial);
        Assert.All(bare.Faces, f => Assert.Null(f.Picture));
        Assert.Equal(["B", "L", "T"], bare.Faces.Select(f => f.Initial));

        // Only the older scene was drawn: it is the cover until the newer one is.
        Touch(folder, KeyOf(ImageKind.Scene, "A lighthouse in the fog"));
        Assert.Equal(Path.Combine(folder, KeyOf(ImageKind.Scene, "A lighthouse in the fog")), summary.Pictured(folder).Cover);
        Touch(folder, KeyOf(ImageKind.Scene, "A spiral staircase"));
        Assert.Equal(Path.Combine(folder, KeyOf(ImageKind.Scene, "A spiral staircase")), summary.Pictured(folder).Cover);

        // The DM's portrait of "Bram" is Bram Hierro's; Lira's own picture wins; Tor has none.
        Touch(folder, KeyOf(ImageKind.Portrait, "A bearded fighter"));
        Touch(folder, ImageFiles.OwnPortraitStem("Lira") + ".jpg");
        var faces = summary.Pictured(folder).Faces;
        Assert.Equal(Path.Combine(folder, KeyOf(ImageKind.Portrait, "A bearded fighter")), faces[0].Picture);
        Assert.Equal(Path.Combine(folder, ImageFiles.OwnPortraitStem("Lira") + ".jpg"), faces[1].Picture);
        Assert.Null(faces[2].Picture);
    }

    [Fact]
    public void A_table_a_person_runs_takes_only_the_pictures_everyone_saw()
    {
        var campaign = TestData.NewCampaign("La mina");
        campaign.Settings = campaign.Settings with { Dm = DmKind.Human, Edition = RulesEdition.Revised2024 };
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "La entrada", FromDm = true, Image = "subido-0123456789ab.png" });
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "Solo para mí", FromDm = true, DmOnly = true, Image = "secreto1.png" });
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "Para Lira", FromDm = true, Channel = "Lira", Image = "carta22.png" });
        campaign.Table.Add(new TableMessage { Speaker = "Lira", Text = "Mi cara", Image = ImageFiles.OwnPortraitStem("Lira") + ".png" });
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "Algo raro", FromDm = true, Image = "../fuera.png" });
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "El pozo", FromDm = true, Image = "abc123.png" });

        var summary = CampaignSummary.Of(campaign);

        Assert.Equal(["abc123.png", "subido-0123456789ab.png"], summary.SceneFiles);
        Assert.Equal("Dirige una persona · 5.5e", summary.Details);
        Assert.True(summary.HasStarted);
        Assert.Equal("Dirige Claude · 5e · sin empezar", CampaignSummary.Of(TestData.NewCampaign()).Details);
    }

    [Fact]
    public void When_it_was_played_reads_in_words()
    {
        var now = new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.FromHours(-3));
        Assert.Equal("recién", CampaignSummary.Since(now.AddSeconds(-20), now));
        Assert.Equal("hace un minuto", CampaignSummary.Since(now.AddSeconds(-70), now));
        Assert.Equal("hace 12 minutos", CampaignSummary.Since(now.AddMinutes(-12), now));
        Assert.Equal("hace una hora", CampaignSummary.Since(now.AddMinutes(-75), now));
        Assert.Equal("hace 5 horas", CampaignSummary.Since(now.AddHours(-5), now));
        // A late night yesterday is "ayer", even less than a day ago; the same moment in another offset too.
        Assert.Equal("ayer", CampaignSummary.Since(new DateTimeOffset(2026, 12, 9, 23, 50, 0, TimeSpan.FromHours(-3)), now));
        Assert.Equal("ayer", CampaignSummary.Since(new DateTimeOffset(2026, 12, 10, 2, 50, 0, TimeSpan.Zero), now));
        Assert.Equal("hace 3 días", CampaignSummary.Since(now.AddDays(-3), now));
        Assert.Equal("el 3 de noviembre", CampaignSummary.Since(new DateTimeOffset(2026, 11, 3, 18, 0, 0, TimeSpan.FromHours(-3)), now));
        Assert.Equal("el 28 de diciembre de 2025", CampaignSummary.Since(new DateTimeOffset(2025, 12, 28, 18, 0, 0, TimeSpan.FromHours(-3)), now));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("# Sesiones\n\n## Sesión 1: El muelle\nLlegaron.\n\n## Sesión 2: **La cripta**\nBajaron.", "Sesión 2: La cripta")]
    [InlineData("Llegaron al muelle y hablaron con la vieja Nim.\r\nDespués bajaron.", "Llegaron al muelle y hablaron con la vieja Nim.")]
    public void The_last_session_is_the_log_s_last_entry_title(string log, string? title)
    {
        Assert.Equal(title, CampaignSummary.SessionTitle(log));
        var longLine = "## " + new string('a', 200);
        Assert.Equal(90, CampaignSummary.SessionTitle(longLine)!.Length);
        Assert.EndsWith("…", CampaignSummary.SessionTitle(longLine));
    }

    [Fact]
    public async Task Both_stores_list_cards_and_the_home_page_dresses_them()
    {
        // The store on disk gives the same summary as the one in memory.
        var disk = new JsonCampaignStore(Path.Combine(_root, "campanias"));
        var campaign = Played();
        await disk.SaveAsync(campaign);
        var listed = Assert.Single(await disk.ListAsync());
        Assert.Equal(CampaignSummary.Of(campaign).SceneFiles, listed.SceneFiles);
        Assert.Equal(["Bram Hierro", "Lira", "Tor"], listed.Party);

        var store = new InMemoryCampaignStore();
        var settings = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(settings, new ReverseProtector(), () => null);
        var images = Path.Combine(_root, "imagenes");
        var notebooks = new NotebookStore(Path.Combine(_root, "cuadernos"));
        var vm = new MainViewModel(store, new CampaignFactory(TestData.Content, settings, RulesFolders.Under(_root)), settings, keys,
            new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude", imagesRoot: images, notesRoot: Path.Combine(_root, "notas"), notebooks: notebooks);
        await vm.InitializeAsync();
        Assert.False(vm.HasCampaigns);

        await store.SaveAsync(campaign);
        notebooks.Write(campaign.Id, NotebookSection.Sessions, "## Sesión 1: El faro\nSubieron la escalera.");
        Touch(Path.Combine(images, campaign.Id.ToString("N")), KeyOf(ImageKind.Scene, "A spiral staircase"));
        await vm.RefreshAsync();

        Assert.True(vm.HasCampaigns);
        var card = Assert.Single(vm.Campaigns);
        Assert.Equal(Path.Combine(images, campaign.Id.ToString("N"), KeyOf(ImageKind.Scene, "A spiral staircase")), card.Cover);
        Assert.Equal("Sesión 1: El faro", card.LastSession);
        Assert.Equal("recién", card.LastPlayed);
        Assert.Equal(3, card.Faces.Count);
    }
}
