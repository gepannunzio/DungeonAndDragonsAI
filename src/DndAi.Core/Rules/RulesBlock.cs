using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DndAi.Core.Rules;

/// <summary>
/// A rule Claude applied in a reply: which rule (<see cref="Rule"/>), why it applied (<see cref="Why"/>), and where it comes from
/// (<see cref="Source"/>: the SRD or a book of the player's library, with its <see cref="Page"/> when the book has page markers).
/// </summary>
public sealed record RuleReference(string Rule, string Why, string Source, string? Page = null)
{
    public const int MaxRule = 120;
    public const int MaxWhy = 600;
    public const int MaxSource = 160;
    public const int MaxPage = 40;

    /// <summary>"Manual del Jugador 2024, p. 192", or just the source.</summary>
    [JsonIgnore]
    public string Where => Page is null ? Source : $"{Source}, {Page}";

    [JsonIgnore]
    public bool HasWhy => Why.Length > 0;
}

/// <summary>
/// The rules Claude used: a fenced ```rules block of JSON at the end of a DM reply (taught by Content/Prompts/dm-rules.md, added at
/// send time, so campaigns made before it learn it too) or of a table assistant's answer. The chat strips it and shows a small
/// button that opens the references; replaying the transcript finds them again.
/// </summary>
public static partial class RulesBlock
{
    public const int MaxReferences = 8;

    [GeneratedRegex(@"```[ \t]*rules[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a reply into its text and the rules it cites. A block that does not parse is hidden and dropped.</summary>
    public static (string Text, IReadOnlyList<RuleReference> References) Extract(string text)
    {
        if (!text.Contains("```", StringComparison.Ordinal))
            return (text, []);
        var references = new List<RuleReference>();
        var rest = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            foreach (var reference in Parse(match.Groups["json"].Value))
                if (references.Count < MaxReferences && !references.Contains(reference))
                    references.Add(reference);
            return "";
        });
        return (Regex.Replace(rest, @"\n{3,}", "\n\n").Trim(), references);
    }

    /// <summary>Reads <c>[{...}]</c>, <c>{"rules": [...]}</c> or a single <c>{...}</c>; entries without a rule or a source are skipped.</summary>
    public static IReadOnlyList<RuleReference> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var items = root.ValueKind switch
            {
                JsonValueKind.Array => root.EnumerateArray().ToList(),
                JsonValueKind.Object when List(root) is { } list => list,
                JsonValueKind.Object => [root],
                _ => [],
            };
            var found = new List<RuleReference>();
            foreach (var item in items)
                if (item.ValueKind == JsonValueKind.Object && Read(item) is { } reference)
                    found.Add(reference);
            return found;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static List<JsonElement>? List(JsonElement root)
    {
        foreach (var name in new[] { "rules", "refs", "references" })
            if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array)
                return value.EnumerateArray().ToList();
        return null;
    }

    private static RuleReference? Read(JsonElement item)
    {
        var rule = Clean(item, "rule", RuleReference.MaxRule) ?? Clean(item, "name", RuleReference.MaxRule);
        var source = Clean(item, "source", RuleReference.MaxSource) ?? Clean(item, "book", RuleReference.MaxSource);
        if (rule is null || source is null)
            return null;
        source = Regex.Replace(source, @"\.(md|txt|pdf)\b", "", RegexOptions.IgnoreCase).Trim();
        var why = Clean(item, "why", RuleReference.MaxWhy) ?? "";
        var page = Clean(item, "page", RuleReference.MaxPage);
        if (page is null && item.TryGetProperty("page", out var number) && number.ValueKind == JsonValueKind.Number)
            page = number.GetRawText();
        if (page is not null && char.IsDigit(page[0]))
            page = "p. " + page;
        return new RuleReference(rule, why, source, page);
    }

    private static string? Clean(JsonElement item, string name, int max)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        var text = Regex.Replace(value.GetString()!, @"\s+", " ").Trim();
        if (text.Length == 0)
            return null;
        return text.Length <= max ? text : text[..max].TrimEnd() + "…";
    }
}
