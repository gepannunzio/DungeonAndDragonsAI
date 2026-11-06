using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// German's second round of observations (2026-11-06): the portrait picked while making a character, big creatures on the
/// board, the dice everyone sees roll (a creature's bonuses stay with the DM), and painting the map by dragging.
/// </summary>
public class ObservationsRound2Tests
{
    private const string Code = "K7QM2X";

    private static byte[] Png(int size = 64)
    {
        var bytes = new byte[size];
        new Random(size).NextBytes(bytes);
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        return bytes;
    }

    private static BoardToken Ogre(GridPos pos) => new() { Id = "ogro", Name = "Ogro", Pos = pos, Size = 2, Speed = 40 };

    private static BoardToken Hero(GridPos pos) => new() { Id = "bram", Name = "Bram", Side = TokenSide.Party, Pos = pos, Speed = 30 };

    // --- Big creatures --------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_size_of_a_creature_follows_the_srd_size_table()
    {
        Assert.Equal(1, Monster.SquaresFor("Medium Humanoid"));
        Assert.Equal(1, Monster.SquaresFor("Small or Medium Humanoid"));
        Assert.Equal(2, Monster.SquaresFor("Large Giant"));
        Assert.Equal(3, Monster.SquaresFor("Huge Dragon"));
        Assert.Equal(4, Monster.SquaresFor("Gargantuan Monstrosity"));
        Assert.Equal(2, Monster.SquaresFor("Grande gigante"));
        var ogre = Bestiary.For(RulesEdition.Revised2024).First(m => m.Name == "Ogre");
        Assert.Equal(2, ogre.Squares);
        Assert.Equal(1, new BoardToken { Id = "a", Name = "a", Size = 0 }.Size);
        Assert.Equal(BoardToken.MaxSize, new BoardToken { Id = "a", Name = "a", Size = 9 }.Size);
    }

    [Fact]
    public void A_big_token_covers_its_squares_fits_the_map_and_blocks_them()
    {
        var ogre = Ogre(new GridPos(3, 3));
        Assert.Equal(new HashSet<GridPos> { new(3, 3), new(4, 3), new(3, 4), new(4, 4) }, ogre.Squares.ToHashSet());
        Assert.True(ogre.Covers(new GridPos(4, 4)));
        Assert.False(ogre.Covers(new GridPos(5, 4)));
        var hero = Hero(new GridPos(6, 3));
        // The gap between them, not the corners: one square between is 10 feet away.
        Assert.Equal(10, ogre.FeetTo(hero));
        var state = new BoardState { Width = 8, Height = 8, Tokens = [ogre, hero] };
        Assert.Same(ogre, state.TokenAt(new GridPos(4, 4)));
        Assert.False(state.Fits(ogre, new GridPos(7, 0)));
        Assert.True(state.Fits(ogre, new GridPos(6, 0)));

        // The hero cannot end on any of the ogre's squares; the ogre cannot step half off the map.
        Assert.True(BoardRules.Occupied(state, hero, new GridPos(4, 4)));
        Assert.NotNull(BoardRules.Check(state, hero, new GridPos(4, 4)).Refusal);
        Assert.Equal("Ogro no entra ahí: ocupa 2×2 casillas.", BoardRules.Check(state, ogre, new GridPos(7, 3)).Refusal);
        // A wall under any of its squares stops it.
        var walled = state with { Terrain = new Dictionary<GridPos, TerrainKind> { [new GridPos(4, 6)] = TerrainKind.Wall } };
        Assert.NotNull(BoardRules.Check(walled, ogre, new GridPos(3, 5)).Refusal);
        Assert.Null(BoardRules.Check(walled, ogre, new GridPos(1, 5)).Refusal);
    }

    [Fact]
    public void A_big_token_is_placed_whole_and_its_size_is_kept_in_the_board_block()
    {
        var state = new BoardState { Width = 6, Height = 6 };
        var placed = BoardEdits.Add(state, Ogre(default))!;
        var ogre = placed.Tokens.Single();
        // Enemies start from the right edge, all of it on the map.
        Assert.Equal(new GridPos(4, 0), ogre.Pos);
        Assert.True(placed.Fits(ogre, ogre.Pos));

        var block = BoardBlock.Write(placed)!;
        Assert.Contains("\"size\":2", block.Replace(" ", ""));
        Assert.Equal(2, BoardBlock.Parse(block, null)!.State!.Tokens.Single().Size);
        // A board saved before sizes reads as one square each.
        var old = BoardBlock.Parse("{\"map\":{\"width\":5,\"height\":5},\"tokens\":[{\"id\":\"orc\",\"name\":\"Orco\",\"side\":\"enemy\",\"pos\":\"B2\"}]}", null)!;
        Assert.Equal(1, old.State!.Tokens.Single().Size);
        Assert.DoesNotContain("size", BoardBlock.Write(old.State)!);

        // A smaller map keeps only what still fits.
        Assert.Empty(BoardEdits.Resize(placed, 5, 5).Tokens);
    }

