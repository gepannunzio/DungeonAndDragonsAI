using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>Tokens wear their portraits on the board and in the initiative strip, on the host's PC and in the players' apps.</summary>
public sealed class TokenPortraitTests : IDisposable
{
    private const string Code = "K7QM2X";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-token-portraits-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];

    private const string Fight = """
        {"map": {"width": 8, "height": 6}, "tokens": [{"name": "Bram", "side": "party", "pos": "B2", "initiative": 12},
         {"name": "Goblin 2", "side": "enemy", "pos": "F4", "initiative": 15}, {"name": "Lobo", "side": "enemy", "pos": "G5"}]}
        """;

    private const string GoblinPortrait = """{"kind": "portrait", "name": "Goblin", "title": "El goblin", "prompt": "A goblin with a rusty blade"}""";

    private static StoredMessage Dm(string text) => new() { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)] };

    private static Campaign Cave()
    {
        var campaign = TestData.NewCampaign("La cueva");
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("Entro."));
        campaign.Transcript.Add(Dm($"¡Goblins!\n```image\n{GoblinPortrait}\n```\n```board\n{Fight}\n```"));
        return campaign;
    }

    private static ChatViewModel Chat(string folder, IImageGenerator? generator = null, Campaign? campaign = null) =>
        new(campaign ?? Cave(), new FakeDmFactory(() => null),
            images: new ImageStudio(generator, () => new AppSettings { ImagesEnabled = true }, folder),
            settings: () => new AppSettings { BoardFog = false });

    private static string GoblinFile => new ImageRequest(ImageKind.Portrait, "A goblin with a rusty blade").Key + ".png";

    [Fact]
    public void A_token_wears_its_characters_portrait_or_the_one_the_DM_drew_for_its_name()
    {
        var folder = Path.Combine(_root, "host");
        var chat = Chat(folder);
        // Nothing drawn yet: initials.
        Assert.All(chat.Board.Tokens, t => Assert.False(t.HasPortrait));
        Assert.All(LobbySnapshot.From(chat).Board!.Tokens, t => Assert.Null(t.Portrait));

        // The player brings Bram's: the board looks again.
        var bram = ImageFiles.SaveOwnPortrait(folder, "Bram", PngBytes);
        chat.Board.RefreshPictures();
        Assert.Equal(Path.Combine(folder, bram), chat.Board.Tokens.Single(t => t.Name == "Bram").PortraitPath);
        // The initiative strip shows the same faces.
        Assert.Equal(Path.Combine(folder, bram), chat.Board.Initiative.Single(t => t.Name == "Bram").PortraitPath);

        // With the goblin's drawn, "Goblin 2" wears it too; the wolf has none.
        File.WriteAllBytes(Path.Combine(folder, GoblinFile), PngBytes);
        chat = Chat(folder);
        Assert.Equal(Path.Combine(folder, bram), chat.Board.Tokens.Single(t => t.Name == "Bram").PortraitPath);
        Assert.Equal(Path.Combine(folder, GoblinFile), chat.Board.Tokens.Single(t => t.Name == "Goblin 2").PortraitPath);
        Assert.False(chat.Board.Tokens.Single(t => t.Name == "Lobo").HasPortrait);

        var tokens = LobbySnapshot.From(chat).Board!.Tokens;
        Assert.Equal(bram, tokens.Single(t => t.Name == "Bram").Portrait);
        Assert.NotNull(tokens.Single(t => t.Name == "Bram").PortraitVersion);
        Assert.Equal(GoblinFile, tokens.Single(t => t.Name == "Goblin 2").Portrait);
        Assert.Null(tokens.Single(t => t.Name == "Lobo").Portrait);
    }

    [Fact]
    public async Task A_portrait_drawn_live_goes_on_its_token_once_it_is_ready()
    {
        var folder = Path.Combine(_root, "host");
        var generator = new SlowGenerator();
        var campaign = TestData.NewCampaign("La cueva");
        campaign.Party.Add(CharacterTests.Bram());
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new ReplyDm($"¡Goblins!\n```image\n{GoblinPortrait}\n```\n```board\n{Fight}\n```")),
            images: new ImageStudio(generator, () => new AppSettings { ImagesEnabled = true }, folder),
            settings: () => new AppSettings { BoardFog = false });
        chat.Input = "Entro a la cueva.";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.False(chat.Board.Tokens.Single(t => t.Name == "Goblin 2").HasPortrait);

        generator.Finish();
        await WaitFor(() => chat.Board.Tokens.Single(t => t.Name == "Goblin 2").HasPortrait);
        Assert.Equal(GoblinFile, LobbySnapshot.From(chat).Board!.Tokens.Single(t => t.Name == "Goblin 2").Portrait);
    }

    [Fact]
    public async Task The_players_app_brings_each_tokens_portrait_from_the_host()
    {
        var folder = Path.Combine(_root, "dm");
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "La cueva", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram());
        var studio = new ImageStudio(null, () => new AppSettings(), folder);
        var table = new DmTableViewModel(campaign, new DiceRoller(_ => 12), _ => Task.CompletedTask, room, save: _ => Task.CompletedTask, images: studio);
        Assert.True(host.ChooseSeat(ana, "Bram").Ok);
        var bram = ImageFiles.SaveOwnPortrait(folder, "Bram", PngBytes);

        table.BoardEditor.ResizeMapCommand.Execute(null);
        table.BoardEditor.AddPartyCommand.Execute(null);
        Assert.True(table.BoardEditor.Board.Tokens.Single().HasPortrait);
        // Not shown yet: no picture leaves.
        Assert.Null(host.ImageChunk(ana, bram, 0));
        table.BoardEditor.ShowToPlayersCommand.Execute(null);
        Assert.Equal(bram, host.View(ana)!.Board!.Tokens.Single().Portrait);
        Assert.NotNull(host.ImageChunk(ana, bram, 0));
        // Only pictures of the table that this player may see.
        File.WriteAllBytes(Path.Combine(folder, "secreto.png"), PngBytes);
        Assert.Null(host.ImageChunk(ana, "secreto.png", 0));

        var lobby = new FakeRemoteLobby(host);
        var player = Path.Combine(_root, "player");
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, imageFolder: player);
        // Asked for when the board draws it, then brought.
        Assert.Null(remote.Board.Tokens.Single().PortraitPath);
        await WaitFor(() => remote.Board.Tokens.Single().HasPortrait);
        var local = remote.Board.Tokens.Single().PortraitPath!;
        Assert.StartsWith(player, local);
        Assert.Equal(PngBytes, File.ReadAllBytes(local));
    }

    [Fact]
    public async Task The_human_DM_gives_every_token_of_a_creature_its_portrait()
    {
        var folder = Path.Combine(_root, "dm");
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "La cueva", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
            Board = """
                {"map": {"width": 8, "height": 6}, "tokens": [{"name": "Bram", "side": "party", "pos": "B2"},
                 {"name": "Trasgo 1", "side": "enemy", "pos": "F4", "creature": "Goblin"}, {"name": "Trasgo 2", "side": "enemy", "pos": "G4", "creature": "Goblin"},
                 {"name": "Sombra", "side": "enemy", "pos": "G5"}]}
                """,
            BoardShown = true,
        };
        campaign.Party.Add(CharacterTests.Bram());
        var table = new DmTableViewModel(campaign, new DiceRoller(_ => 12), _ => Task.CompletedTask, room, save: _ => Task.CompletedTask,
            images: new ImageStudio(null, () => new AppSettings(), folder));
        Assert.True(host.ChooseSeat(ana, "Bram").Ok);
        var board = table.BoardEditor;
        var picture = Path.Combine(_root, "pc", "trasgo.png");
        Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
        File.WriteAllBytes(picture, PngBytes);

        // A character's face comes from their sheet.
        board.SelectedToken = board.Tokens.Single(t => t.Name == "Bram");
        Assert.False(board.CanPortray);
        board.SelectedToken = board.Tokens.Single(t => t.Name == "Trasgo 1");
        Assert.True(board.CanPortray);
        Assert.False(board.HasTokenPortrait);
        await board.ChooseTokenPortraitCommand.ExecuteAsync(picture);
        Assert.Equal("Listo: todas las fichas de esa criatura llevan el retrato.", board.Status);
        Assert.True(board.HasTokenPortrait);
        // Both goblins wear it, the shadow keeps its initials, and the players get it.
        Assert.True(board.Board.Tokens.Single(t => t.Name == "Trasgo 2").HasPortrait);
        Assert.False(board.Board.Tokens.Single(t => t.Name == "Sombra").HasPortrait);
        var file = Path.GetFileName(ImageFiles.FindOwnPortrait(folder, ImageStudio.CreaturePortraitName("Goblin")))!;
        var seen = host.View(ana)!.Board!.Tokens;
        Assert.All(seen.Where(t => t.Name.StartsWith("Trasgo")), t => Assert.Equal(file, t.Portrait));
        Assert.NotNull(host.ImageChunk(ana, file, 0));

        // A token with no creature goes by its name; and the portrait can go.
        board.SelectedToken = board.Tokens.Single(t => t.Name == "Sombra");
        await board.ChooseTokenPortraitCommand.ExecuteAsync(picture);
        Assert.True(board.Board.Tokens.Single(t => t.Name == "Sombra").HasPortrait);
        board.SelectedToken = board.Tokens.Single(t => t.Name == "Trasgo 2");
        await board.ClearTokenPortraitCommand.ExecuteAsync(null);
        Assert.False(board.HasTokenPortrait);
        Assert.False(board.Board.Tokens.Single(t => t.Name == "Trasgo 1").HasPortrait);
        Assert.Null(host.View(ana)!.Board!.Tokens.Single(t => t.Name == "Trasgo 1").Portrait);

        // A file that is not a picture says why.
        var text = Path.Combine(_root, "pc", "nota.png");
        File.WriteAllText(text, "hola");
        await board.ChooseTokenPortraitCommand.ExecuteAsync(text);
        Assert.False(board.HasTokenPortrait);
        Assert.DoesNotContain("Listo", board.Status);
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

        public void Finish() => _go.TrySetResult();

        public async Task GenerateAsync(ImageRequest request, string outputPath, ImageBackend backend, IReadOnlyList<string>? references = null,
            IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            await _go.Task;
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
