using System.Text.Json;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

/// <summary>The tools the DM can use, and their implementations.</summary>
public sealed class DmTools
{
    public const string LookupSrd = "lookup_srd";

    private readonly SrdIndex _srd;

    public DmTools(SrdIndex srd)
    {
        _srd = srd;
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
                return new ToolOutcome(_srd.Lookup(q.GetString()!), false);
            default:
                return new ToolOutcome($"Unknown tool \"{name}\".", true);
        }
    }
}
