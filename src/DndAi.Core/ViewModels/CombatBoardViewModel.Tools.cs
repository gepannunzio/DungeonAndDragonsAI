using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Combat;

namespace DndAi.Core.ViewModels;

/// <summary>What the mouse does on the board's squares besides moving tokens: measure, or lay an area of effect.</summary>
public enum BoardTool
{
    None,
    Ruler,
    Area,
}

public sealed record AreaShapeOption(AreaShape Shape, string Label);

public sealed record AreaSizeOption(int Feet, string Label);

// The ruler and the areas of effect: anyone at the table measures a distance or lays a cone, a sphere, a line or a cube on
// the board to see who it reaches; a player can put it in their message for the DM. Nothing of it reaches the table by
// itself: it is drawn only on this board.
public sealed partial class CombatBoardViewModel
{
    private static readonly IReadOnlyList<AreaShapeOption> ShapeChoices =
    [
        new(AreaShape.Circle, "Esfera / círculo"),
        new(AreaShape.Cone, "Cono"),
        new(AreaShape.Line, "Línea"),
        new(AreaShape.Cube, "Cubo"),
    ];

    private static readonly IReadOnlyList<AreaSizeOption> SizeChoices =
        [.. new[] { 5, 10, 15, 20, 30, 40, 60, 90, 100, 120 }.Select(feet => new AreaSizeOption(feet, $"{feet} pies"))];

    public IReadOnlyList<AreaShapeOption> AreaShapes => ShapeChoices;

