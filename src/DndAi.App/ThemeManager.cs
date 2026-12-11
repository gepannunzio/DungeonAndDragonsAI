using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DndAi.Core.Look;
using DndAi.Core.Settings;

namespace DndAi.App;

/// <summary>Swaps the palette dictionary and the player's fonts. Views read these keys with DynamicResource, so the change shows at once.</summary>
public static class ThemeManager
{
    private static readonly Uri FontBase = new("pack://application:,,,/");

    /// <summary>The app's one palette (Pergamino iluminado).</summary>
    private static readonly Uri Palette = new("pack://application:,,,/Themes/Palettes/Pergamino.xaml");

    public static void Apply(Appearance appearance)
    {
        var resources = Application.Current.Resources;
        var merged = resources.MergedDictionaries;
        // The palette is always first, ahead of Base.xaml's styles. There is one, so it is loaded once: a font or the chat's
        // size changing (a slider moving) does not reload every color.
        ResourceDictionary palette;
        if (merged.Count > 0 && merged[0].Source?.OriginalString.Contains("/Palettes/", StringComparison.Ordinal) == true)
            palette = merged[0];
        else
            merged.Insert(0, palette = new ResourceDictionary { Source = Palette });

        // Keys set on the application itself win over the merged palette.
        resources["SheetFont"] = FontFor(appearance.SheetFont) ?? palette["HandFont"];
        resources["ChatFont"] = FontFor(appearance.ChatFont) ?? palette["NarrationFont"];
        // The chat's text: the DM's narration at the chosen size, the players' lines and the app's notices a little smaller.
        var size = Appearance.ClampChatFontSize(appearance.ChatFontSize);
        resources["ChatFontSize"] = size;
        resources["ChatPlayerFontSize"] = Math.Round(size * 16 / 18);
        resources["ChatNoteFontSize"] = Math.Round(size * 14 / 18);

        ApplyTextures(resources, palette);
        // The visual effects: the candlelight at the window's edges (and the screens' banners, which read the settings).
        resources["EffectsVisibility"] = appearance.Effects ? Visibility.Visible : Visibility.Collapsed;
        // The tray's dice: 3D solids with the effects and «Dados en 3D» on, else the flat faces.
        resources["Dice3DVisibility"] = appearance.SolidDice ? Visibility.Visible : Visibility.Collapsed;
        resources["Dice2DVisibility"] = appearance.SolidDice ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The paper surfaces of the palette that get the parchment's grain, each with its own pattern.</summary>
    private static readonly string[] Textured =
        ["SidebarBackground", "PanelBackground", "RaisedBackground", "PlayerBubble", "PaperBrush", "PaperAltBrush"];

    private static bool _textured;

    /// <summary>
    /// Puts the parchment's grain (drawn by Core's <see cref="Parchment"/>, once) on the palette's paper colors: brushes set on
    /// the application win over the palette's, so every view that reads those keys gets the textured one.
    /// </summary>
    private static void ApplyTextures(ResourceDictionary resources, ResourceDictionary palette)
    {
        if (_textured)
            return;
        _textured = true;
        var colors = Textured.Select(key => (key, color: palette[key] is SolidColorBrush brush ? brush.Color : (Color?)null))
            .Where(t => t.color is not null).ToList();
        // The pixels are made in parallel; the brushes on this thread.
        var tiles = new byte[colors.Count][];
        Parallel.For(0, colors.Count, i =>
        {
            var c = colors[i].color!.Value;
            tiles[i] = Parchment.Tile(c.R, c.G, c.B, seed: 7 + i);
        });
        for (var i = 0; i < colors.Count; i++)
            resources[colors[i].key] = TileBrush(tiles[i]);
        resources["ParchmentGrain"] = TileBrush(Parchment.Grain());
        // The board's terrain: flagstones, stone walls, rubble, water, doors and embers over the palette's colors.
        TerrainLook.Build(resources, palette);
    }

    private static ImageBrush TileBrush(byte[] pixels)
    {
        var bitmap = BitmapSource.Create(Parchment.Size, Parchment.Size, 96, 96, PixelFormats.Bgra32, null, pixels, Parchment.Size * 4);
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            Viewport = new Rect(0, 0, Parchment.Size, Parchment.Size),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>The font a <see cref="UiFont"/> names, or null for the theme's own.</summary>
    public static FontFamily? FontFor(string? fontId) =>
        UiFonts.ById(fontId).Source is { Length: > 0 } source ? new FontFamily(FontBase, source) : null;
}

/// <summary>Turns a <see cref="UiFont"/> into the font itself, so the settings list shows each name in its own font.</summary>
public sealed class FontPreviewConverter : System.Windows.Data.IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        value is UiFont font ? ThemeManager.FontFor(font.Id) ?? Application.Current.TryFindResource("UiFont") : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
