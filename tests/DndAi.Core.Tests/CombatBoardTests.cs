using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public sealed class CombatBoardTests
{
    private const string Opening = """
        Los goblins salen de la niebla.

        ```board
        {
          "map": { "width": 6, "height": 5, "terrain": [ { "area": "A1:F1", "kind": "wall" }, { "area": "C3", "kind": "difficult" } ] },
          "round": 1,
          "turn": "bram",
          "tokens": [
            { "id": "bram", "name": "Bram", "side": "party", "pos": "B3", "hp": 12, "max_hp": 12, "ac": 16, "initiative": 12, "speed": 30 },
            { "id": "ilse", "name": "Ilse", "side": "party", "pos": "A4", "hp": 9, "max_hp": 10, "initiative": 8 },
            { "name": "Goblin 1", "side": "enemy", "pos": "E3", "hp": 7, "max_hp": 7, "initiative": 17, "conditions": ["prone"] },
            { "name": "Sin casilla", "pos": "Z9" }
          ]
        }
        ```

        ¿Qué hace Bram?
        """;

    [Theory]
    [InlineData("A1", 0, 0)]
    [InlineData("c4", 2, 3)]
    [InlineData(" Z26 ", 25, 25)]
    public void Squares_parse_like_chess(string text, int col, int row)
    {
        Assert.True(GridPos.TryParse(text, out var pos));
        Assert.Equal(new GridPos(col, row), pos);
        Assert.Equal(text.Trim().ToUpperInvariant(), pos.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("4C")]
    [InlineData("A0")]
    [InlineData("AA1")]
    public void Bad_squares_are_rejected(string text)
    {
        Assert.False(GridPos.TryParse(text, out _));
    }

    [Fact]
    public void Every_square_is_five_feet_even_diagonally()
    {
        Assert.Equal(15, new GridPos(1, 2).FeetTo(new GridPos(4, 4)));
        Assert.Equal(0, new GridPos(1, 2).FeetTo(new GridPos(1, 2)));
    }

    [Fact]
    public void The_block_is_taken_out_of_the_narration_and_read()
    {
        var (narration, update) = BoardBlock.Extract(Opening, null);

        Assert.Equal("Los goblins salen de la niebla.\n\n¿Qué hace Bram?", narration);
        var state = update!.State!;
        Assert.Equal((6, 5), (state.Width, state.Height));
        Assert.Equal(TerrainKind.Wall, state.TerrainAt(new GridPos(5, 0)));
        Assert.Equal(TerrainKind.Difficult, state.TerrainAt(new GridPos(2, 2)));
        Assert.Equal(TerrainKind.Open, state.TerrainAt(new GridPos(2, 3)));
        Assert.Equal(["bram", "ilse", "goblin 1"], state.Tokens.Select(t => t.Id));
        Assert.Equal(["goblin 1", "bram", "ilse"], state.InitiativeOrder.Select(t => t.Id));
        Assert.Equal("bram", state.Turn);
        Assert.Equal(["prone"], state.Tokens[2].Conditions);
    }

    [Fact]
    public void Windows_line_endings_do_not_leave_gaps()
    {
        var (narration, update) = BoardBlock.Extract(Opening.Replace("\r\n", "\n").Replace("\n", "\r\n"), null);

        Assert.Equal("Los goblins salen de la niebla.\n\n¿Qué hace Bram?", narration);
        Assert.NotNull(update?.State);
    }

    [Fact]
    public void A_block_without_a_map_keeps_the_previous_one_and_end_clears_it()
    {
        var first = BoardBlock.Extract(Opening, null).Update!.State;

        var (_, next) = BoardBlock.Extract("El goblin cae.\n```board\n{\"round\":2,\"turn\":\"bram\",\"tokens\":[{\"id\":\"bram\",\"name\":\"Bram\",\"side\":\"party\",\"pos\":\"C3\"}]}\n```", first);
        var (narration, end) = BoardBlock.Extract("Silencio.\n\n```board\n{ \"end\": true }\n```", next!.State);

        Assert.Equal(first!.Terrain, next.State!.Terrain);
        Assert.Equal(2, next.State.Round);
        Assert.Single(next.State.Tokens);
        Assert.True(end!.Ended);
        Assert.Equal("Silencio.", narration);
    }

    [Theory]
    [InlineData("```board\nnot json\n```")]
    [InlineData("```board\n[1, 2]\n```")]
    public void A_broken_block_is_hidden_but_ignored(string text)
    {
        var (narration, update) = BoardBlock.Extract("Algo pasa.\n" + text, null);

        Assert.Equal("Algo pasa.", narration);
        Assert.Null(update);
    }

    [Fact]
    public void Replies_without_a_block_are_untouched()
    {
        var (narration, update) = BoardBlock.Extract("Usá `d20+3` para **Sigilo**.", null);

        Assert.Equal("Usá `d20+3` para **Sigilo**.", narration);
        Assert.Null(update);
    }

    [Fact]
    public void New_campaigns_teach_the_dm_the_board_format()
    {
        var prompt = SystemPromptBuilder.Build(new() { Name = "X" }, TestData.Content, DmEngine.ClaudeCode, "srd");

        Assert.Contains("# Combat board", prompt);
        Assert.Contains("```board", prompt);
        Assert.Contains("🗺 Bram: B3 → E5 (15 pies)", prompt);
        Assert.Contains("{ \"end\": true }", prompt);
        Assert.Contains("\"awaiting_roll\": true", prompt);
        // The example in the prompt must itself be a valid block.
        Assert.NotNull(BoardBlock.Extract(prompt, null).Update?.State);
    }

    private static (ChatViewModel Chat, CombatBoardViewModel Board) OpenChat(string dmReply, params Character[] party)
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.AddRange(party);
        campaign.Transcript.Add(StoredMessage.UserText("start", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(dmReply)] });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null));
        return (chat, chat.Board);
    }

    [Fact]
    public void Reopening_a_campaign_restores_the_board_and_hides_the_block()
    {
        var (chat, board) = OpenChat(Opening, CharacterTests.Bram(), CharacterTests.Bram(CharacterController.Claude) with { Name = "Ilse" });

        Assert.Equal("Los goblins salen de la niebla.\n\n¿Qué hace Bram?", Assert.Single(chat.Entries).Text);
        Assert.True(board.IsActive);
        Assert.Equal(30, board.Cells.Count);
        Assert.Equal(["A", "B", "C", "D", "E", "F"], board.ColumnLabels.Select(l => l.Text));
        Assert.Equal("Ronda 1 · Turno de Bram", board.Header);
        Assert.Equal(["Goblin 1", "Bram", "Ilse"], board.Initiative.Select(t => t.Name));

        var bram = board.Tokens.Single(t => t.Name == "Bram");
        Assert.True(bram.CanMove);
        Assert.False(board.Tokens.Single(t => t.Name == "Ilse").CanMove);
        Assert.False(board.Tokens.Single(t => t.Name == "Goblin 1").CanMove);
        Assert.Equal("G1", board.Tokens.Single(t => t.Name == "Goblin 1").Initials);
        Assert.Equal("Br", bram.Initials);
        Assert.Equal(0.9, board.Tokens.Single(t => t.Name == "Ilse").HitPointsFraction);
        Assert.Equal("12/12 PV · CA 16 · Init 12", bram.Details);
    }

    [Fact]
    public void Dragging_a_token_writes_one_move_line_that_later_drags_replace()
    {
        var (chat, board) = OpenChat(Opening, CharacterTests.Bram());
        var bram = board.Tokens.Single(t => t.Name == "Bram");
        chat.Input = "Cargo contra el goblin.";

        Assert.True(board.TryMove(bram, 3, 3));
        Assert.Equal("Cargo contra el goblin.\n🗺 Bram: B3 → D4 (10 pies)", chat.Input);
        Assert.True(bram.HasMoved);
        Assert.Equal(120, bram.Left);

        Assert.True(board.TryMove(bram, 3, 2));
        Assert.Equal("Cargo contra el goblin.\n🗺 Bram: B3 → D3 (10 pies)", chat.Input);

        Assert.True(board.TryMove(bram, 1, 2));
        Assert.Equal("Cargo contra el goblin.", chat.Input);
        Assert.False(bram.HasMoved);
    }

    [Fact]
    public void Walls_occupied_squares_and_the_edge_stop_a_move()
    {
        var (chat, board) = OpenChat(Opening, CharacterTests.Bram());
        var bram = board.Tokens.Single(t => t.Name == "Bram");

        Assert.False(board.TryMove(bram, 1, 0));
        Assert.Equal("No se puede entrar en una pared.", board.Notice);
        Assert.False(board.TryMove(bram, 4, 2));
        Assert.Equal("Esa casilla está ocupada.", board.Notice);
        Assert.False(board.TryMove(bram, 6, 2));
        Assert.Equal("Esa casilla está fuera del mapa.", board.Notice);
        Assert.False(board.TryMove(board.Tokens.Single(t => t.Name == "Goblin 1"), 4, 3));
        Assert.Equal("", chat.Input);
        Assert.Equal(new GridPos(1, 2), bram.Pos);
    }

    [Fact]
    public void The_legend_lists_only_what_is_on_the_map()
    {
        var (_, board) = OpenChat(Opening, CharacterTests.Bram());

        Assert.Equal(["Suelo", "Pared", "Terreno difícil", "Grupo", "Enemigo", "Anillo dorado: le toca"], board.Legend.Select(l => l.Label));
        Assert.Equal(["FloorBrush", "WallBrush", "DifficultBrush", "PartyTokenBrush", "EnemyTokenBrush", "AccentBrush"], board.Legend.Select(l => l.Brush));
        Assert.Equal("C3 · Terreno difícil", board.Cells.Single(c => c.Col == 2 && c.Row == 2).Tooltip);
    }

    [Fact]
    public void Tokens_only_move_on_their_turn()
    {
        var (_, board) = OpenChat(Opening.Replace("\"turn\": \"bram\"", "\"turn\": \"Goblin 1\""), CharacterTests.Bram());
        var bram = board.Tokens.Single(t => t.Name == "Bram");

        Assert.False(bram.CanMove);
        Assert.False(board.BeginDrag(bram));
        Assert.Equal("No es el turno de Bram.", board.Notice);
        Assert.False(board.TryMove(bram, 2, 3));
    }

    [Fact]
    public void Nothing_moves_while_the_dm_waits_for_a_roll()
    {
        var waiting = Opening.Replace("\"round\": 1,", "\"round\": 1, \"awaiting_roll\": true,");
        var (chat, board) = OpenChat(waiting, CharacterTests.Bram());
        var bram = board.Tokens.Single(t => t.Name == "Bram");

        Assert.False(bram.CanMove);
        Assert.False(board.BeginDrag(bram));
        Assert.Equal("El DM está esperando tu tirada. Tirá antes de mover.", board.Notice);
        Assert.False(board.TryMove(bram, 2, 3));
        Assert.Equal("", chat.Input);
    }

    [Theory]
    [InlineData("**Tirá iniciativa: d20 + 1** y empezamos.", true)]
    [InlineData("Tira el daño: d8 + 3.", true)]
    [InlineData("Hacé una tirada de salvación de Destreza.", true)]
    [InlineData("Roll a Dexterity saving throw.", true)]
    [InlineData("Tirá una prueba de Atletismo.", true)]
    [InlineData("`[Goblin ataca: d20+4 = 15 vs CA 16, falla]` El goblin tira la cimitarra al suelo.", false)]
    [InlineData("El goblin cae. ¿Qué hace Bram?", false)]
    public void Replies_that_ask_for_a_roll_are_spotted(string narration, bool asking)
    {
        Assert.Equal(asking, RollRequest.IsAsking(narration));
    }

    [Fact]
    public async Task Older_dms_asking_for_a_roll_lock_the_board_until_the_next_reply()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        var dm = new ScriptedDm(new Queue<string>([Opening.Replace("¿Qué hace Bram?", "Tirá ataque: d20+5."), "Le das. ¿Y ahora?"]));
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm));

        await chat.StartAsync();
        var bram = chat.Board.Tokens.Single(t => t.Name == "Bram");
        Assert.True(chat.Board.State!.AwaitingRoll);
        Assert.False(bram.CanMove);

        chat.Input = "🎲 Bram, Ataque: d20+5 = 17 (12+5)";
        await chat.SendCommand.ExecuteAsync(null);

        Assert.False(chat.Board.State!.AwaitingRoll);
        Assert.True(bram.CanMove);
    }

    [Fact]
    public async Task The_board_is_locked_while_the_dm_answers()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        var gate = new TaskCompletionSource<DmTurnResult>();
        var dm = new GatedDm(Opening, gate.Task);
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm));
        await chat.StartAsync();
        var bram = chat.Board.Tokens.Single(t => t.Name == "Bram");

        chat.Input = "Espero.";
        var sending = chat.SendCommand.ExecuteAsync(null);
        Assert.True(chat.Board.IsLocked);
        Assert.False(bram.CanMove);
        Assert.False(chat.Board.BeginDrag(bram));
        Assert.Equal("Esperá la respuesta del DM.", chat.Board.Notice);

        gate.SetResult(new DmTurnResult("Nada pasa.", DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
        await sending;
        Assert.False(chat.Board.IsLocked);
        Assert.True(bram.CanMove);
    }

    private sealed class GatedDm(string opening, Task<DmTurnResult> next) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(DndAi.Core.Campaigns.Campaign _, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DmTurnResult(opening, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));

        public Task<DmTurnResult> SendPlayerMessageAsync(DndAi.Core.Campaigns.Campaign _, string text, string? appNote = null, CancellationToken cancellationToken = default) => next;
    }

    [Fact]
    public void Moving_past_the_speed_warns_but_lets_the_dm_decide()
    {
        var wide = Opening.Replace("\"width\": 6", "\"width\": 12");
        var (chat, board) = OpenChat(wide, CharacterTests.Bram());

        Assert.True(board.TryMove(board.Tokens.Single(t => t.Name == "Bram"), 9, 3));

        Assert.Contains("40 pies y su velocidad es 30", board.Notice);
        Assert.EndsWith("(40 pies)", chat.Input);
    }

    [Fact]
    public void Without_sheets_the_player_moves_the_whole_party()
    {
        var (_, board) = OpenChat(Opening);

        Assert.All(board.Tokens.Where(t => t.Side == TokenSide.Party), t => Assert.True(t.IsPlayers));
    }

    [Fact]
    public async Task A_new_reply_updates_the_board_and_ending_combat_hides_it()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        var replies = new Queue<string>([Opening, "Ganaste.\n```board\n{\"end\": true}\n```"]);
        var dm = new ScriptedDm(replies);
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm));

        await chat.StartAsync();
        Assert.True(chat.Board.IsActive);
        chat.Board.TryMove(chat.Board.Tokens.Single(t => t.Name == "Bram"), 2, 3);
        await chat.SendCommand.ExecuteAsync(null);

        Assert.Equal("🗺 Bram: B3 → C4 (5 pies)", dm.Received.Single());
        Assert.False(chat.Board.IsActive);
        Assert.Empty(chat.Board.Tokens);
        Assert.Equal("Ganaste.", chat.Entries[^1].Text);
    }

    private sealed class ScriptedDm(Queue<string> replies) : IDungeonMaster
    {
        public List<string> Received { get; } = [];

        public Task<DmTurnResult> StartCampaignAsync(DndAi.Core.Campaigns.Campaign _, CancellationToken cancellationToken = default) => Next();

        public Task<DmTurnResult> SendPlayerMessageAsync(DndAi.Core.Campaigns.Campaign _, string text, string? appNote = null, CancellationToken cancellationToken = default)
        {
            Received.Add(text);
            return Next();
        }

        private Task<DmTurnResult> Next() => Task.FromResult(new DmTurnResult(replies.Dequeue(), DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
