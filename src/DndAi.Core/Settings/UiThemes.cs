namespace DndAi.Core.Settings;

/// <summary>A look for the whole app. The WPF layer keeps one resource dictionary per id.</summary>
/// <param name="Swatches">Background, card, text and accent colors, so the settings page can preview a theme before applying it.</param>
public sealed record UiTheme(string Id, string Name, string Tagline, string Description, IReadOnlyList<string> Swatches);

public static class UiThemes
{
    public const string DefaultId = "taberna";

    public static readonly IReadOnlyList<UiTheme> All =
    [
        new("pergamino", "Pergamino iluminado", "Fantasioso · claro",
            "Papel envejecido, tinta sepia y rótulos grabados, como un manuscrito.",
            ["#EAD9B0", "#F4E8C9", "#2A1C0E", "#8E2A1B", "#A87B22"]),
        new("taberna", "Taberna de noche", "Oscuro · cálido",
            "Madera oscura y luz de brasa. Cómodo para sesiones largas.",
            ["#17130F", "#211B16", "#EFE6D8", "#E8893C", "#3E8C7E"]),
        new("sobrio", "Sobrio", "Minimalista · claro",
            "Papel blanco, mucho aire y una sola tinta azul.",
            ["#F7F6F3", "#FFFFFF", "#1E1F21", "#2F5D8A", "#4C7A5E"]),
        new("mazmorra", "Mazmorra", "Oscuro · frío",
            "Piedra, hierro y una antorcha roja. Para campañas de terror.",
            ["#0F1114", "#171A1F", "#E2E4E8", "#C8402F", "#7FA3B8"]),
        new("neon", "Neón arcano", "Oscuro · neón",
            "Violeta profundo con trazos que brillan en magenta y cian.",
            ["#0A0718", "#151036", "#F1EDFF", "#FF3EA5", "#2DE2E6"]),
    ];

    /// <summary>The theme with that id, or the default for an unknown or missing one.</summary>
    public static UiTheme ById(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All.First(t => t.Id == DefaultId);
}
