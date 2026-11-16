using System.IO.Compression;
using System.Text;
using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Notebook;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>Sharing a campaign with friends (export and import), the sheet in its own window and the board a player shrinks.</summary>
public sealed class SharingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-sharing-" + Guid.NewGuid().ToString("N"));

    public SharingTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static Campaign Played()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "La cripta" },
            SystemPrompt = "SYSTEM",
            Engine = DmEngine.ClaudeCode,
            Party = [CharacterTests.Bram()],
        };
        campaign.ClaudeSessionId = Guid.NewGuid();
        campaign.Transcript.Add(StoredMessage.UserText("Empezá", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("La puerta cruje.")] });
        campaign.Transcript.Add(StoredMessage.UserText("Entro con la antorcha", appNote: "[sheets]"));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("Huele a moho.")] });
        campaign.Board = "{\"width\":5}";
        campaign.BoardShown = true;
        campaign.Maps.Add(new SavedMap("Cripta", "{}"));
        return campaign;
    }

    private static async Task<MemoryStream> Export(Campaign campaign, string? images = null, Dictionary<NotebookSection, string>? notebook = null)
    {
        var stream = new MemoryStream();
        await CampaignArchive.WriteAsync(campaign, images, notebook, stream);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task A_campaign_goes_and_comes_back_with_its_pictures_and_notebook_as_a_new_campaign()
    {
        var campaign = Played();
        var images = Path.Combine(_root, "img");
        Directory.CreateDirectory(images);
        File.WriteAllBytes(Path.Combine(images, "retrato-lira.png"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(images, "notas.txt"), "no viaja");
        var notebook = new Dictionary<NotebookSection, string> { [NotebookSection.Arc] = "El plan", [NotebookSection.State] = "Sesión 3", [NotebookSection.Sessions] = "Sesión 1" };

        var package = await CampaignArchive.ReadAsync(await Export(campaign, images, notebook));

        Assert.NotEqual(campaign.Id, package.Campaign.Id);
        Assert.Null(package.Campaign.ClaudeSessionId);
        Assert.Equal("La cripta", package.Campaign.Settings.Name);
        Assert.Equal(campaign.SystemPrompt, package.Campaign.SystemPrompt);
        Assert.Equal(4, package.Campaign.Transcript.Count);
        Assert.Equal("Entro con la antorcha\n\n[sheets]", package.Campaign.Transcript[2].ModelText);
        Assert.Equal(campaign.Party.Count, package.Campaign.Party.Count);
        Assert.Equal("{\"width\":5}", package.Campaign.Board);
        Assert.Equal([1, 2, 3], package.Images["retrato-lira.png"]);
        Assert.False(package.Images.ContainsKey("notas.txt"));
        Assert.Equal(3, package.Notebook.Count);
    }

    [Fact]
    public async Task From_the_start_keeps_the_world_and_the_party_but_not_what_happened()
    {
        var notebook = new Dictionary<NotebookSection, string> { [NotebookSection.Arc] = "El plan", [NotebookSection.State] = "Sesión 3", [NotebookSection.Sessions] = "Sesión 1" };
        var campaign = Played();

        var package = await CampaignArchive.ReadAsync(await Export(campaign, notebook: notebook), fromTheStart: true);

        Assert.Empty(package.Campaign.Transcript);
        Assert.Empty(package.Campaign.Table);
        Assert.Null(package.Campaign.Board);
        Assert.False(package.Campaign.BoardShown);
        Assert.False(package.Campaign.HasStarted);
        Assert.Equal(["Bram"], package.Campaign.Party.Select(p => p.Name));
        Assert.Single(package.Campaign.Maps);
        Assert.Equal(["El plan"], package.Notebook.Values);
    }

    [Fact]
    public async Task Only_known_entries_are_read_so_a_shared_file_cannot_write_elsewhere()
    {
        var stream = await Export(Played());
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var name in new[] { "imagenes/../../malo.png", "imagenes/sub/otra.png", "imagenes/x.exe", "cuaderno/otro.md", "../fuera.txt" })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write("x");
            }
        }
        stream.Position = 0;

        var package = await CampaignArchive.ReadAsync(stream);

        Assert.Empty(package.Images);
        Assert.Empty(package.Notebook);
    }

    [Fact]
    public async Task A_file_that_is_not_a_campaign_or_comes_from_a_newer_app_says_so_in_spanish()
    {
        var junk = new MemoryStream(Encoding.UTF8.GetBytes("hola"));
        Assert.StartsWith("El archivo no es una campaña", (await Assert.ThrowsAsync<CampaignArchiveException>(() => CampaignArchive.ReadAsync(junk))).Message);

        var newer = new MemoryStream();
        using (var zip = new ZipArchive(newer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("dndai.json").Open());
            writer.Write("{\"app\":\"DndAi\",\"format\":99}");
        }
        newer.Position = 0;
        Assert.Contains("versión más nueva", (await Assert.ThrowsAsync<CampaignArchiveException>(() => CampaignArchive.ReadAsync(newer))).Message);
    }

    [Fact]
    public void An_imported_name_never_repeats_one_of_the_list()
    {
        Assert.Equal("Cripta", CampaignArchive.FreeName("Cripta", ["Otra"]));
        Assert.Equal("Cripta (importada)", CampaignArchive.FreeName("Cripta", ["cripta"]));
        Assert.Equal("Cripta (importada 2)", CampaignArchive.FreeName("Cripta", ["Cripta", "Cripta (importada)"]));
        Assert.True(CampaignArchive.FreeName(new string('a', 80), [new string('a', 80)]).Length <= 80);
    }

    private MainViewModel NewMain(InMemoryCampaignStore store, NotebookStore notebooks)
    {
        var settings = new InMemorySettingsStore();
        return new MainViewModel(store, new CampaignFactory(TestData.Content, settings, Rules.RulesFolders.Under(Path.Combine(_root, "srd"))), settings,
            new ApiKeyProvider(settings, new ReverseProtector(), () => null), new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude",
            imagesRoot: Path.Combine(_root, "imagenes"), notesRoot: Path.Combine(_root, "notas"), notebooks: notebooks);
    }

    [Fact]
    public async Task The_list_exports_a_campaign_and_imports_it_again_as_a_new_one_that_opens()
    {
        var store = new InMemoryCampaignStore();
        var notebooks = new NotebookStore(Path.Combine(_root, "cuadernos"));
        var campaign = Played();
        await store.SaveAsync(campaign);
        notebooks.Write(campaign.Id, NotebookSection.World, "Un valle con niebla");
        var pictures = Path.Combine(_root, "imagenes", campaign.Id.ToString("N"));
        Directory.CreateDirectory(pictures);
        File.WriteAllBytes(Path.Combine(pictures, "escena.png"), [9]);
        var main = NewMain(store, notebooks);
        await main.RefreshAsync();
        var file = Path.Combine(_root, "cripta.dndai");

        Assert.Null(await main.ExportCampaignAsync(main.Campaigns[0], file));
        Assert.Null(await main.ImportCampaignAsync(file));

        Assert.Equal(["La cripta", "La cripta (importada)"], main.Campaigns.Select(c => c.Name).Order());
        var chat = Assert.IsType<ChatViewModel>(main.CurrentPage);
        var copy = chat.Campaign;
        Assert.NotEqual(campaign.Id, copy.Id);
        Assert.Null(copy.ClaudeSessionId);
        Assert.Equal("Un valle con niebla", notebooks.Read(copy.Id, NotebookSection.World).Trim());
        Assert.Equal([9], File.ReadAllBytes(Path.Combine(_root, "imagenes", copy.Id.ToString("N"), "escena.png")));
        Assert.NotNull(campaign.ClaudeSessionId);

        File.WriteAllText(Path.Combine(_root, "malo.dndai"), "no");
        Assert.StartsWith("El archivo no es una campaña", await main.ImportCampaignAsync(Path.Combine(_root, "malo.dndai")));
    }

    [Fact]
    public async Task An_imported_claude_code_campaign_starts_its_session_here_with_the_story_so_far()
    {
        var cli = new FakeCliRunner().Reply("Seguimos.").Reply("Y más.");
        var dm = new ClaudeCodeDungeonMaster(cli, new InMemoryCampaignStore(), "claude", "m", Path.Combine(_root, "srd"), Path.Combine(_root, "work"));
        var package = await CampaignArchive.ReadAsync(await Export(Played()));
        var campaign = package.Campaign;
        Assert.Equal(DmEngine.ClaudeCode, campaign.Engine);

        await dm.SendPlayerMessageAsync(campaign, "Abro el cofre");
        await dm.SendPlayerMessageAsync(campaign, "Lo cierro");

        var first = cli.Requests[0];
        Assert.Contains("--session-id", first.Arguments);
        Assert.Contains("record of the story so far", first.Stdin);
        Assert.Contains("DM: La puerta cruje.", first.Stdin);
        Assert.Contains("PLAYER: Entro con la antorcha", first.Stdin);
        Assert.DoesNotContain("Empezá", first.Stdin);
        Assert.EndsWith("Abro el cofre", first.Stdin);
        Assert.Equal("Abro el cofre", campaign.Transcript[^4].ModelText);
        Assert.Contains("--resume", cli.Requests[1].Arguments);
        Assert.Equal("Lo cierro", cli.Requests[1].Stdin);
    }

    [Fact]
    public void Asking_for_the_open_sheet_again_brings_its_window_to_the_front()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null));
        ISheetHost host = chat;
        var changes = 0;
        host.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(ISheetHost.IsSheetOpen) ? 1 : 0;

        chat.OpenSheetCommand.Execute(null);
        chat.OpenSheetCommand.Execute(null);

        Assert.True(host.IsSheetOpen);
        Assert.Equal(2, changes);
        host.CloseSheetCommand.Execute(null);
        Assert.False(host.IsSheetOpen);
    }

    [Fact]
    public void A_player_shrinks_the_board_and_a_board_that_appears_opens_big()
    {
        var board = new CombatBoardViewModel(_ => true, (_, _) => { });
        Assert.True(board.CanMinimize);
        var state = new BoardState { Width = 4, Height = 4 };
        board.Apply(new BoardUpdate(state, false));
        Assert.False(board.IsMinimized);

        board.ToggleMinimizedCommand.Execute(null);
        Assert.True(board.IsMinimized);
        Assert.Equal("Abrir tablero", board.ToggleText);
        board.Apply(new BoardUpdate(state with { Round = 2 }, false));
        Assert.True(board.IsMinimized);

        board.Apply(BoardUpdate.End);
        board.Apply(new BoardUpdate(state, false));
        Assert.False(board.IsMinimized);

        Assert.False(new CombatBoardViewModel(_ => true, (_, _) => { }, isDm: true).CanMinimize);
    }
}
