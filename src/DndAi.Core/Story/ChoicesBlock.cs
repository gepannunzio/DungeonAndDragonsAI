using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Story;

/// <summary>
/// Actions the DM suggests when the player turned suggestions on: a fenced ```choices block with a JSON list of short texts at
/// the end of a reply (Content/Prompts/dm-story.md). The chat strips it and shows the latest reply's as chips that fill the
/// input box; they are only ideas, sent as the player's own words if the player sends them.
/// </summary>
public static partial class ChoicesBlock
{
    public const int MaxChoices = 4;
    public const int MaxLength = 90;

    [GeneratedRegex(@"```[ \t]*choices[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and its suggested actions (the last block's). A bad block is hidden and dropped.</summary>
    public static (string Narration, IReadOnlyList<string> Choices) Extract(string text)
    {
        IReadOnlyList<string> choices = [];
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            if (Parse(match.Groups["json"].Value) is { Count: > 0 } parsed)
                choices = parsed;
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), choices);
    }

    public static IReadOnlyList<string> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            // A list of texts, or {"choices": [...]}.
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("choices", out var inner))
                root = inner;
            if (root.ValueKind != JsonValueKind.Array)
                return [];
            return root.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!.Replace('\n', ' ').Trim())
                // A suggestion goes into the input box, so it must pass the same guard as anything typed there.
                .Where(c => c.Length > 0 && c.Length <= MaxLength && Dm.PlayerInputGuard.Check(c).Allowed)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxChoices)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>What the app note says when the player wants suggestions, so the DM writes the block only then.</summary>
    public const string AppNote = "[App note, not written by the player: suggestions: on. End this reply with a choices block as the rules say.]";
}
