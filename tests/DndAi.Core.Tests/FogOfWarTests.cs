using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// Fog of war: on the board Claude runs, the party sees what its characters see (walls block, doors do not) and remembers what
/// it saw; on a table a person runs, the DM covers and uncovers squares. What the players do not see never leaves the host.
/// </summary>
public sealed class FogOfWarTests
{
    private const string Code = "K7QM2X";

    // A wall down column E with a door in E3; Bram on the left, a wolf through the door, an ogre behind the wall, a trap there too.
    private const string Hall = """
        {"map": {"width": 10, "height": 6, "terrain": [{"kind": "wall", "area": "E1:E6"}, {"kind": "door", "area": "E3"}, {"kind": "hazard", "area": "H1"}]},
         "tokens": [{"name": "Bram", "side": "party", "pos": "B3", "initiative": 10},
                    {"name": "Lobo", "side": "enemy", "pos": "G3", "initiative": 15},
                    {"name": "Ogro", "side": "enemy", "pos": "H1", "initiative": 20}],
         "turn": "ogro"}
        """;

    private static BoardState Board(string json, BoardState? previous = null) => BoardBlock.Parse(json, previous)!.State!;

    private static GridPos P(string square) => GridPos.TryParse(square, out var pos) ? pos : throw new ArgumentException(square);

    [Fact]
    public void The_party_sees_in_straight_lines_that_no_wall_cuts()
    {
        var state = Board(Hall);
        var sight = FogOfWar.Sight(state);
        Assert.Equal(FogLevel.Clear, sight.At(P("A1")));
        Assert.Equal(FogLevel.Clear, sight.At(P("A6")));
        // The face of the wall, and through the open door.
        Assert.Equal(FogLevel.Clear, sight.At(P("E2")));
        Assert.Equal(FogLevel.Clear, sight.At(P("G3")));
        // Behind the wall.
        Assert.Equal(FogLevel.Hidden, sight.At(P("H1")));
        Assert.Equal(FogLevel.Hidden, sight.At(P("J6")));
        Assert.Equal(FogLevel.Hidden, sight.At(P("Z9")));
        Assert.True(sight.HasFog);

        Assert.True(sight.Shows(state.Tokens.Single(t => t.Name == "Lobo")));
        Assert.False(sight.Shows(state.Tokens.Single(t => t.Name == "Ogro")));
        Assert.True(FogOfWar.Sees(state, P("B3"), P("G3")));
        Assert.False(FogOfWar.Sees(state, P("B3"), P("H1")));

        // A door painted as wall closes it; no one of the party on the board, no fog.
        Assert.Equal(FogLevel.Hidden, FogOfWar.Sight(Board("""{"map": {"width": 10, "height": 6, "terrain": [{"kind": "wall", "area": "E1:E6"}]}, "tokens": [{"name": "Bram", "side": "party", "pos": "B3"}]}""")).At(P("G3")));
        Assert.False(FogOfWar.Sight(Board("""{"map": {"width": 10, "height": 6, "terrain": [{"kind": "wall", "area": "E1:E6"}]}, "tokens": [{"name": "Lobo", "pos": "G3"}]}""")).HasFog);
    }

    [Fact]
    public void Sight_does_not_slip_between_two_walls_that_touch_at_a_corner()
    {
        // Walls in C2 and B3 meet at a corner, between B2 and C3.
        var closed = Board("""{"map": {"width": 5, "height": 5, "terrain": [{"kind": "wall", "area": "C2"}, {"kind": "wall", "area": "B3"}]}, "tokens": [{"name": "Bram", "side": "party", "pos": "B2"}]}""");
        Assert.Equal(FogLevel.Hidden, FogOfWar.Sight(closed).At(P("C3")));
        Assert.Equal(FogLevel.Hidden, FogOfWar.Sight(closed).At(P("E5")));
        var open = Board("""{"map": {"width": 5, "height": 5, "terrain": [{"kind": "wall", "area": "C2"}]}, "tokens": [{"name": "Bram", "side": "party", "pos": "B2"}]}""");
        Assert.Equal(FogLevel.Clear, FogOfWar.Sight(open).At(P("C3")));
        Assert.Equal(FogLevel.Clear, FogOfWar.Sight(open).At(P("E5")));

        // A room's corner: no line gets past the two walls in front of it, yet it shows with the rest of the wall.
        var room = Board("""{"map": {"width": 5, "height": 5, "terrain": [{"kind": "wall", "area": "A1:E1"}, {"kind": "wall", "area": "A1:A5"}]}, "tokens": [{"name": "Bram", "side": "party", "pos": "C3"}]}""");
        Assert.False(FogOfWar.Sees(room, P("C3"), P("A1")));
        Assert.Equal(FogLevel.Clear, FogOfWar.Sight(room).At(P("A1")));
    }

