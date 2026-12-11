using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// The ruler and the areas of effect: a distance measured like the moves, and a sphere, cone, line or cube laid on the grid that
/// takes the squares whose middle it covers and says whom it reaches (only who this board shows).
/// </summary>
public sealed class AreaTemplateTests
{
    // Bram in C3, a wolf in E3, a goblin in F4; twelve squares by six.
    private const string Field = """
        {"map": {"width": 12, "height": 6}, "tokens": [
          {"name": "Bram", "side": "party", "pos": "C3"},
          {"name": "Lobo", "side": "enemy", "pos": "E3"},
          {"name": "Goblin 1", "side": "enemy", "pos": "F4"}]}
        """;

    private static BoardState Board(string json, BoardState? previous = null) => BoardBlock.Parse(json, previous)!.State!;

    private static GridPos P(string square) => GridPos.TryParse(square, out var pos) ? pos : throw new ArgumentException(square);

    private static string[] Names(IEnumerable<GridPos> squares) => [.. squares.Select(s => s.ToString())];

    private static AreaTemplate Area(AreaShape shape, int feet, double x, double y, double towardX, double towardY) =>
        new(shape, feet, new BoardPoint(x, y), new BoardPoint(towardX, towardY));

    [Fact]
    public void A_sphere_from_a_corner_takes_the_squares_it_covers_at_least_half()
    {
        var sphere = Area(AreaShape.Circle, 20, 5, 5, 5, 5);
        var squares = sphere.Squares(12, 12);
        Assert.Equal(52, squares.Count);
        Assert.Contains(P("B5"), squares);
        Assert.DoesNotContain(P("B2"), squares);
        Assert.Equal(["E5", "F5", "E6", "F6"], Names(Area(AreaShape.Circle, 5, 5, 5, 5, 5).Squares(12, 12)));
        // At the map's corner only the squares on the map count.
        Assert.Equal(["A1", "B1", "A2"], Names(Area(AreaShape.Circle, 10, 0, 0, 0, 0).Squares(12, 12)));
    }

    [Fact]
    public void A_cone_is_as_wide_as_it_is_far_and_leaves_out_where_it_starts()
    {
        // From the east edge of C3, fifteen feet east: one, one and three squares.
        var cone = Area(AreaShape.Cone, 15, 3, 2.5, 6, 2.5);
        Assert.Equal(["F2", "D3", "E3", "F3", "F4"], Names(cone.Squares(12, 6)));
        Assert.False(cone.Covers(P("C3")));
        // From a corner toward the south-east.
        Assert.Equal(["D4", "E4", "D5", "E5", "F5", "E6"], Names(Area(AreaShape.Cone, 15, 3, 3, 6, 6).Squares(12, 6)));
        // On the mouse itself it points east.
        Assert.Equal(cone.Squares(12, 6), Area(AreaShape.Cone, 15, 3, 2.5, 3, 2.5).Squares(12, 6));
    }

    [Fact]
    public void A_line_is_five_feet_wide_and_a_cube_fills_the_side_of_its_corner_the_mouse_is_on()
    {
        Assert.Equal(["D3", "E3", "F3", "G3", "H3", "I3"], Names(Area(AreaShape.Line, 30, 2.5, 2.5, 9, 2.6).Squares(12, 6)));
        Assert.Equal(["D3", "E3", "F3", "G3", "H3", "I3"], Names(Area(AreaShape.Line, 30, 3, 2.5, 11, 2.5).Squares(12, 6)));
        Assert.Equal(["C1", "C2"], Names(Area(AreaShape.Line, 10, 2.5, 2.5, 2.5, 0).Squares(12, 6)));

        Assert.Equal(["C5", "D5", "C6", "D6"], Names(Area(AreaShape.Cube, 10, 4, 4, 3, 5.2).Squares(12, 6)));
        Assert.Equal(["E3", "F3", "E4", "F4"], Names(Area(AreaShape.Cube, 10, 4, 4, 5, 3).Squares(12, 6)));
        Assert.Equal(["E5", "F5", "E6", "F6"], Names(Area(AreaShape.Cube, 10, 4, 4, 4, 4).Squares(12, 6)));
    }