    [Fact]
    public void The_dm_adds_a_big_creature_with_its_size()
    {
        var board = new DmBoardViewModel(RulesEdition.Revised2024, null, new DiceRoller(_ => 10), () => [], (_, _, _) => { }, _ => { });
        board.ResizeMapCommand.Execute(null);
        board.MonsterFilter = "ogre";
        board.MonsterCount = 1;
        board.AddMonstersCommand.Execute(null);
        var token = board.State!.Tokens.Single();
        Assert.Equal(2, token.Size);
        var drawn = board.Board.Tokens.Single();
        Assert.Equal(2, drawn.Size);
        Assert.Equal(2 * CombatBoardViewModel.CellSize, drawn.Span);
    }

    // --- Painting --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_drag_fills_every_square_it_crosses()
    {
        var line = CombatBoardViewModel.Line(new GridPos(0, 0), new GridPos(4, 2)).ToList();
        Assert.Equal(new GridPos(4, 2), line[^1]);
        Assert.DoesNotContain(new GridPos(0, 0), line);
        // Each step touches the one before it.
        var previous = new GridPos(0, 0);
        foreach (var step in line)
        {
            Assert.True(Math.Abs(step.Col - previous.Col) <= 1 && Math.Abs(step.Row - previous.Row) <= 1);
            previous = step;
        }
    }

    [Fact]
    public void A_painted_stroke_is_drawn_square_by_square_and_kept_once_at_the_end()
    {
        var changes = 0;
        var board = new DmBoardViewModel(RulesEdition.Revised2024, null, new DiceRoller(_ => 10), () => [], (_, _, _) => changes++, _ => { });
        board.ResizeMapCommand.Execute(null);
        changes = 0;
        board.SelectedTool = board.Tools.Single(t => t.Kind == TerrainKind.Wall);
        var cells = board.Board.Cells.ToList();
        board.Board.ClickCell(1, 1);
        board.Board.DragCell(5, 1);
        board.Board.DragCell(5, 1);
        // Drawn as it goes, the same cells (only the painted ones change), and nothing kept yet.
        Assert.All(Enumerable.Range(1, 5), col => Assert.Equal(TerrainKind.Wall, board.State!.TerrainAt(new GridPos(col, 1))));
        Assert.Equal(0, changes);
        Assert.Equal(cells.Count, board.Board.Cells.Count);
        Assert.Same(cells[0], board.Board.Cells[0]);
        board.Board.EndStroke();
        Assert.Equal(1, changes);
        // Letting go twice keeps it once.
        board.Board.EndStroke();
        Assert.Equal(1, changes);
    }

    // --- Dice ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_creature_roll_shows_the_total_without_its_bonuses()
    {
        var roll = new DiceRoll(new DiceExpression(1, 20, 5), [20], [20]);
        Assert.Equal("Garra: 25 (¡20 natural!)", roll.DescribeTotal("Garra"));
        Assert.Equal("7 con ventaja", new DiceRoll(new DiceExpression(1, 20, 2), [5, 3], [5], RollMode.Advantage).DescribeTotal());
        Assert.DoesNotContain("+5", roll.DescribeTotal("Garra"));
    }

    [Fact]
    public void The_hosts_rolls_fly_for_everyone_or_only_for_one_seat_and_a_creatures_hides_its_bonuses()
    {
        var host = LobbyHost.Room(Code);
        host.AttachCampaign(this, new CampaignSettings { Name = "Mina", Dm = DmKind.Human }, [new LobbySeat("Lira", ""), new LobbySeat("Bram", "")], null, null, ["Lira", "Bram"]);
        var ana = host.Join("Ana", Code, null).Token!;
        var leo = host.Join("Leo", Code, null).Token!;
        Assert.True(host.ChooseSeat(ana, "Lira").Ok);
        Assert.True(host.ChooseSeat(leo, "Bram").Ok);
        var claw = host.RecordHostRoll(new DiceRoll(new DiceExpression(1, 20, 5), [12], [12]), "Garra", hideDetail: true)!;
        Assert.Equal("🎲 Garra: 17", claw.Line);
        Assert.Contains(host.View(leo)!.Rolls!, r => r.Id == claw.Id);

        var whisper = host.RecordHostRoll(new DiceRoll(new DiceExpression(1, 6), [4], [4]), "Daño", toSeat: "Lira")!;
        Assert.True(whisper.Private);
        Assert.Contains(host.View(ana)!.Rolls!, r => r.Id == whisper.Id);
        Assert.DoesNotContain(host.View(leo)!.Rolls!, r => r.Id == whisper.Id);
        // Nobody plays the seat: nobody to show it to.
        Assert.Null(host.RecordHostRoll(new DiceRoll(new DiceExpression(1, 6), [4], [4]), "Daño", toSeat: "Ilse"));
    }