    [Fact]
    public void A_fallen_character_does_not_look_unless_the_whole_party_fell()
    {
        var state = Board("""
            {"map": {"width": 10, "height": 6, "terrain": [{"kind": "wall", "area": "E1:E6"}]},
             "tokens": [{"name": "Bram", "side": "party", "pos": "B3", "hp": 0, "max_hp": 12}, {"name": "Lira", "side": "party", "pos": "H3", "hp": 8, "max_hp": 8}]}
            """);
        Assert.Equal(FogLevel.Hidden, FogOfWar.Sight(state).At(P("A3")));
        Assert.Equal(FogLevel.Clear, FogOfWar.Sight(state).At(P("J3")));
        // Both down: what they saw from where they lie.
        var fallen = state with { Tokens = state.Tokens.Select(t => t with { HitPoints = 0 }).ToList() };
        Assert.Equal(FogLevel.Clear, FogOfWar.Sight(fallen).At(P("A3")));
        // The party is always on its own board, standing or not.
        Assert.True(FogOfWar.Sight(state).Shows(state.Tokens[0]));
    }

    [Fact]
    public void The_players_board_leaves_out_what_they_do_not_see()
    {
        var state = Board(Hall);
        var sight = FogOfWar.Sight(state);
        var stripped = sight.Strip(state);
        Assert.Equal(["Bram", "Lobo"], stripped.Tokens.Select(t => t.Name));
        Assert.Equal(TerrainKind.Open, stripped.TerrainAt(P("H1")));
        Assert.Equal(TerrainKind.Wall, stripped.TerrainAt(P("E1")));
        // The ogre's turn: nobody's turn shows, nobody moves.
        Assert.Equal(FogView.HiddenTurn, stripped.Turn);
        Assert.Equal("lobo", sight.Strip(state with { Turn = "lobo" }).Turn);
        Assert.Null(sight.Strip(state with { Turn = null }).Turn);

        var board = LobbyBoard.From(state, fog: sight)!;
        Assert.DoesNotContain(board.Tokens, t => t.Name == "Ogro");
        Assert.DoesNotContain(board.Terrain, t => t.Square == "H1");
        Assert.Equal(6, board.Fog!.Count);
        Assert.Equal("#", board.Fog[0][7..8]);
        Assert.Equal(FogLevel.Hidden, board.ReadFog()!.At(P("H1")));
        Assert.Equal(FogLevel.Clear, board.ReadFog()!.At(P("G3")));
        // Without fog (or with a fog of another board) it goes whole.
        Assert.Null(LobbyBoard.From(state)!.Fog);
        Assert.Contains(LobbyBoard.From(state)!.Tokens, t => t.Name == "Ogro");
        Assert.Null(LobbyBoard.From(state, fog: new FogView(10, 6))!.Fog);
        Assert.Contains(LobbyBoard.From(state, fog: new FogView(4, 4, FogLevel.Hidden))!.Tokens, t => t.Name == "Ogro");
        Assert.Null((board with { Fog = null }).ReadFog());

        // On the wire and back.
        var view = FogView.FromRows(sight.ToRows(), 10, 6)!;
        Assert.Equal(sight.ToRows(), view.ToRows());
        Assert.Equal(FogLevel.Clear, FogView.FromRows(["#", "??"], 3, 2)!.At(P("C2")));
        Assert.Equal(FogLevel.Hidden, FogView.FromRows(["#"], 3, 2)!.At(P("A1")));
    }

