using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DndAi.Core.Characters;

/// <summary>
/// Something written the DM gave a character (a letter, an inscription), filed in their story. <see cref="To"/> is the party
/// member's name, or null when the whole party got it.
/// </summary>
public sealed record Handout(string Title, string Text, string? To)
{
    /// <summary>A picture that goes with it: a file name in the campaign's image folder, at a table a person runs.</summary>
    public string? Image { get; init; }

    /// <summary>Where that picture is on this PC (the campaign's folder, or a joined player's copy), once it is there.</summary>
    [JsonIgnore]
    public string? ImagePath { get; init; }

    [JsonIgnore]
    public bool HasImage => ImagePath is not null;

    public const int MaxTitle = 120;
    public const int MaxText = 4000;

    [JsonIgnore]
    public bool IsForEveryone => To is null;

    /// <summary>Whether this handout belongs in <paramref name="character"/>'s story.</summary>
    public bool IsFor(Character character) => To is null || SheetBlock.IsFor(new SheetChange(To), character);
}

/// <summary>
/// The DM's handouts: a fenced ```handout block of JSON at the end of a reply, taught by Content/Prompts/dm-handouts.md
/// (added at send time, so campaigns made before it learn it too). The chat strips it and the story tab shows it;
/// the sheets rebuild them by replaying the transcript.
/// </summary>
public static partial class HandoutBlock
{
    [GeneratedRegex(@"```[ \t]*handout[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the handouts it gives. A block that does not parse is hidden and dropped.</summary>
    public static (string Narration, IReadOnlyList<Handout> Handouts) Extract(string text)
    {
        var handouts = new List<Handout>();
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            if (Parse(match.Groups["json"].Value) is { } handout)
                handouts.Add(handout);
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), handouts);
    }

    public static Handout? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            var text = Clean(root, "text", Handout.MaxText);
            if (text is null)
                return null;
            var title = Clean(root, "title", Handout.MaxTitle) ?? "Nota";
            var to = Clean(root, "to", 80);
            if (to is not null && to.Trim().ToLowerInvariant() is "all" or "everyone" or "party" or "todos" or "grupo")
                to = null;
            return new Handout(title, text, to);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Clean(JsonElement root, string name, int max)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        var text = value.GetString()!.Replace("\r\n", "\n").Trim();
        if (text.Length == 0)
            return null;
        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }
}
