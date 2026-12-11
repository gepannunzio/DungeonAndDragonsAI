using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// A change made now shows on the board's tokens: they slide over from their old square, pop in, and float the hit points they
/// lost or got back. A replay never moves anything.
/// </summary>
public sealed class BoardMotionTests
{
    private const string Code = "K7QM2X";

    private static string Board(string bram, int bramHp, string goblin, int goblinHp, string extra = "") => $$"""
        {"map": {"width": 8, "height": 6}, "tokens": [
          {"id": "bram", "name": "Bram", "side": "party", "pos": "{{bram}}", "hp": {{bramHp}}, "max_hp": 24},
          {"id": "goblin-1", "name": "Goblin 1", "side": "enemy", "pos": "{{goblin}}", "hp": {{goblinHp}}, "max_hp": 7}{{extra}}]}
        """;

    private static string Reply(string board) => $"La pelea sigue.\n```board\n{board}\n```";

    private static StoredMessage Dm(string text) => new() { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(text)] };

    private static ChatViewModel Chat(IDungeonMaster? dm, params string[] replies)
    {
        var campaign = TestData.NewCampaign("La cueva");
        campaign.Party.Add(CharacterTests.Bram());
        foreach (var reply in replies)
        {
            campaign.Transcript.Add(StoredMessage.UserText("Sigo."));
            campaign.Transcript.Add(Dm(reply));
        }
        return new ChatViewModel(campaign, new FakeDmFactory(() => dm), settings: () => new AppSettings { BoardFog = false });
    }

    private static BoardTokenViewModel Token(CombatBoardViewModel board, string id) => board.Tokens.Single(t => t.Id == id);

    [Fact]
    public async Task A_reply_that_just_came_in_moves_hurts_and_brings_tokens_a_replay_does_not()
    {
        // Opened again: the board is as the story left it, nothing moves.
        var chat = Chat(new ReplyDm(Reply(Board("B3", 15, "D4", 7, """, {"id": "wolf", "name": "Lobo", "side": "enemy", "pos": "H6"}"""))),
            Reply(Board("B2", 20, "F4", 7)), Reply(Board("B2", 20, "E4", 7)));
        Assert.All(chat.Board.Tokens, t =>
        {
            Assert.False(t.Slides);
            Assert.False(t.Appears);
            Assert.Null(t.HitPointsChange);
            Assert.Equal(TokenPulse.None, t.Pulse);
        });

        chat.Input = "Ataco al goblin.";
        await chat.SendCommand.ExecuteAsync(null);
        var bram = Token(chat.Board, "bram");
        Assert.Equal(0, bram.SlideX);
        Assert.Equal(-CombatBoardViewModel.CellSize, bram.SlideY);
        Assert.Equal(-5, bram.HitPointsChange);
        Assert.Equal("−5", bram.HitPointsChangeText);
        Assert.Equal(TokenPulse.Hurt, bram.Pulse);
        var goblin = Token(chat.Board, "goblin-1");
        Assert.Equal(CombatBoardViewModel.CellSize, goblin.SlideX);
        Assert.Null(goblin.HitPointsChange);
        Assert.True(Token(chat.Board, "wolf").Appears);
        Assert.False(bram.Appears);
    }

    [Fact]
    public async Task A_token_the_player_dragged_stays_put_and_hit_points_back_or_a_fall_show()
    {
        var dm = new QueueDm(Reply(Board("C2", 24, "E4", 0)), Reply(Board("C2", 24, "E4", 0)));
        var chat = Chat(dm, Reply(Board("B2", 20, "E4", 7)));
        var bram = Token(chat.Board, "bram");
        Assert.True(chat.Board.TryMove(bram, 2, 1));
        chat.Input += " y lo golpeo.";
        await chat.SendCommand.ExecuteAsync(null);

        // Already where the player put him: no slide; the goblin falls.
        bram = Token(chat.Board, "bram");
        Assert.False(bram.Slides);
        Assert.Equal(4, bram.HitPointsChange);
        Assert.Equal("+4", bram.HitPointsChangeText);
        Assert.True(bram.IsHealing);
        Assert.Equal(TokenPulse.Heal, bram.Pulse);
        var goblin = Token(chat.Board, "goblin-1");
        Assert.True(goblin.JustFell);
        Assert.Equal(-7, goblin.HitPointsChange);
        Assert.Equal(TokenPulse.Hurt, goblin.Pulse);

        // The same board again: nothing new to show.
        chat.Input = "Respiro.";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.All(chat.Board.Tokens, t => Assert.Equal(TokenPulse.None, t.Pulse));
        Assert.False(Token(chat.Board, "goblin-1").JustFell);
    }

    [Fact]
    public void Another_map_or_a_fight_that_starts_just_shows()
    {
        var board = new CombatBoardViewModel(_ => false, (_, _) => { });
        board.Apply(BoardBlock.Parse(Board("B2", 20, "F4", 7), null)!, live: true);
        Assert.All(board.Tokens, t => Assert.False(t.Appears || t.Slides));

        var bigger = BoardBlock.Parse(Board("B3", 10, "F5", 7).Replace("\"width\": 8", "\"width\": 10"), board.State)!;
        board.Apply(bigger, live: true);
        Assert.All(board.Tokens, t => Assert.False(t.Slides));
        // A creature's hit points the players do not know float nothing; its fall still shows.
        var hidden = BoardBlock.Parse("""
            {"map": {"width": 10, "height": 6}, "tokens": [{"id": "goblin-1", "name": "Goblin 1", "side": "enemy", "pos": "F5"}]}
            """, null)!;
        board.Apply(hidden, live: false);
        board.Apply(BoardBlock.Parse("""{"tokens": [{"id": "goblin-1", "name": "Goblin 1", "side": "enemy", "pos": "F5", "hp": 0}]}""", hidden.State)!, live: true);
        Assert.Null(board.Tokens.Single().HitPointsChange);
        Assert.True(board.Tokens.Single().JustFell);
    }

    [Fact]
    public async Task The_DMs_hand_and_the_hosts_new_board_show_on_the_players_app()
    {
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "La cueva", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
            Board = Board("B2", 20, "F4", 7),
            BoardShown = true,
        };
        campaign.Party.Add(CharacterTests.Bram());
        var table = new DmTableViewModel(campaign, new DiceRoller(_ => 12), _ => Task.CompletedTask, room, save: _ => Task.CompletedTask);
        Assert.True(host.ChooseSeat(ana, "Bram").Ok);
        // The table opens as it was.
        Assert.All(table.BoardEditor.Board.Tokens, t => Assert.Equal(TokenPulse.None, t.Pulse));

        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, imageFolder: Path.Combine(Path.GetTempPath(), "dndai-motion-" + Guid.NewGuid().ToString("N")));
        Assert.NotNull(remote.Board.State);
        Assert.All(remote.Board.Tokens, t => Assert.False(t.Appears || t.Slides));

        // The DM hurts the goblin on their board; then Bram, whose hit points Ana sees, live on her board.
        var board = table.BoardEditor;
        board.SelectedToken = board.Tokens.Single(t => t.Id == "goblin-1");
        board.Amount = 6;
        board.DamageCommand.Execute(null);
        Assert.Equal(-6, Token(board.Board, "goblin-1").HitPointsChange);
        Assert.Equal(TokenPulse.Hurt, Token(board.Board, "goblin-1").Pulse);
        remote.Start();
        board.SelectedToken = board.Tokens.Single(t => t.Id == "bram");
        board.DamageCommand.Execute(null);
        await WaitFor(() => remote.Board.Tokens.SingleOrDefault(t => t.Id == "bram")?.HitPointsChange == -6);
        await remote.DisposeAsync();
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class ReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }

    private sealed class QueueDm(params string[] replies) : IDungeonMaster
    {
        private readonly Queue<string> _replies = new(replies);

        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(_replies.Dequeue(), DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