    [Fact]
    public void The_board_block_keeps_the_DMs_fog()
    {
        var state = Board("""{"map": {"width": 8, "height": 6}, "tokens": [], "fog": ["A1:C1", "E1", "A2", "Z9", "nada"]}""");
        Assert.Equal(new[] { "A1", "B1", "C1", "E1", "A2" }.Select(P).ToHashSet(), state.Fog.ToHashSet());
        var written = BoardBlock.Write(state)!;
        Assert.Contains("\"fog\":[\"A1:C1\",\"E1\",\"A2\"]", written);
        Assert.Equal(state.Fog.ToHashSet(), Board(written).Fog.ToHashSet());
        Assert.DoesNotContain("fog", BoardBlock.Write(state with { Fog = new HashSet<GridPos>() }));

        // Kept by a block that does not say, cleared by one that does, dropped with a map of another size.
        Assert.Equal(5, Board("""{"round": 2}""", state).Fog.Count);
        Assert.Empty(Board("""{"fog": []}""", state).Fog);
        Assert.Empty(Board("""{"map": {"width": 10, "height": 6}}""", state).Fog);
        Assert.Equal(5, Board("""{"map": {"width": 8, "height": 6}}""", state).Fog.Count);
        // A smaller map keeps what still fits; a saved map keeps it all.
        Assert.Equal(["A1", "A2", "B1", "C1"], BoardEdits.Resize(state, 4, 4).Fog.Select(p => p.ToString()).Order());
        Assert.Equal(5, SavedMap.From("Cripta", state).ToState()!.Fog.Count);
        Assert.Equal(48, BoardEdits.Cover(state, BoardEdits.All(state), true).Fog.Count);
        Assert.Equal(4, BoardEdits.Cover(state, [P("A1"), P("Z9")], false).Fog.Count);
    }

    [Fact]
    public void Claudes_board_shows_the_host_only_what_the_party_sees_and_what_it_saw()
    {
        var board = new CombatBoardViewModel(t => t.Side == TokenSide.Party, (_, _) => { }) { FogMode = BoardFogMode.Sight };
        board.Apply(new BoardUpdate(Board(Hall), false));
        Assert.NotNull(board.Fog);
        Assert.Equal(["Bram", "Lobo"], board.Tokens.Select(t => t.Name));
        Assert.Equal(["Lobo", "Bram"], board.Initiative.Select(t => t.Name));
        // The ogre's turn: the header does not name it.
        Assert.Equal("Ronda 1", board.Header);
        var trap = board.Cells.Single(c => c.Label == "H1");
        Assert.Equal((TerrainKind.Open, FogLevel.Hidden, false), (trap.Kind, trap.Fog, trap.SeeThrough));
        Assert.Equal("H1 · Niebla", trap.Tooltip);
        Assert.Contains(board.Legend, l => l.Brush == "FogBrush");
        Assert.DoesNotContain(board.Legend, l => l.Brush == "HazardBrush");

        // A step into the fog is refused; one in sight is a move line.
        var bram = board.Tokens.Single(t => t.Name == "Bram");
        board.Apply(new BoardUpdate(Board(Hall) with { Turn = null }, false));
        bram = board.Tokens.Single(t => t.Name == "Bram");
        Assert.False(board.TryMove(bram, 7, 0));
        Assert.Equal(FogView.HiddenSquare, board.Notice);
        Assert.True(board.TryMove(bram, 2, 2));

        // Through the door: the left side is remembered, without whoever stands there now.
        var inside = Board("""{"tokens": [{"name": "Bram", "side": "party", "pos": "F3"}, {"name": "Rata", "side": "enemy", "pos": "A6"}, {"name": "Ogro", "side": "enemy", "pos": "H1"}]}""", Board(Hall));
        board.Apply(new BoardUpdate(inside, false));
        Assert.Equal(FogLevel.Explored, board.Fog!.At(P("A6")));
        Assert.Equal(["Bram", "Ogro"], board.Tokens.Select(t => t.Name));
        Assert.Equal(TerrainKind.Hazard, board.Cells.Single(c => c.Label == "H1").Kind);
        Assert.Contains(board.Legend, l => l.Brush == "FogExploredBrush");

        // A fight that ends takes the memory with it.
        board.Apply(BoardUpdate.End);
        Assert.Null(board.Fog);
        board.Apply(new BoardUpdate(inside, false));
        Assert.Equal(FogLevel.Hidden, board.Fog!.At(P("A6")));

        // Without fog, everything shows.
        var plain = new CombatBoardViewModel(t => t.Side == TokenSide.Party, (_, _) => { });
        plain.Apply(new BoardUpdate(Board(Hall), false));
        Assert.Null(plain.Fog);
        Assert.Equal(3, plain.Tokens.Count);
        Assert.Equal("Ronda 1 · Turno de Ogro", plain.Header);
    }

