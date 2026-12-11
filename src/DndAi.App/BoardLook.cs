using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DndAi.Core.Combat;
using DndAi.Core.Look;
using DndAi.Core.ViewModels;

namespace DndAi.App;

/// <summary>
/// The board's terrain as drawn by Core's <see cref="TerrainTiles"/>, made once from the palette's terrain colors. A tile spans
/// 4 × 4 squares, and each square gets the brush for its place in it, so squares of the same terrain join into one surface.
/// </summary>
public static class TerrainLook
{
    private static Dictionary<TerrainKind, ImageBrush[]>? _brushes;

    /// <summary>The palette key of a terrain's color (and of its legend swatch).</summary>
    public static string KeyOf(TerrainKind kind) => kind == TerrainKind.Open ? "FloorBrush" : $"{kind}Brush";

    /// <summary>Draws the tiles over the palette's colors and puts each terrain's first brush on the application, for the legend.</summary>
    public static void Build(ResourceDictionary resources, ResourceDictionary palette)
    {
        var kinds = Enum.GetValues<TerrainKind>()
            .Select(kind => (kind, color: palette[KeyOf(kind)] is SolidColorBrush brush ? brush.Color : (Color?)null))
            .Where(t => t.color is not null).ToList();
        var tiles = new byte[kinds.Count][];
        Parallel.For(0, kinds.Count, i =>
        {
            var c = kinds[i].color!.Value;
            tiles[i] = TerrainTiles.Tile(kinds[i].kind, c.R, c.G, c.B);
        });
        var brushes = new Dictionary<TerrainKind, ImageBrush[]>();
        for (var i = 0; i < kinds.Count; i++)
        {
            var bitmap = BitmapSource.Create(TerrainTiles.Size, TerrainTiles.Size, 96, 96, PixelFormats.Bgra32, null, tiles[i], TerrainTiles.Size * 4);
            bitmap.Freeze();
            var places = new ImageBrush[TerrainTiles.Squares * TerrainTiles.Squares];
            for (var place = 0; place < places.Length; place++)
            {
                var (col, row) = (place % TerrainTiles.Squares, place / TerrainTiles.Squares);
                var brush = new ImageBrush(bitmap)
                {
                    TileMode = TileMode.Tile,
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                    // The tile starts up and to the left of the square, so the square shows its own part of it.
                    Viewport = new Rect(-col * TerrainTiles.Square, -row * TerrainTiles.Square, TerrainTiles.Size, TerrainTiles.Size),
                    ViewportUnits = BrushMappingMode.Absolute,
                };
                brush.Freeze();
                places[place] = brush;
            }
            brushes[kinds[i].kind] = places;
            resources[KeyOf(kinds[i].kind)] = places[0];
        }
        _brushes = brushes;
    }

    /// <summary>The brush for a square of the map, or null before the tiles are made.</summary>
    public static Brush? For(TerrainKind kind, int col, int row) =>
        _brushes is { } all && all.TryGetValue(kind, out var places)
            ? places[(row % TerrainTiles.Squares) * TerrainTiles.Squares + col % TerrainTiles.Squares]
            : null;
}

/// <summary>A board square (<see cref="BoardCellViewModel"/>) to the brush its terrain is drawn with.</summary>
public sealed class TerrainBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is BoardCellViewModel cell
            ? TerrainLook.For(cell.Kind, cell.Col, cell.Row) ?? Application.Current.TryFindResource(TerrainLook.KeyOf(cell.Kind))
            : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