    [Fact]
    public void Each_shape_starts_where_the_rules_for_grids_put_it()
    {
        Assert.Equal(new BoardPoint(3, 3), BoardPoint.Snap(AreaShape.Circle, 3.4, 2.6));
        Assert.Equal(new BoardPoint(4, 3), BoardPoint.Snap(AreaShape.Cube, 3.6, 3.3));
        Assert.Equal(new BoardPoint(4, 4), BoardPoint.Snap(AreaShape.Cone, 3.8, 3.9));
        Assert.Equal(new BoardPoint(3.5, 2.5), BoardPoint.Snap(AreaShape.Cone, 3.3, 2.6));
        Assert.Equal(new BoardPoint(4, 2.5), BoardPoint.Snap(AreaShape.Line, 3.9, 2.6));
        Assert.Equal(new BoardPoint(3.5, 2.5), BoardPoint.Snap(AreaShape.Line, 3.45, 2.55));
        // A line never starts on a corner.
        Assert.Equal(new BoardPoint(4, 2.5), BoardPoint.Snap(AreaShape.Line, 3.98, 2.97));
    }

    [Fact]
    public void It_says_where_it_starts_where_it_points_and_whom_it_reaches()
    {
        var state = Board(Field);
        Assert.Equal("Cono de 15 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo y Goblin 1.",
            Area(AreaShape.Cone, 15, 3, 2.5, 6, 2.5).Describe(12, 6, state.Tokens));
        Assert.Equal("Esfera de 5 pies de radio centrada en la esquina entre E3, F3, E4 y F4: alcanza a Lobo y Goblin 1.",
            Area(AreaShape.Circle, 5, 5, 3, 5, 3).Describe(12, 6, state.Tokens));
        Assert.Equal("Línea de 30 pies desde C3 hacia el norte: no alcanza a nadie.",
            Area(AreaShape.Line, 30, 2.5, 2.5, 2.5, 0).Describe(12, 6, state.Tokens));
        Assert.Equal("Cubo de 10 pies desde la esquina de A1 hacia el sureste: no alcanza a nadie.",
            Area(AreaShape.Cube, 10, 0, 0, 0, 0).Describe(12, 6, state.Tokens));
        Assert.Equal("la esquina entre A1 y B1", Area(AreaShape.Circle, 5, 1, 0, 1, 0).Where(12, 6));
        Assert.Equal("el borde de A1", Area(AreaShape.Line, 5, 0, 0.5, 1, 0.5).Where(12, 6));
        Assert.Equal("el noroeste", Area(AreaShape.Cube, 10, 4, 4, 3, 3).Heading);
        Assert.Equal("el suroeste", Area(AreaShape.Cone, 15, 4, 4, 2, 6).Heading);

        // A big creature is reached by any of its squares.
        var ogre = new BoardToken { Id = "ogro", Name = "Ogro", Pos = P("G2"), Size = 2 };
        Assert.True(Area(AreaShape.Line, 30, 2.5, 2.5, 9, 2.5).Reaches(ogre));
        Assert.False(Area(AreaShape.Line, 30, 2.5, 4.5, 9, 4.5).Reaches(ogre));
    }

    [Fact]
    public void The_board_draws_its_squares_and_outline_in_pixels()
    {
        Assert.Equal("M0,0 h40 v40 h-40 Z M40,40 h40 v40 h-40 Z", AreaTemplate.SquaresPath([P("A1"), P("B2")], 40));
        Assert.Equal("M 120,100 L 240,160 L 240,40 Z", Area(AreaShape.Cone, 15, 3, 2.5, 6, 2.5).Outline(40));
        Assert.Equal("M 160,160 L 240,160 L 240,240 L 160,240 Z", Area(AreaShape.Cube, 10, 4, 4, 4, 4).Outline(40));
        Assert.Equal("M 0,40 A 40,40 0 1 0 80,40 A 40,40 0 1 0 0,40 Z", Area(AreaShape.Circle, 5, 1, 1, 1, 1).Outline(40));
        Assert.Equal("M 100,120 L 340,120 L 340,80 L 100,80 Z", Area(AreaShape.Line, 30, 2.5, 2.5, 9, 2.5).Outline(40));
    }

