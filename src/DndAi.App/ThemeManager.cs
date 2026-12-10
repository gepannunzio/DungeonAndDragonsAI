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