    /// <summary>A sphere's radius, a cone's or a line's length, a cube's side.</summary>
    public IReadOnlyList<AreaSizeOption> AreaSizes => SizeChoices;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTool), nameof(NoTool), nameof(IsMeasuring), nameof(IsPlacingArea), nameof(ToolHint))]
    private BoardTool _tool;

    public bool HasTool => Tool != BoardTool.None;

    /// <summary>Tokens take the mouse only with no tool on: with one, a press on a token measures or aims from its square.</summary>
    public bool NoTool => !HasTool;

    public bool IsMeasuring => Tool == BoardTool.Ruler;

    public bool IsPlacingArea => Tool == BoardTool.Area;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolHint))]
    private AreaShapeOption _selectedAreaShape = ShapeChoices[0];

    [ObservableProperty]
    private AreaSizeOption _selectedAreaSize = SizeChoices[3];

    partial void OnToolChanged(BoardTool value) => ClearTool();

    partial void OnSelectedAreaShapeChanged(AreaShapeOption value)
    {
        // A circle starts at a corner; a line never does: the same spot taken again the new shape's way.
        if (_area is { } area)
            SetArea(area with { Shape = value.Shape, Origin = BoardPoint.Snap(value.Shape, _areaPress.X, _areaPress.Y) });
    }

    partial void OnSelectedAreaSizeChanged(AreaSizeOption value)
    {
        if (_area is { } area)
            SetArea(area with { Feet = value.Feet });
    }

    partial void OnIsMinimizedChanged(bool value)
    {
        if (value)
            Tool = BoardTool.None;
    }

    [RelayCommand]
    private void ToggleRuler() => Tool = Tool == BoardTool.Ruler ? BoardTool.None : BoardTool.Ruler;

    [RelayCommand]
    private void ToggleArea() => Tool = Tool == BoardTool.Area ? BoardTool.None : BoardTool.Area;

    public string ToolHint => Tool switch
    {
        BoardTool.Ruler => "Apretá en una casilla y arrastrá hasta otra. Cuenta como los movimientos: cada casilla son 5 pies, también en diagonal.",
        BoardTool.Area => SelectedAreaShape.Shape switch
        {
            AreaShape.Circle => "Apretá cerca de una esquina entre casillas: ahí va el centro (arrastrá para correrlo). Entran las casillas que quedan cubiertas al menos hasta la mitad.",
            AreaShape.Cone => "Apretá en el borde o la esquina de la casilla de quien lo lanza y arrastrá hacia donde apunta. Entran las casillas cubiertas al menos hasta la mitad.",
            AreaShape.Line => "Apretá en la casilla de quien la lanza (o en su borde) y arrastrá hacia donde apunta. Tiene 5 pies de ancho.",
            _ => "Apretá en una esquina y arrastrá hacia el lado donde va el cubo.",
        },
        _ => "",
    };

    // The ruler.
    private GridPos? _rulerFrom;
    private GridPos? _rulerTo;

    [ObservableProperty]
    private bool _hasRuler;

    [ObservableProperty]
    private double _rulerX1;

    [ObservableProperty]
    private double _rulerY1;

    [ObservableProperty]
    private double _rulerX2;

    [ObservableProperty]
    private double _rulerY2;

    /// <summary>"15 pies", written at the ruler's end.</summary>
    [ObservableProperty]
    private string _rulerText = "";

    [ObservableProperty]
    private double _rulerLabelLeft;

    [ObservableProperty]
    private double _rulerLabelTop;

    // The area.
    private AreaTemplate? _area;

    // Where the mouse pressed, in squares, to place the area again when its shape changes.
    private BoardPoint _areaPress;

    private bool _pressed;

    /// <summary>The squares the area covers, as path markup (one square each), or null with no area.</summary>
    [ObservableProperty]
    private string? _areaSquaresPath;

    /// <summary>The area's outline as path markup, or null.</summary>
    [ObservableProperty]
    private string? _areaOutlinePath;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(WriteAreaCommand))]
    private bool _hasArea;

    /// <summary>What the tool shows now: the distance measured, or what the area covers and whom it reaches.</summary>
    [ObservableProperty]
    private string? _toolResult;

    /// <summary>A player may write the area in their message for the DM; the DM's own board only shows it.</summary>
    public bool CanWriteArea => !IsDm;

    // The area line last written in the message, replaced by the next one.
    private string? _areaLine;

    /// <summary>The mouse was pressed on the board at (x, y), in squares from its top left corner.</summary>
    public void PointerDown(double x, double y)
    {
        if (State is not { } state || !HasTool)
            return;
        (x, y) = Clamp(state, x, y);
        _pressed = true;
        if (Tool == BoardTool.Ruler)
        {
            _rulerFrom = SquareAt(state, x, y);
            _rulerTo = _rulerFrom;
            DrawRuler();
            return;
        }
        _areaPress = new BoardPoint(x, y);
        var shape = SelectedAreaShape.Shape;
        SetArea(new AreaTemplate(shape, SelectedAreaSize.Feet, BoardPoint.Snap(shape, x, y), new BoardPoint(x, y)));
    }

    /// <summary>The pressed mouse moved: the ruler stretches, a circle follows, the other areas turn toward the mouse.</summary>
    public void PointerMove(double x, double y)
    {
        if (!_pressed || State is not { } state)
            return;
        (x, y) = Clamp(state, x, y);
        if (Tool == BoardTool.Ruler)
        {
            var to = SquareAt(state, x, y);
            if (to != _rulerTo)
            {
                _rulerTo = to;
                DrawRuler();
            }
            return;
        }
        if (_area is not { } area)
            return;
        if (area.Shape == AreaShape.Circle)
        {
            _areaPress = new BoardPoint(x, y);
            SetArea(area with { Origin = BoardPoint.Snap(AreaShape.Circle, x, y), Toward = new BoardPoint(x, y) });
        }
        else
        {
            SetArea(area with { Toward = new BoardPoint(x, y) });
        }
    }

    /// <summary>The mouse was let go: what was drawn stays until the next press, «Borrar» or the tool is put away.</summary>
    public void PointerUp() => _pressed = false;

    /// <summary>Erases the ruler and the area from the board (the tool stays on).</summary>
    [RelayCommand]
    private void ClearTool()
    {
        _pressed = false;
        _rulerFrom = null;
        _rulerTo = null;
        HasRuler = false;
        RulerText = "";
        _area = null;
        AreaSquaresPath = null;
        AreaOutlinePath = null;
        HasArea = false;
        ToolResult = null;
    }

    /// <summary>Puts the area in the message, in place of the one written before: the DM reads where the player aims it.</summary>
    [RelayCommand(CanExecute = nameof(HasArea))]
    private void WriteArea()
    {
        if (_area is null || State is null || !CanWriteArea || ToolResult is null)
            return;
        var line = "📐 " + ToolResult;
        _setMoveLine(line, _areaLine);
        _areaLine = line;
    }

    private static (double X, double Y) Clamp(BoardState state, double x, double y) =>
        (Math.Clamp(x, 0, state.Width), Math.Clamp(y, 0, state.Height));

    private static GridPos SquareAt(BoardState state, double x, double y) =>
        new(Math.Clamp((int)Math.Floor(x), 0, state.Width - 1), Math.Clamp((int)Math.Floor(y), 0, state.Height - 1));

    private void DrawRuler()
    {
        if (_rulerFrom is not { } from || _rulerTo is not { } to)
            return;
        RulerX1 = (from.Col + 0.5) * CellSize;
        RulerY1 = (from.Row + 0.5) * CellSize;
        RulerX2 = (to.Col + 0.5) * CellSize;
        RulerY2 = (to.Row + 0.5) * CellSize;
        var feet = from.FeetTo(to);
        RulerText = $"{feet} pies";
        // The label sits past the end, away from the line, and inside the map.
        RulerLabelLeft = Math.Clamp(RulerX2 + (to.Col >= from.Col ? 8 : -64), 0, Math.Max(0, PixelWidth - 64));
        RulerLabelTop = Math.Clamp(RulerY2 + (to.Row >= from.Row ? 6 : -30), 0, Math.Max(0, PixelHeight - 24));
        HasRuler = true;
        var squares = feet / AreaTemplate.FeetPerSquare;
        ToolResult = from == to
            ? $"Desde {from}: arrastrá hasta otra casilla."
            : $"De {from} a {to}: {feet} pies ({squares} {(squares == 1 ? "casilla" : "casillas")}).";
    }

    private void SetArea(AreaTemplate area)
    {
        if (State is not { } state)
            return;
        _area = area;
        HasArea = true;
        var squares = area.Squares(state.Width, state.Height);
        var path = AreaTemplate.SquaresPath(squares, CellSize);
        if (path != AreaSquaresPath)
            AreaSquaresPath = path;
        AreaOutlinePath = area.Outline(CellSize);
        DescribeArea();
    }

    // Whom it reaches: only the tokens this board shows (a player's board leaves out the ones in the fog).
    private void DescribeArea()
    {
        if (_area is { } area && State is { } state)
            ToolResult = area.Describe(state.Width, state.Height, Tokens.Select(t => t.Token with { Pos = t.Pos }));
    }

    /// <summary>After the board changed: on another map nothing measured holds; on the same one, the area may reach others now.</summary>
    private void RefreshTool(bool sameMap)
    {
        if (!sameMap)
        {
            ClearTool();
            return;
        }
        if (_area is { } area)
            SetArea(area);
    }
}