    [Fact]
    public void The_ruler_counts_like_the_moves_and_the_area_goes_in_the_message()
    {
        var input = "Lanzo el conjuro.";
        var board = new CombatBoardViewModel(t => t.Side == TokenSide.Party,
            (line, previous) => input = CombatBoardViewModel.WithMoveLine(input, line, previous));
        board.Apply(new BoardUpdate(Board(Field), false));
        Assert.True(board.NoTool);

        board.ToggleRulerCommand.Execute(null);
        Assert.True(board.IsMeasuring);
        Assert.False(board.NoTool);
        Assert.Contains("5 pies", board.ToolHint);
        board.PointerDown(2.5, 2.5);
        Assert.Equal("Desde C3: arrastrá hasta otra casilla.", board.ToolResult);
        board.PointerMove(5.2, 4.7);
        Assert.Equal("15 pies", board.RulerText);
        Assert.Equal("De C3 a F5: 15 pies (3 casillas).", board.ToolResult);
        Assert.Equal((100d, 100d, 220d, 180d), (board.RulerX1, board.RulerY1, board.RulerX2, board.RulerY2));
        board.PointerUp();
        board.PointerMove(8.5, 0.5);
        Assert.Equal("15 pies", board.RulerText);
        // Past the edge it stops at the last square.
        board.PointerDown(0.5, 0.5);
        board.PointerMove(40, 40);
        Assert.Equal("De A1 a L6: 55 pies (11 casillas).", board.ToolResult);
        board.PointerUp();

        // Another tool erases what the ruler drew.
        board.ToggleAreaCommand.Execute(null);
        Assert.True(board.IsPlacingArea);
        Assert.False(board.HasRuler);
        Assert.Null(board.ToolResult);
        Assert.False(board.WriteAreaCommand.CanExecute(null));
        board.SelectedAreaShape = board.AreaShapes.Single(s => s.Shape == AreaShape.Cone);
        board.SelectedAreaSize = board.AreaSizes.Single(s => s.Feet == 15);
        board.PointerDown(3.05, 2.5);
        board.PointerMove(6, 2.6);
        board.PointerUp();
        Assert.Equal("Cono de 15 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo y Goblin 1.", board.ToolResult);
        Assert.Equal(5, board.AreaSquaresPath!.Count(c => c == 'M'));
        Assert.StartsWith("M 120,100 L ", board.AreaOutlinePath);
        Assert.True(board.CanWriteArea);
        board.WriteAreaCommand.Execute(null);
        Assert.Equal("Lanzo el conjuro.\n📐 Cono de 15 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo y Goblin 1.", input);

        // A bigger one takes the line's place; a sphere goes to the nearest corner of the same spot.
        board.SelectedAreaSize = board.AreaSizes.Single(s => s.Feet == 30);
        board.SelectedAreaShape = board.AreaShapes.Single(s => s.Shape == AreaShape.Circle);
        Assert.StartsWith("Esfera de 30 pies de radio centrada en la esquina entre C3, D3, C4 y D4: alcanza a Bram, Lobo y Goblin 1.", board.ToolResult);
        board.WriteAreaCommand.Execute(null);
        Assert.Equal(2, input.Split('\n').Length);
        Assert.EndsWith("📐 Esfera de 30 pies de radio centrada en la esquina entre C3, D3, C4 y D4: alcanza a Bram, Lobo y Goblin 1.", input);

        // The wolf moves away: the same area reaches fewer.
        board.Apply(new BoardUpdate(Board("""{"tokens": [{"name": "Bram", "side": "party", "pos": "C3"}, {"name": "Lobo", "side": "enemy", "pos": "L1"}]}""", board.State), false));
        Assert.EndsWith("alcanza a Bram.", board.ToolResult);
        board.ClearToolCommand.Execute(null);
        Assert.False(board.HasArea);
        Assert.Null(board.AreaSquaresPath);
        Assert.True(board.IsPlacingArea);

        // Another map erases it; the fight's end, or shrinking the board, puts the tool away.
        board.PointerDown(5, 3);
        board.Apply(new BoardUpdate(Board("""{"map": {"width": 8, "height": 8}}""", board.State), false));
        Assert.False(board.HasArea);
        Assert.True(board.IsPlacingArea);
        board.IsMinimized = true;
        Assert.False(board.HasTool);
        board.IsMinimized = false;
        board.ToggleRulerCommand.Execute(null);
        board.Apply(new BoardUpdate(null, true));
        Assert.False(board.HasTool);
    }