    private static ChatViewModel Chat(AppSettings settings)
    {
        var campaign = TestData.NewCampaign("El salón");
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("Entro."));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText($"¡Un lobo!\n```board\n{Hall}\n```")] });
        return new ChatViewModel(campaign, new FakeDmFactory(() => null), settings: () => settings);
    }

    [Fact]
    public void The_host_shares_the_partys_sight_with_the_table_and_a_setting_turns_it_off()
    {
        Assert.True(JsonSerializer.Deserialize<AppSettings>("{}", JsonCampaignStore.JsonOptions)!.BoardFog);

        var chat = Chat(new AppSettings());
        Assert.Equal(BoardFogMode.Sight, chat.Board.FogMode);
        var board = LobbySnapshot.From(chat).Board!;
        Assert.NotNull(board.Fog);
        Assert.DoesNotContain(board.Tokens, t => t.Name == "Ogro");
        Assert.Equal(FogView.HiddenTurn, board.Turn);

        chat = Chat(new AppSettings { BoardFog = false });
        Assert.Equal(BoardFogMode.None, chat.Board.FogMode);
        Assert.Null(LobbySnapshot.From(chat).Board!.Fog);
        Assert.Contains(LobbySnapshot.From(chat).Board!.Tokens, t => t.Name == "Ogro");
    }

    [Fact]
    public void The_human_DM_covers_and_uncovers_the_map_and_sees_through_the_fog()
    {
        var changes = new List<(BoardState? State, string? Line)>();
        var dm = new DmBoardViewModel(RulesEdition.Revised2024, null, new DiceRoller(_ => 10), () => [], (state, line, _) => changes.Add((state, line)), _ => { });
        Assert.Equal(BoardFogMode.Manual, dm.Board.FogMode);
        dm.ResizeMapCommand.Execute(null);
        changes.Clear();

        // A stroke with «Tapar con niebla», kept once when the mouse is let go.
        dm.SelectedTool = dm.Tools.Single(t => t.Fog == true);
        dm.Board.ClickCell(0, 0);
        dm.Board.DragCell(2, 0);
        Assert.Empty(changes);
        Assert.Equal(FogLevel.Hidden, dm.Board.Cells[1].Fog);
        Assert.True(dm.Board.Cells[1].SeeThrough);
        dm.Board.EndStroke();
        Assert.Equal(["A1", "B1", "C1"], dm.State!.Fog.Select(p => p.ToString()).Order());
        Assert.Single(changes);
        Assert.True(dm.HasFog);

        // «Destapar la niebla» only uncovers, even on a square already clear.
        dm.SelectedTool = dm.Tools.Single(t => t.Fog == false);
        dm.Board.ClickCell(1, 0);
        dm.Board.DragCell(1, 2);
        dm.Board.EndStroke();
        Assert.Equal(["A1", "C1"], dm.State!.Fog.Select(p => p.ToString()).Order());

        dm.CoverAllCommand.Execute(null);
        Assert.Equal(120, dm.State!.Fog.Count);
        dm.UncoverAllCommand.Execute(null);
        Assert.False(dm.HasFog);

        // The DM sees whoever waits in the fog (drawn faint); «Destapar lo que ve el grupo» uncovers the party's sight.
        dm.Load(Board(Hall) with { Fog = BoardEdits.All(Board(Hall)).ToHashSet(), Turn = null }, shown: true);
        Assert.Equal(3, dm.Board.Tokens.Count);
        // The players always see their own characters.
        Assert.Equal([false, true, true], dm.Board.Tokens.Select(t => t.IsFogged));
        Assert.Equal(TerrainKind.Hazard, dm.Board.Cells.Single(c => c.Label == "H1").Kind);
        dm.RevealSightCommand.Execute(null);
        Assert.DoesNotContain(P("G3"), dm.State!.Fog);
        Assert.Contains(P("H1"), dm.State!.Fog);
        Assert.False(dm.Board.Tokens.Single(t => t.Name == "Lobo").IsFogged);
        Assert.True(dm.Board.Tokens.Single(t => t.Name == "Ogro").IsFogged);

        // The table hears of the ogre's turn and its initiative without its name.
        changes.Clear();
        dm.NextTurnCommand.Execute(null);
        Assert.Equal("Ronda 1 · turno de alguien que no ven.", changes.Single().Line);
        dm.NextTurnCommand.Execute(null);
        Assert.Equal("Ronda 1 · turno de Lobo.", changes[^1].Line);

        dm.Load(Board(Hall) with { Fog = new HashSet<GridPos> { P("H1") }, Tokens = Board(Hall).Tokens.Select(t => t with { Initiative = null }).ToList() }, shown: true);
        dm.RollInitiativeCommand.Execute(null);
        Assert.StartsWith("Iniciativa: Bram 10, Lobo ", changes[^1].Line);
        Assert.DoesNotContain("Ogro", changes[^1].Line);
        Assert.Contains("1 en la niebla", dm.Status);

        // A saved map keeps its fog.
        dm.MapName = "Salón";
        dm.SaveMapCommand.Execute(null);
        dm.UncoverAllCommand.Execute(null);
        dm.SelectedSavedMap = dm.SavedMaps.Single();
        dm.LoadMapCommand.Execute(null);
        Assert.Equal(new[] { P("H1") }, dm.State!.Fog.ToArray());
    }

    private static Campaign HumanCampaign()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "El salón", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram());
        return campaign;
    }

    [Fact]
    public async Task The_players_at_a_table_a_person_runs_get_only_what_the_DM_uncovered()
    {
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var table = new DmTableViewModel(HumanCampaign(), new DiceRoller(_ => 12), _ => Task.CompletedTask, room, save: _ => Task.CompletedTask);
        Assert.True(host.ChooseSeat(ana, "Bram").Ok);

        table.BoardEditor.Load(Board(Hall) with { Fog = BoardEdits.All(Board(Hall)).ToHashSet(), Turn = null }, shown: true);
        table.BoardEditor.RevealSightCommand.Execute(null);
        Assert.Contains("\"fog\"", table.Campaign.Board);

        var view = host.View(ana)!.Board!;
        Assert.NotNull(view.Fog);
        Assert.Equal(["Bram", "Lobo"], view.Tokens.Select(t => t.Name).Order());
        Assert.DoesNotContain(view.Terrain, t => t.Square == "H1");
        Assert.Equal(FogView.HiddenSquare, host.Move(ana, "H1").Error);
        Assert.True(host.Move(ana, "C3").Ok);

        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        Assert.NotNull(remote.Board.Fog);
        Assert.DoesNotContain(remote.Board.Tokens, t => t.Name == "Ogro");
        var trap = remote.Board.Cells.Single(c => c.Label == "H1");
        Assert.Equal((TerrainKind.Open, FogLevel.Hidden, false), (trap.Kind, trap.Fog, trap.SeeThrough));
        Assert.False(remote.Board.TryMove(remote.Board.Tokens.Single(t => t.Name == "Bram"), 7, 0));
        Assert.Equal(FogView.HiddenSquare, remote.Board.Notice);

        // Uncovered, the ogre is there for everyone.
        table.BoardEditor.UncoverAllCommand.Execute(null);
        Assert.Null(host.View(ana)!.Board!.Fog);
        Assert.Contains(host.View(ana)!.Board!.Tokens, t => t.Name == "Ogro");
    }
}
