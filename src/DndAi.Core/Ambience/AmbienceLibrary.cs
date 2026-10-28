using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Ambience;

/// <summary>A scene's mood, which picks the background music. <see cref="Search"/> is what to look for on YouTube instead.</summary>
public sealed record AmbienceMood(string Id, string Name, string Search);

/// <summary>
/// A piece of background music the app downloads the first time it plays. All of them are CC0 (public domain) from
/// OpenGameArt, so nothing has to be credited; the app still shows the author out of courtesy.
/// </summary>
public sealed record AmbienceTrack(string Mood, string Title, string Author, string Page, string Url, bool Loop = true)
{
    /// <summary>The file on disk, named after the download so two tracks never share one.</summary>
    public string FileName => Uri.UnescapeDataString(new Uri(Url).Segments[^1]).Replace(' ', '_');
}

/// <summary>The moods the DM can set and the music for each.</summary>
public static class AmbienceLibrary
{
    public const string Silence = "silence";

    public static readonly IReadOnlyList<AmbienceMood> Moods =
    [
        new("tavern", "Taberna", "medieval tavern music ambience"),
        new("town", "Ciudad", "medieval town market ambience music"),
        new("travel", "Viaje", "fantasy forest travel music"),
        new("dungeon", "Mazmorra", "dungeon ambience music dnd"),
        new("mystery", "Misterio", "dark mystery suspense ambience dnd"),
        new("combat", "Combate", "epic battle music dnd combat"),
        new("boss", "Jefe final", "epic boss battle music orchestral"),
        new("sad", "Tristeza", "sad fantasy music"),
        new("calm", "Calma", "peaceful campfire night ambience fantasy"),
        new("victory", "Victoria", "fantasy victory music"),
        new(Silence, "Silencio", ""),
    ];

    private const string Files = "https://opengameart.org/sites/default/files/";
    private const string Pages = "https://opengameart.org/content/";

    public static readonly IReadOnlyList<AmbienceTrack> Tracks =
    [
        new("tavern", "The Old Tower Inn", "RandomMind", Pages + "medieval-the-old-tower-inn", Files + "The_Old_Tower_Inn.mp3"),
        new("tavern", "King's Feast", "RandomMind", Pages + "medieval-kings-feast", Files + "Kings_Feast_0.mp3"),
        new("tavern", "Minstrel Dance", "RandomMind", Pages + "medieval-minstrel-dance", Files + "Minstrel_Dance_0.mp3"),
        new("tavern", "The Bard's Tale", "RandomMind", Pages + "medieval-the-bards-tale", Files + "The_Bards_Tale.mp3"),
        new("town", "Market Day", "RandomMind", Pages + "medieval-market-day", Files + "Loop_Market_Day_0.mp3"),
        new("town", "Celtic Loop", "stereoscopic", Pages + "celtic-loop", Files + "celtic_0.mp3"),
        new("travel", "Forest Theme", "cynicmusic", Pages + "dark-forest-theme", Files + "GameMusic_ForestTheme_24_0.mp3"),
        new("travel", "Unexplored", "TAD", Pages + "unexplored-short-ver-orchestra-music", Files + "Unexplored%20short%20ver.mp3"),
        new("dungeon", "Dungeon Theme", "Katana", "https://opengameart.org/node/51375", Files + "dungeon.mp3"),
        new("dungeon", "Dungeon Deep", "Eldritch Grim", "https://opengameart.org/node/155300", Files + "dungeon_deep.mp3"),
        new("mystery", "Evil Approach", "nene", Pages + "evil-approach", Files + "Evil%20Approach.wav"),
        new("combat", "Battle", "RandomMind", Pages + "medieval-battle", Files + "battle_8.mp3"),
        new("combat", "RPG Battle Loop", "iamoneabe", Pages + "rpg-battle-loop", Files + "rbl_0.mp3"),
        new("combat", "Heavy Dungeon", "MintoDog", "https://opengameart.org/node/181405", Files + "heavy_dungeon_bpm160.mp3"),
        new("boss", "Epic Boss Battle", "Juhani Junkala", Pages + "boss-battle-music",
            Files + "Juhani%20Junkala%20-%20Epic%20Boss%20Battle%20%5BSeamlessly%20Looping%5D.wav"),
        new("boss", "Determined Pursuit", "Emma_MA", Pages + "determined-pursuit-epic-orchestra-loop", Files + "determined_pursuit_loop.wav"),
        new("sad", "Lament of the War", "Cethiel", Pages + "laments-of-the-war", Files + "Lament%20of%20the%20War%20-%20MP3%20Preview_0.mp3"),
        new("calm", "The Hope", "TAD", Pages + "the-hope", Files + "Hope.mp3"),
        new("victory", "Victory", "RandomMind", Pages + "medieval-victory-theme", Files + "victory_0.mp3", Loop: false),
    ];

    public static AmbienceMood? Mood(string? id) => Moods.FirstOrDefault(m => string.Equals(m.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<AmbienceTrack> ForMood(string id) => Tracks.Where(t => t.Mood == id).ToList();

    /// <summary>A YouTube search for the mood, for players who prefer their own music. Null for silence.</summary>
    public static string? YouTubeUrl(AmbienceMood mood) =>
        mood.Search.Length == 0 ? null : "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(mood.Search);
}

/// <summary>
/// The DM sets the scene's mood with a fenced <c>```ambience</c> block of JSON at the end of a reply, such as
/// <c>{"mood": "tavern"}</c>. The block is taken out of the narration; a bad one is ignored.
/// </summary>
public static partial class AmbienceBlock
{
    [GeneratedRegex(@"```[ \t]*ambience[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the last mood it sets, if any.</summary>
    public static (string Narration, AmbienceMood? Mood) Extract(string text)
    {
        AmbienceMood? mood = null;
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            mood = Parse(match.Groups["json"].Value) ?? mood;
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), mood);
    }

    /// <summary>The mood of one block: {"mood": "combat"}, or just the mood's name.</summary>
    public static AmbienceMood? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return root.ValueKind switch
            {
                JsonValueKind.Object when root.TryGetProperty("mood", out var m) && m.ValueKind == JsonValueKind.String => AmbienceLibrary.Mood(m.GetString()),
                JsonValueKind.String => AmbienceLibrary.Mood(root.GetString()),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return AmbienceLibrary.Mood(json.Trim().Trim('"'));
        }
    }
}
