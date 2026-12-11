namespace DndAi.Core.Settings;

/// <summary>The app's look. The WPF layer keeps its resource dictionary under the id.</summary>
/// <param name="Swatches">Background, card, text and accent colors.</param>
public sealed record UiTheme(string Id, string Name, string Tagline, string Description, IReadOnlyList<string> Swatches);

/// <summary>
/// The app has one look, Pergamino iluminado (German, 2026-11-06: keeping five styles in step did not work). Old settings
/// that name another theme get this one.
/// </summary>
public static class UiThemes
{
    public const string DefaultId = "pergamino";

    public static readonly UiTheme Pergamino = new("pergamino", "Pergamino iluminado", "Fantasioso · claro",
        "Papel envejecido, tinta sepia y rótulos grabados, como un manuscrito.",
        ["#EAD9B0", "#F4E8C9", "#2A1C0E", "#8E2A1B", "#A87B22"]);

    public static readonly IReadOnlyList<UiTheme> All = [Pergamino];

    /// <summary>The app's theme, whatever id an old settings file kept.</summary>
    public static UiTheme ById(string? id) => Pergamino;
}

/// <summary>A font the player can pick for the sheet or the chat.</summary>
/// <param name="Source">Where WPF finds it: "./Fonts/#Family" for a font shipped with the app, or a Windows font's name. Empty means the theme's own font.</param>
public sealed record UiFont(string Id, string Name, string Description, string Source);

public static class UiFonts
{
    /// <summary>The id that keeps the font the theme chose.</summary>
    public const string ThemeDefault = "";

    public static readonly IReadOnlyList<UiFont> All =
    [
        new(ThemeDefault, "La de la app", "La que trae el estilo de la app", ""),
        new("spectral", "Spectral", "Serif de libro, muy legible", "./Fonts/#Spectral"),
        new("eb-garamond", "EB Garamond", "Serif clásica", "./Fonts/#EB Garamond"),
        new("source-serif", "Source Serif", "Serif moderna y clara", "./Fonts/#Source Serif 4"),
        new("cormorant", "Cormorant Garamond", "Serif elegante, de rasgos finos", "./Fonts/#Cormorant Garamond"),
        new("georgia", "Georgia", "Serif de Windows", "Georgia"),
        new("alegreya-sans", "Alegreya Sans", "Sans humanista, cálida", "./Fonts/#Alegreya Sans"),
        new("inter", "Inter", "Sans de pantalla, la más neutra", "./Fonts/#Inter"),
        new("spline-sans", "Spline Sans", "Sans redondeada", "./Fonts/#Spline Sans"),
        new("archivo", "Archivo", "Sans firme", "./Fonts/#Archivo"),
        new("segoe-ui", "Segoe UI", "La de Windows", "Segoe UI"),
        new("chakra-petch", "Chakra Petch", "Técnica, de ciencia ficción", "./Fonts/#Chakra Petch"),
        new("kalam", "Kalam", "Manuscrita, como escrita a mano", "./Fonts/#Kalam"),
        new("segoe-print", "Segoe Print", "Manuscrita de Windows", "Segoe Print"),
    ];

    /// <summary>The font with that id, or the theme's own for an unknown or missing one.</summary>
    public static UiFont ById(string? id) => All.FirstOrDefault(f => f.Id == id) ?? All[0];
}

/// <summary>Everything that sets the app's look: the theme, and the fonts the player chose over it.</summary>
public sealed record Appearance(string Theme, string SheetFont = UiFonts.ThemeDefault, string ChatFont = UiFonts.ThemeDefault,
    double ChatFontSize = Appearance.DefaultChatFontSize, bool Effects = true, bool Dice3D = true)
{
    public const double DefaultChatFontSize = 18;

    public const double MinChatFontSize = 14;

    public const double MaxChatFontSize = 28;

    public static Appearance From(AppSettings settings) =>
        new(UiThemes.ById(settings.Theme).Id, UiFonts.ById(settings.SheetFont).Id, UiFonts.ById(settings.ChatFont).Id,
            ClampChatFontSize(settings.ChatFontSize), settings.VisualEffects, settings.Dice3D);

    /// <summary>The tray's dice are 3D solids: they need the visual effects too.</summary>
    public bool SolidDice => Effects && Dice3D;

    /// <summary>A size the chat can use; anything odd in the settings file falls back to the usual one.</summary>
    public static double ClampChatFontSize(double size) =>
        double.IsFinite(size) && size > 0 ? Math.Round(Math.Clamp(size, MinChatFontSize, MaxChatFontSize)) : DefaultChatFontSize;
}
