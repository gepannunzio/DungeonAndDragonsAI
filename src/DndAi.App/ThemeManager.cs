using System.Windows;
using DndAi.Core.Settings;

namespace DndAi.App;

/// <summary>Swaps the palette dictionary. Views read theme keys with DynamicResource, so the change shows at once.</summary>
public static class ThemeManager
{
    private static readonly Dictionary<string, string> Files = new()
    {
        ["pergamino"] = "Pergamino",
        ["taberna"] = "Taberna",
        ["sobrio"] = "Sobrio",
        ["mazmorra"] = "Mazmorra",
        ["neon"] = "Neon",
    };

    public static void Apply(string? themeId)
    {
        var id = UiThemes.ById(themeId).Id;
        var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/Themes/Palettes/{Files[id]}.xaml") };
        var merged = Application.Current.Resources.MergedDictionaries;
        // The palette is always first, ahead of Base.xaml's styles.
        if (merged.Count > 0 && merged[0].Source?.OriginalString.Contains("/Palettes/", StringComparison.Ordinal) == true)
            merged[0] = palette;
        else
            merged.Insert(0, palette);
    }
}
