namespace DndAi.Core.Combat;

/// <summary>
/// How the place on the board is lit. Daylight shows it as it is; dusk warms it; at night and in darkness the board is dark
/// but for the pools of light around the party's standing characters (each carries a torch's light, walls cast shadows).
/// </summary>
public enum BoardLight
{
    Day,
    Dusk,
    Night,
    Darkness,
}

/// <summary>What falls or blows over the board, drawn over everything on it.</summary>
public enum BoardWeather
{
    None,
    Rain,
    Storm,
    Snow,
    Mist,
    Sand,
    Embers,
}

/// <summary>
/// The board's light and weather: how the board block names them (English words, like the rest of the block, lenient with
/// Spanish ones), and their names for the players. They only change how the board looks: the DM applies them to the rules.
/// </summary>
public static class BoardAtmosphere
{
    public static string Id(BoardLight light) => light switch
    {
        BoardLight.Dusk => "dusk",
        BoardLight.Night => "night",
        BoardLight.Darkness => "dark",
        _ => "day",
    };

    public static string Id(BoardWeather weather) => weather switch
    {
        BoardWeather.Rain => "rain",
        BoardWeather.Storm => "storm",
        BoardWeather.Snow => "snow",
        BoardWeather.Mist => "mist",
        BoardWeather.Sand => "sand",
        BoardWeather.Embers => "embers",
        _ => "none",
    };

    /// <summary>The light a word names, or null for one it does not know (which changes nothing).</summary>
    public static BoardLight? ReadLight(string? text) => Word(text) switch
    {
        "day" or "daylight" or "bright" or "dia" => BoardLight.Day,
        "dusk" or "dawn" or "twilight" or "dim" or "atardecer" or "amanecer" or "anochecer" or "crepusculo" or "penumbra" => BoardLight.Dusk,
        "night" or "moonlight" or "noche" => BoardLight.Night,
        "dark" or "darkness" or "pitch black" or "oscuridad" or "oscuro" => BoardLight.Darkness,
        _ => null,
    };

    /// <summary>The weather a word names, or null for one it does not know (which changes nothing).</summary>
    public static BoardWeather? ReadWeather(string? text) => Word(text) switch
    {
        "none" or "clear" or "despejado" or "ninguno" => BoardWeather.None,
        "rain" or "lluvia" => BoardWeather.Rain,
        "storm" or "thunderstorm" or "tormenta" => BoardWeather.Storm,
        "snow" or "blizzard" or "nieve" or "ventisca" => BoardWeather.Snow,
        "mist" or "fog" or "neblina" or "bruma" or "niebla" => BoardWeather.Mist,
        "sand" or "sandstorm" or "wind" or "dust" or "arena" or "viento" or "polvo" => BoardWeather.Sand,
        "embers" or "ash" or "ashes" or "fire" or "brasas" or "ceniza" or "cenizas" => BoardWeather.Embers,
        _ => null,
    };

    public static string Name(BoardLight light) => light switch
    {
        BoardLight.Dusk => "Atardecer",
        BoardLight.Night => "Noche",
        BoardLight.Darkness => "Oscuridad",
        _ => "Día",
    };

    public static string Name(BoardWeather weather) => weather switch
    {
        BoardWeather.Rain => "Lluvia",
        BoardWeather.Storm => "Tormenta",
        BoardWeather.Snow => "Nieve",
        BoardWeather.Mist => "Neblina",
        BoardWeather.Sand => "Viento y arena",
        BoardWeather.Embers => "Brasas y ceniza",
        _ => "Despejado",
    };

    /// <summary>"Noche · Lluvia" for the board's header; null in daylight with nothing in the air.</summary>
    public static string? Describe(BoardLight light, BoardWeather weather)
    {
        var parts = new List<string>();
        if (light != BoardLight.Day)
            parts.Add(Name(light));
        if (weather != BoardWeather.None)
            parts.Add(Name(weather));
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static string Word(string? text) =>
        (text ?? "").Trim().ToLowerInvariant().Replace('í', 'i').Replace('ú', 'u').Replace('_', ' ').Replace('-', ' ');
}
