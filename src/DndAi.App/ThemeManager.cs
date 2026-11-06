using System.Windows;
using System.Windows.Media;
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
        var palette = new ResourceDictionary { Source = Palette };
        var resources = Application.Current.Resources;
        var merged = resources.MergedDictionaries;
        // The palette is always first, ahead of Base.xaml's styles.
        if (merged.Count > 0 && merged[0].Source?.OriginalString.Contains("/Palettes/", StringComparison.Ordinal) == true)
            merged[0] = palette;
        else
            merged.Insert(0, palette);

        // Keys set on the application itself win over the merged palette.
        resources["SheetFont"] = FontFor(appearance.SheetFont) ?? palette["HandFont"];
        resources["ChatFont"] = FontFor(appearance.ChatFont) ?? palette["NarrationFont"];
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
