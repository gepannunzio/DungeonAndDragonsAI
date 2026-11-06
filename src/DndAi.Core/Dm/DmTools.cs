using System.Text.Json;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

/// <summary>The tools the DM can use, and their implementations.</summary>
public sealed class DmTools
{
    public const string LookupSrd = "lookup_srd";

    private readonly SrdIndex _srd;
    private readonly Func<string, string?>? _notebook;

    /// <param name="notebook">Answers a query that starts with "notebook" from the campaign's notebook, read when asked.</param>
    public DmTools(SrdIndex srd, Func<string, string?>? notebook = null)
    {
        _srd = srd;
        _notebook = notebook;
    }

    /// <summary>The tool list sent with every request. Its order and wording must stay stable for prompt caching.</summary>
    public static IReadOnlyList<ToolSpec> Specs { get; } =
    [
        new ToolSpec(
            LookupSrd,
            "Search the D&D 5e System Reference Document (English) for rules text: races, classes, spells, equipment, monsters, conditions, combat and adventuring rules. Returns the best matching sections. Use English names, for example \"Fireball\", \"Goblin\", \"Grappled\", \"Opportunity Attack\".",
            new Dictionary<string, JsonElement>
            {
                ["query"] = JsonSerializer.SerializeToElement(new { type = "string", description = "What to look up, in English." }),
            },
            ["query"]),
    ];

    public sealed record ToolOutcome(string Content, bool IsError);

    public ToolOutcome Execute(string name, JsonElement? input)
    {
        switch (name)
        {
            case LookupSrd:
                if (input is not { ValueKind: JsonValueKind.Object } obj
                    || !obj.TryGetProperty("query", out var q)
                    || q.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(q.GetString()))
                {
                    return new ToolOutcome("lookup_srd needs a non-empty \"query\" string.", true);
                }
                var query = q.GetString()!.Trim();
                if (_notebook is not null && query.StartsWith("notebook", StringComparison.OrdinalIgnoreCase) && _notebook(query[8..].Trim()) is { } notes)
                    return new ToolOutcome(notes, false);
                return new ToolOutcome(_srd.Lookup(query), false);
            default:
                return new ToolOutcome($"Unknown tool \"{name}\".", true);
        }
    }
}
