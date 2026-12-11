using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>A picture of the place under the board's grid: Claude's map, or one the DM brings or has Claude draw.</summary>
public sealed class BoardPictureTests : IDisposable
{
    private const string Code = "K7QM2X";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-board-picture-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];

    private string Touch(string file, string? folder = null)
    {
        folder ??= _root;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, file);
        File.WriteAllBytes(path, PngBytes);
        return path;
    }

    private static StoredMessage Dm(string text) => new() { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)] };

    private const string Map = """{"kind": "map", "title": "La cripta", "prompt": "A crypt seen from above, stone floor, a sarcophagus in the middle"}""";

    private static string MapFile => new ImageRequest(ImageKind.Map, "A crypt seen from above, stone floor, a sarcophagus in the middle").Key + ".png";

    private const string Fight = """{"map": {"width": 8, "height": 6}, "tokens": [{"name": "Bram", "side": "party", "pos": "B2"}, {"name": "Esqueleto", "side": "enemy", "pos": "F4"}]}""";

    [Fact]
    public void The_board_keeps_its_picture_in_the_block_and_gives_it_to_the_players()
    {
        var state = BoardBlock.Parse("""{"map": {"width": 8, "height": 6}, "tokens": [], "background": "subido-1a2b.jpg"}""", null)!.State!;
        Assert.Equal("subido-1a2b.jpg", state.Background);
        Assert.Equal("subido-1a2b.jpg", BoardBlock.Parse(BoardBlock.Write(state)!, null)!.State!.Background);
        Assert.Contains("\"background\"", BoardBlock.Write(state));
        Assert.DoesNotContain("background", BoardBlock.Write(state with { Background = null }));

        // Later blocks keep it, a block may take it away, and only a picture's file name is taken.
        Assert.Equal("subido-1a2b.jpg", BoardBlock.Parse("""{"tokens": [{"name": "Bram", "pos": "A1"}]}""", state)!.State!.Background);
        Assert.Equal("subido-1a2b.jpg", BoardBlock.Parse("""{"map": {"width": 8, "height": 6}}""", state)!.State!.Background);
        Assert.Null(BoardBlock.Parse("""{"background": null}""", state)!.State!.Background);
        Assert.Null(BoardBlock.Parse("""{"background": "../secreto.png"}""", state)!.State!.Background);
        Assert.Null(BoardBlock.Parse("""{"background": "C:\\fotos\\x.png"}""", state)!.State!.Background);
        // A map of another size is another place.
        Assert.Null(BoardBlock.Parse("""{"map": {"width": 10, "height": 6}}""", state)!.State!.Background);

        // To the players, and in a saved map.
        var board = LobbyBoard.From(state)!;
        Assert.Equal("subido-1a2b.jpg", board.Background);
        Assert.Equal("subido-1a2b.jpg", board.ToState().Background);
        Assert.Null((board with { Background = "../x.png" }).ToState().Background);
        Assert.Equal("subido-1a2b.jpg", SavedMap.From("Cripta", state).ToState()!.Background);
    }

    [Fact]
    public void The_DM_asks_for_a_map_picture_with_its_own_kind()
    {
        var map = ImageBlock.Parse(Map).Single();
        Assert.Equal(ImageKind.Map, map.Kind);
        Assert.Equal("La cripta", map.Caption);
        Assert.Equal(ImageKind.Map, ImageBlock.Parse("""{"kind": "mapa", "prompt": "A bridge from above"}""").Single().Kind);
        Assert.Equal("Mapa", ImageBlock.Parse("""{"kind": "map", "prompt": "A bridge from above"}""").Single().Caption);
        Assert.NotEqual(new ImageRequest(ImageKind.Scene, "A bridge").Key, new ImageRequest(ImageKind.Map, "A bridge").Key);

        Assert.Equal((1024, 768), StableDiffusionGenerator.Size(ImageKind.Map));
        Assert.Contains("seen from directly above", StableDiffusionGenerator.StyleOf(ImageKind.Map));
        Assert.Equal(StableDiffusionGenerator.SceneStyle, StableDiffusionGenerator.StyleOf(ImageKind.Scene));
        Assert.Equal(StableDiffusionGenerator.PortraitStyle, StableDiffusionGenerator.StyleOf(ImageKind.Portrait));
    }

    private ChatViewModel Chat(params string[] replies)
    {
        var campaign = TestData.NewCampaign("La cripta");
        campaign.Party.Add(CharacterTests.Bram());
        foreach (var reply in replies)
        {
            campaign.Transcript.Add(StoredMessage.UserText("Sigo."));
            campaign.Transcript.Add(Dm(reply));
        }
        return new ChatViewModel(campaign, new FakeDmFactory(() => null), images: new ImageStudio(null, () => new AppSettings(), _root));
    }

    [Fact]
    public void Claudes_map_lies_under_the_board_until_the_fight_ends()
    {
        var picture = Touch(MapFile);
        var mapReply = $"Bajan a la cripta.\n```image\n{Map}\n```";
        var fightReply = $"¡Un esqueleto!\n```board\n{Fight}\n```";

        // Drawn before the fight starts, it waits for the board; it is not a scene of the story.
        var chat = Chat(mapReply);
        Assert.Null(chat.Board.State);
        Assert.Null(chat.Scene);
        Assert.Single(chat.Entries, e => e.Image?.Request.Kind == ImageKind.Map);

        chat = Chat(mapReply, fightReply);
        Assert.Equal(MapFile, chat.Board.State!.Background);
        Assert.Equal(picture, chat.Board.BackgroundPath);
        Assert.True(chat.Board.HasBackground);
        Assert.Equal(MapFile, LobbySnapshot.From(chat).Board!.Background);

        // The fight goes on over it; when it ends the picture goes, and the next fight starts without one.
        chat = Chat(mapReply, fightReply, $"Atacás.\n```board\n{{\"round\": 2}}\n```");
        Assert.Equal(picture, chat.Board.BackgroundPath);
        chat = Chat(mapReply, fightReply, "Cae.\n```board\n{\"end\": true}\n```", $"¡Otro!\n```board\n{Fight}\n```");
        Assert.Null(chat.Board.State!.Background);
        Assert.False(chat.Board.HasBackground);

        // In the same reply as the board, too; and a map never drawn leaves the terrain alone.
        Assert.Equal(picture, Chat($"¡Un esqueleto!\n```board\n{Fight}\n```\n```image\n{Map}\n```").Board.BackgroundPath);
        File.Delete(picture);
        Assert.Null(Chat(mapReply, fightReply).Board.State!.Background);
    }

    [Fact]
    public async Task A_map_drawn_live_goes_under_the_board_once_it_is_ready()
    {
        var generator = new SlowGenerator();
        var campaign = TestData.NewCampaign("La cripta");
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("Empezamos."));
        campaign.Transcript.Add(Dm("Llegan a la cripta."));
        var dm = new ReplyDm($"¡Un esqueleto!\n```board\n{Fight}\n```\n```image\n{Map}\n```");
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm),
            images: new ImageStudio(generator, () => new AppSettings { ImagesEnabled = true }, _root));
        chat.Input = "Avanzo.";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.NotNull(chat.Board.State);
        Assert.Null(chat.Board.State!.Background);

        generator.Finish();
        await WaitFor(() => chat.Board.HasBackground);
        Assert.Equal(MapFile, chat.Board.State!.Background);
        Assert.Equal(ImageKind.Map, generator.Made.Single().Kind);
    }

    [Fact]
    public async Task The_human_DM_lays_a_picture_from_their_PC_under_the_map()
    {
        var changes = new List<BoardState?>();
        var board = new DmBoardViewModel(RulesEdition.Revised2024, null, new DiceRoller(_ => 10), () => [], (state, _, _) => changes.Add(state), _ => { })
        {
            ImportPicture = _ => Task.FromResult("subido-mapa.jpg"),
        };
        board.Board.FindPicture = name => File.Exists(Path.Combine(_root, name)) ? Path.Combine(_root, name) : null;
        var file = Touch("mi-mapa.png", Path.Combine(_root, "pc"));

        await board.ChooseBackgroundCommand.ExecuteAsync(file);
        Assert.Equal("Primero armá el mapa.", board.Status);

        board.ResizeMapCommand.Execute(null);
        await board.ChooseBackgroundCommand.ExecuteAsync(file);
        Assert.Equal("subido-mapa.jpg", board.State!.Background);
        Assert.Equal("subido-mapa.jpg", changes[^1]!.Background);
        Assert.True(board.HasBackground);
        // Not on this PC yet: nothing to draw.
        Assert.Null(board.Board.BackgroundPath);
        var picture = Touch("subido-mapa.jpg");
        board.Board.RefreshPictures();
        Assert.Equal(picture, board.Board.BackgroundPath);

        // Resizing the grid to match the picture keeps it; a saved map keeps it too.
        board.MapWidth = 14;
        board.ResizeMapCommand.Execute(null);
        Assert.Equal("subido-mapa.jpg", board.State!.Background);
        board.MapName = "Cripta";
        board.SaveMapCommand.Execute(null);
        board.ClearBackgroundCommand.Execute(null);
        Assert.Null(board.State!.Background);
        Assert.False(board.Board.HasBackground);
        board.SelectedSavedMap = board.SavedMaps.Single();
        board.LoadMapCommand.Execute(null);
        Assert.Equal("subido-mapa.jpg", board.State!.Background);

        board.ImportPicture = _ => throw new ImageImportException("Solo se pueden usar imágenes PNG o JPG.");
        await board.ChooseBackgroundCommand.ExecuteAsync(file);
        Assert.Equal("Solo se pueden usar imágenes PNG o JPG.", board.Status);
    }

    private static Campaign HumanCampaign()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "Mina perdida", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        return campaign;
    }

    [Fact]
    public async Task The_players_see_the_DMs_picture_under_the_board_once_it_is_shown()
    {
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var studio = new ImageStudio(null, () => new AppSettings(), Path.Combine(_root, "dm"));
        var table = new DmTableViewModel(HumanCampaign(), new DiceRoller(_ => 12), _ => Task.CompletedTask, room,
            save: _ => Task.CompletedTask, images: studio);
        Assert.True(host.ChooseSeat(ana, "Lira").Ok);

        table.BoardEditor.ResizeMapCommand.Execute(null);
        await table.BoardEditor.ChooseBackgroundCommand.ExecuteAsync(Touch("cripta.png", Path.Combine(_root, "pc")));
        var key = table.BoardEditor.State!.Background!;
        Assert.StartsWith(ImageFiles.UploadPrefix, key);
        Assert.Equal(Path.Combine(studio.Folder, key), table.BoardEditor.Board.BackgroundPath);
        Assert.Contains(key, table.Campaign.Board);
        // Hidden while the DM sets the board up.
        Assert.Null(host.ImageChunk(ana, key, 0));

        table.BoardEditor.ShowToPlayersCommand.Execute(null);
        Assert.NotNull(host.ImageChunk(ana, key, 0));
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, imageFolder: Path.Combine(_root, "player"));
        await WaitFor(() => remote.Board.HasBackground);
        Assert.Equal(PngBytes, File.ReadAllBytes(remote.Board.BackgroundPath!));

        // Reopened, the board has it again, and draws it at once.
        var reopened = new DmTableViewModel(table.Campaign, images: studio);
        Assert.Equal(key, reopened.BoardEditor.State!.Background);
        Assert.Equal(Path.Combine(studio.Folder, key), reopened.BoardEditor.Board.BackgroundPath);
    }

    [Fact]
    public async Task Claude_draws_the_human_DM_a_map_for_the_board()
    {
        var generator = new SlowGenerator();
        generator.Finish();
        var asked = new List<AssistantRequest>();
        var studio = new ImageStudio(generator, () => new AppSettings { ImagesEnabled = true }, Path.Combine(_root, "dm"));
        var table = new DmTableViewModel(HumanCampaign(), images: studio,
            assistant: (request, _) => { asked.Add(request); return Task.FromResult("A ruined crypt seen from above, a sarcophagus in the middle"); });
        table.SelectedTopic = table.AssistantTopics.Single(t => t.Topic == AssistantTopic.Image);
        Assert.True(table.IsImageTopic);
        table.ImageIsMap = true;
        table.Question = "la cripta del barón";
        await table.AskCommand.ExecuteAsync(null);
        Assert.Equal(DmTableViewModel.MapQuestion + "la cripta del barón", asked.Single().Question);
        await WaitFor(() => table.Image?.HasImage == true);
        Assert.Equal(ImageKind.Map, generator.Made.Single().Kind);

        // There is no board yet.
        table.UseImageAsBackgroundCommand.Execute(null);
        Assert.Equal("Primero armá el mapa en el tablero; después ponele la imagen de fondo.", table.AssistantStatus);

        table.BoardEditor.ResizeMapCommand.Execute(null);
        table.UseImageAsBackgroundCommand.Execute(null);
        Assert.Equal(Path.GetFileName(table.Image!.Path), table.BoardEditor.State!.Background);
        Assert.True(table.BoardEditor.Board.HasBackground);
        Assert.True(table.IsBoardOpen);
        Assert.False(table.IsAssistantOpen);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    /// <summary>Draws when told to, so a test can see the board before and after the picture is ready.</summary>
    private sealed class SlowGenerator : IImageGenerator
    {
        private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<ImageRequest> Made { get; } = [];

        public void Finish() => _go.TrySetResult();

        public async Task GenerateAsync(ImageRequest request, string outputPath, ImageBackend backend, IReadOnlyList<string>? references = null,
            IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            await _go.Task;
            Made.Add(request);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
            await File.WriteAllBytesAsync(outputPath, PngBytes, cancellationToken);
        }
    }

    private sealed class ReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
