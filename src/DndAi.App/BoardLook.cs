using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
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

    /// <summary>The same drawings faint, over a map's picture: the picture shows, and the walls and water still read.</summary>
    private static Dictionary<TerrainKind, ImageBrush[]>? _faint;

    /// <summary>How much of the terrain shows over a map's picture.</summary>
    public const double FaintOpacity = 0.42;

    /// <summary>The fog of war's smoke, a brush per place like the terrain's; faint on the DM's own board, who sees through it.</summary>
    private static ImageBrush[]? _mist, _mistFaint;

    /// <summary>How much of the fog the DM sees over what it covers.</summary>
    public const double SeeThroughOpacity = 0.5;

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
        var faint = new Dictionary<TerrainKind, ImageBrush[]>();
        for (var i = 0; i < kinds.Count; i++)
        {
            var bitmap = BitmapSource.Create(TerrainTiles.Size, TerrainTiles.Size, 96, 96, PixelFormats.Bgra32, null, tiles[i], TerrainTiles.Size * 4);
            bitmap.Freeze();
            brushes[kinds[i].kind] = Places(bitmap, 1);
            faint[kinds[i].kind] = Places(bitmap, FaintOpacity);
            resources[KeyOf(kinds[i].kind)] = brushes[kinds[i].kind][0];
        }
        _brushes = brushes;
        _faint = faint;

        if (palette["FogBrush"] is SolidColorBrush fog)
        {
            var mist = BitmapSource.Create(TerrainTiles.Size, TerrainTiles.Size, 96, 96, PixelFormats.Bgra32, null,
                TerrainTiles.Mist(fog.Color.R, fog.Color.G, fog.Color.B), TerrainTiles.Size * 4);
            mist.Freeze();
            _mist = Places(mist, 1);
            _mistFaint = Places(mist, SeeThroughOpacity);
            resources["FogBrush"] = _mist[0];
        }
    }

    /// <summary>The fog's brush for a square, or null before it is made.</summary>
    public static Brush? Mist(int col, int row, bool seeThrough) =>
        (seeThrough ? _mistFaint : _mist) is { } places ? places[(row % TerrainTiles.Squares) * TerrainTiles.Squares + col % TerrainTiles.Squares] : null;

    /// <summary>One brush per place of a square in the tile: each starts the tile up and to the left of its square.</summary>
    private static ImageBrush[] Places(BitmapSource bitmap, double opacity)
    {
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
                Viewport = new Rect(-col * TerrainTiles.Square, -row * TerrainTiles.Square, TerrainTiles.Size, TerrainTiles.Size),
                ViewportUnits = BrushMappingMode.Absolute,
                Opacity = opacity,
            };
            brush.Freeze();
            places[place] = brush;
        }
        return places;
    }

    /// <summary>The brush for a square of the map, or null before the tiles are made.</summary>
    /// <param name="overPicture">The map has a picture under it: open ground is left clear and the rest drawn faint.</param>
    public static Brush? For(TerrainKind kind, int col, int row, bool overPicture = false)
    {
        if (overPicture && kind == TerrainKind.Open)
            return Brushes.Transparent;
        return (overPicture ? _faint : _brushes) is { } all && all.TryGetValue(kind, out var places)
            ? places[(row % TerrainTiles.Squares) * TerrainTiles.Squares + col % TerrainTiles.Squares]
            : null;
    }
}