    [Fact]
    public void An_area_names_only_who_the_board_shows_and_the_dms_board_does_not_write()
    {
        // A wall down column E with a door in E3; an ogre behind the wall, out of the party's sight.
        const string hall = """
            {"map": {"width": 10, "height": 6, "terrain": [{"kind": "wall", "area": "E1:E6"}, {"kind": "door", "area": "E3"}]},
             "tokens": [{"name": "Bram", "side": "party", "pos": "B3"}, {"name": "Lobo", "side": "enemy", "pos": "G3"}, {"name": "Ogro", "side": "enemy", "pos": "H1"}]}
            """;
        var sight = new CombatBoardViewModel(t => t.Side == TokenSide.Party, (_, _) => { }) { FogMode = BoardFogMode.Sight };
        sight.Apply(new BoardUpdate(Board(hall), false));
        sight.ToggleAreaCommand.Execute(null);
        sight.SelectedAreaSize = sight.AreaSizes.Single(s => s.Feet == 15);
        sight.PointerDown(8.1, 0.9);
        Assert.Equal("Esfera de 15 pies de radio centrada en la esquina entre H1, I1, H2 y I2: alcanza a Lobo.", sight.ToolResult);

        var dm = new CombatBoardViewModel(_ => true, (_, _) => { }, isDm: true);
        dm.Apply(new BoardUpdate(Board(hall), false));
        Assert.False(dm.CanWriteArea);
        dm.ToggleAreaCommand.Execute(null);
        dm.SelectedAreaSize = dm.AreaSizes.Single(s => s.Feet == 15);
        dm.PointerDown(8.1, 0.9);
        Assert.EndsWith("alcanza a Lobo y Ogro.", dm.ToolResult);
    }

    [Fact]
    public void The_chats_board_writes_the_area_in_the_players_message()
    {
        var campaign = TestData.NewCampaign("La cueva");
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(Conversation.StoredMessage.UserText("Sigo."));
        campaign.Transcript.Add(new Conversation.StoredMessage
        {
            Role = Conversation.MessageRole.Assistant,
            Blocks = [Conversation.StoredBlock.FromText($"Pelean.\n```board\n{Field}\n```")],
        });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), settings: () => new AppSettings { BoardFog = false });
        chat.Board.ToggleAreaCommand.Execute(null);
        chat.Board.SelectedAreaShape = chat.Board.AreaShapes.Single(s => s.Shape == AreaShape.Line);
        chat.Board.PointerDown(3.1, 2.5);
        chat.Board.PointerMove(11, 2.5);
        chat.Board.WriteAreaCommand.Execute(null);
        Assert.Equal("📐 Línea de 20 pies desde el borde entre C3 y D3 hacia el este: alcanza a Lobo.", chat.Input);
        Assert.True(Dm.PlayerInputGuard.Check(chat.Input).Allowed);
    }
}