    [Fact]
    public void The_dm_keeps_a_creature_rolls_detail_and_old_lines_still_load()
    {
        var message = new TableMessage { Speaker = "DM", Text = "🎲 Garra: 17", DmDetail = "🎲 Garra: d20+5 = 17 (12+5)", Kind = TableMessageKind.Roll, FromDm = true };
        var campaign = new Campaign { Settings = new CampaignSettings { Name = "Mina", Dm = DmKind.Human }, SystemPrompt = "" };
        var table = new DmTableViewModel(campaign);
        Assert.Equal("🎲 Garra: d20+5 = 17 (12+5)", table.ToEntry(message).Text);
        var old = JsonSerializer.Deserialize<TableMessage>("{\"Speaker\":\"DM\",\"Text\":\"🎲 Daño: 4\",\"Kind\":\"Roll\"}",
            new JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        Assert.Null(old.DmDetail);
        Assert.Equal("🎲 Daño: 4", table.ToEntry(old).Text);
        var token = JsonSerializer.Deserialize<BoardToken>("{\"Id\":\"a\",\"Name\":\"Orco\"}")!;
        Assert.Equal(1, token.Size);
    }

    // --- The portrait picked while making the character ------------------------------------------------------------------------

    [Fact]
    public void A_portrait_picked_in_the_creation_paper_goes_on_the_sheet_and_with_the_new_campaign()
    {
        var folder = Path.Combine(Path.GetTempPath(), "dndai-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "lira.png");
        File.WriteAllBytes(path, Png());
        var form = new NewCampaignViewModel(new InMemoryCampaignStore(), new CampaignFactory(TestData.Content, new InMemorySettingsStore(), RulesFolders.Under("data")),
            new FakeGenerators(), new DiceRoller(), _ => Task.CompletedTask, () => { }) { Name = "Mina" };
        form.NextCommand.Execute(null);
        var editor = form.Party[0];
        editor.Name = "Lira";
        editor.ChoosePortraitCommand.Execute(path);
        Assert.True(editor.HasPortrait);
        Assert.Null(editor.PortraitStatus);
        Assert.Equal(path, editor.Preview.Portrait?.Path);
        Assert.Equal(Png(), form.OwnPortraits["Lira"]);

        // Not a picture: it says so and keeps none.
        var text = Path.Combine(folder, "nota.png");
        File.WriteAllText(text, "hola");
        editor.ClearPortraitCommand.Execute(null);
        editor.ChoosePortraitCommand.Execute(text);
        Assert.False(editor.HasPortrait);
        Assert.NotNull(editor.PortraitStatus);
        Assert.Empty(form.OwnPortraits);
        Directory.Delete(folder, true);
    }

    [Fact]
    public void Big_creatures_keep_their_size_on_the_players_boards()
    {
        // German, 2026-11-06: "Las fichas en los otros players que no son el DM no ven las fichas del mismo size que el DM".
        var state = new BoardState { Width = 10, Height = 10, Tokens = [Ogre(new GridPos(2, 2)), Hero(new GridPos(0, 0))] };
        foreach (var hide in new[] { true, false })
        {
            var board = LobbyBoard.From(state, hideOthers: hide)!;
            var json = JsonSerializer.Serialize(board, LobbyRpc.Json);
            var back = JsonSerializer.Deserialize<LobbyBoard>(json, LobbyRpc.Json)!.ToState();
            Assert.Equal(2, back.Tokens.Single(t => t.Id == "ogro").Size);
            Assert.Equal(1, back.Tokens.Single(t => t.Id == "bram").Size);
            Assert.NotNull(back.TokenAt(new GridPos(3, 3)));
        }
    }

    [Fact]
    public async Task A_click_on_a_sheet_only_sets_the_dice_up_and_tirar_rolls_it()
    {
        // German, 2026-11-06: "solo deberia configurar los dados y la tirada solo se deberia de poder hacer con el boton Tirar".
        var sent = new List<string>();
        var tray = new DiceTrayViewModel(new DiceRoller(_ => 7), sent.Add, _ => Task.CompletedTask);
        var prepared = 0;
        tray.Prepared += () => prepared++;
        object context = "pedido";
        object? seen = null;
        tray.Rolled += (_, _) => seen = tray.Context;

        tray.Prepare("Bram, Sigilo", new DiceExpression(1, 20, 3), context);
        Assert.Equal(1, prepared);
        Assert.Empty(sent);
        Assert.Null(tray.LastRoll);
        Assert.Equal("d20+3", tray.Expression.ToString());
        Assert.Equal("Bram, Sigilo", tray.Label);

        // The player can still change it before rolling.
        tray.Mode = tray.ModeOptions[1];
        tray.IncreaseModifierCommand.Execute(null);
        await tray.RollCommand.ExecuteAsync(null);
        Assert.Single(sent);
        Assert.Equal(4, tray.LastRoll!.Expression.Modifier);
        Assert.Equal(RollMode.Advantage, tray.LastRoll.Mode);
        Assert.Same(context, seen);
        Assert.Null(tray.Context);
        Assert.Null(tray.Label);

        // Picking another die by hand drops what the sheet set up.
        tray.Prepare("Bram, Atletismo", new DiceExpression(1, 20, 5), context);
        tray.SelectDieCommand.Execute(6);
        Assert.Null(tray.Label);
        Assert.Null(tray.Context);
    }
}