/// <summary>
/// A board square (<see cref="BoardCellViewModel"/>) and whether the map has a picture under it, to the brush its terrain is
/// drawn with.
/// </summary>
public sealed class TerrainBrushConverter : IMultiValueConverter
{
    public object? Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length == 0 || values[0] is not BoardCellViewModel cell)
            return null;
        var overPicture = values.Length > 1 && values[1] is true;
        return TerrainLook.For(cell.Kind, cell.Col, cell.Row, overPicture) ?? Application.Current.TryFindResource(TerrainLook.KeyOf(cell.Kind));
    }

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// A board square (<see cref="BoardCellViewModel"/>) to what covers it: smoke where the players see nothing (faint on the DM's
/// board), a dark wash where they saw before, nothing in sight.
/// </summary>
public sealed class FogOverlayConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not BoardCellViewModel cell ? null : cell.Fog switch
    {
        FogLevel.Hidden => TerrainLook.Mist(cell.Col, cell.Row, cell.SeeThrough)
            ?? Application.Current.TryFindResource(cell.SeeThrough ? "FogExploredBrush" : "FogBrush"),
        FogLevel.Explored => Application.Current.TryFindResource("FogExploredBrush"),
        _ => null,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The board's dark (<see cref="LightMap"/>, a few pixels per square) as a picture stretched over the map: the smooth scaling
/// turns it into soft pools of torchlight. Nothing in daylight.
/// </summary>
public sealed class LightMapImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not LightMap map || map.Width <= 0 || map.Height <= 0)
            return null;
        var bitmap = BitmapSource.Create(map.Width, map.Height, 96, 96, PixelFormats.Bgra32, null, map.Pixels, map.Width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The weather over the board (<see cref="WeatherTiles"/>): <c>Weather</c> on a shape fills it with the weather's tile, repeated,
/// and with the visual effects on slides it along the tile's drift, so the rain falls and the snow drifts; <c>Lightning</c>
/// flashes the shape now and then (a storm). Both stop when the shape leaves the screen.
/// </summary>
public static class WeatherLook
{
    private static readonly Dictionary<BoardWeather, BitmapSource> Tiles = [];

    // The weather moves smoothly enough at this rate, and the board is not drawn again more than it needs.
    private const int FrameRate = 30;

    public static readonly DependencyProperty WeatherProperty = DependencyProperty.RegisterAttached(
        "Weather", typeof(BoardWeather), typeof(WeatherLook), new PropertyMetadata(BoardWeather.None, OnWeatherChanged));

    public static BoardWeather GetWeather(DependencyObject element) => (BoardWeather)element.GetValue(WeatherProperty);

    public static void SetWeather(DependencyObject element, BoardWeather value) => element.SetValue(WeatherProperty, value);

    public static readonly DependencyProperty LightningProperty = DependencyProperty.RegisterAttached(
        "Lightning", typeof(bool), typeof(WeatherLook), new PropertyMetadata(false, OnLightningChanged));

    public static bool GetLightning(DependencyObject element) => (bool)element.GetValue(LightningProperty);

    public static void SetLightning(DependencyObject element, bool value) => element.SetValue(LightningProperty, value);

    private static BitmapSource TileOf(BoardWeather weather)
    {
        if (Tiles.TryGetValue(weather, out var tile))
            return tile;
        tile = BitmapSource.Create(WeatherTiles.Size, WeatherTiles.Size, 96, 96, PixelFormats.Bgra32, null, WeatherTiles.Tile(weather), WeatherTiles.Size * 4);
        tile.Freeze();
        return Tiles[weather] = tile;
    }

    private static void OnWeatherChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Shape shape)
            return;
        shape.Loaded -= StartWeather;
        shape.Unloaded -= StopWeather;
        Paint(shape);
        if (GetWeather(shape) == BoardWeather.None)
            return;
        shape.Loaded += StartWeather;
        shape.Unloaded += StopWeather;
    }

    private static void StartWeather(object sender, RoutedEventArgs e) => Paint((Shape)sender);

    private static void StopWeather(object sender, RoutedEventArgs e)
    {
        if (sender is Shape { Fill: ImageBrush { Transform: TranslateTransform slide } })
        {
            slide.BeginAnimation(TranslateTransform.XProperty, null);
            slide.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }

    /// <summary>Fills the shape with the weather's tile, and sets it moving with the effects on.</summary>
    private static void Paint(Shape shape)
    {
        StopWeather(shape, new RoutedEventArgs());
        var weather = GetWeather(shape);
        if (weather == BoardWeather.None)
        {
            shape.Fill = null;
            return;
        }
        var slide = new TranslateTransform();
        shape.Fill = new ImageBrush(TileOf(weather))
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            Viewport = new Rect(0, 0, WeatherTiles.Size, WeatherTiles.Size),
            ViewportUnits = BrushMappingMode.Absolute,
            Transform = slide,
        };
        var (x, y, seconds) = WeatherTiles.Drift(weather);
        if (!Motion.EffectsOn || seconds <= 0 || !shape.IsLoaded)
            return;
        Slide(slide, TranslateTransform.XProperty, x, seconds);
        Slide(slide, TranslateTransform.YProperty, y, seconds);
    }

    private static void Slide(TranslateTransform slide, DependencyProperty property, double by, double seconds)
    {
        if (by == 0)
            return;
        var loop = new DoubleAnimation(0, by, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(loop, FrameRate);
        slide.BeginAnimation(property, loop);
    }

    private static void OnLightningChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;
        element.Loaded -= StartLightning;
        element.Unloaded -= StopLightning;
        Flash(element);
        if (e.NewValue is not true)
            return;
        element.Loaded += StartLightning;
        element.Unloaded += StopLightning;
    }

    private static void StartLightning(object sender, RoutedEventArgs e) => Flash((FrameworkElement)sender);

    private static void StopLightning(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 0;
    }

    /// <summary>Two flashes in each loop of a little over nine seconds, the second one fainter; nothing with the effects off.</summary>
    private static void Flash(FrameworkElement element)
    {
        StopLightning(element, new RoutedEventArgs());
        if (!GetLightning(element) || !Motion.EffectsOn || !element.IsLoaded)
            return;
        var flashes = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(9.3), RepeatBehavior = RepeatBehavior.Forever };
        foreach (var (at, value) in new[]
        {
            (0.0, 0.0), (3.0, 0.0), (3.05, 0.55), (3.14, 0.08), (3.2, 0.42), (3.55, 0.0),
            (7.1, 0.0), (7.15, 0.3), (7.5, 0.0), (9.3, 0.0),
        })
            flashes.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(at))));
        element.BeginAnimation(UIElement.OpacityProperty, flashes);
    }
}
