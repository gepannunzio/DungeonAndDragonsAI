using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;

namespace DndAi.Core.Characters;

/// <summary>What the player asks for when Claude suggests equipment and spells for the character being made.</summary>
/// <param name="Concept">The player's idea, possibly empty.</param>
/// <param name="Draft">The sheet as filled in so far: class, level, background, story.</param>
public sealed record GearRequest(CampaignSettings Campaign, string Concept, Character Draft);

/// <summary>Claude's equipment and spells for a character: SRD spell English names, cantrips first.</summary>
public sealed record GearSuggestion(string Equipment, int Gold, IReadOnlyList<string> Spells);

/// <summary>The prompt, JSON schema and parsing of an equipment and spells suggestion, shared by both engines.</summary>
public static class GearPrompt
{
    public const int MaxGold = 1000;

    public const string SystemPrompt =
        "You choose the equipment and spells of a Dungeons & Dragons 5th Edition character, using only the System Reference Document. " +
        "Read the player's idea, background and story, and pick gear that says who the character is: weapons they are trained with and would use, " +
        "armor their class can wear, and the tools and one or two personal items their background and story suggest. " +
        "Write the equipment as one short comma-separated list that fits the level (a seasoned adventurer carries better gear and more supplies than a beginner). " +
        "Give the gold pieces they carry. " +
        "Pick exactly the number of cantrips and spells you are told, only from the lists given, choosing ones that fit the character's idea and role in the party. " +
        "Write the equipment in the language you are told. " +
        "Answer only with the JSON object.";

    /// <summary>Every text of the draft is the player's own, so it goes through the same guard as chat messages.</summary>
    public static void EnsureAllowed(GearRequest request)
    {
        var d = request.Draft;
        foreach (var text in new[] { request.Concept, d.Name, d.Subclass, d.Background, d.Equipment, d.Backstory, d.PersonalityTraits, d.Ideals, d.Bonds, d.Flaws })
        {
            if (!string.IsNullOrWhiteSpace(text) && PlayerInputGuard.Check(text.Trim()) is { Allowed: false } verdict)
                throw new DmModelException(verdict.Notice!);
        }
    }

    private static IReadOnlyList<SrdSpells.SpellInfo> Cantrips(Character c, RulesEdition edition) =>
        SrdSpells.Cantrips(c.Class, c.Level) > 0 ? SrdSpells.ForClass(c.Class, 0, edition) : [];

    private static IReadOnlyList<SrdSpells.SpellInfo> LeveledSpells(Character c, RulesEdition edition) =>
        Enumerable.Range(1, SrdSpells.MaxSpellLevel(c.Class, c.Level, edition)).SelectMany(l => SrdSpells.ForClass(c.Class, l, edition)).ToList();

    private static int SpellCount(GearRequest request) =>
        SrdSpells.SpellsToPick(request.Draft.Class, request.Draft.Level, request.Draft.Abilities, request.Campaign.Edition);

    public static string UserPrompt(GearRequest request)
    {
        var c = request.Draft;
        var edition = request.Campaign.Edition;
        var cls = Srd5e.ClassById(c.Class);
        var sb = new StringBuilder();
        if (edition == RulesEdition.Revised2024)
            sb.AppendLine("Rules: the 2024 rules (System Reference Document 5.2).");
        sb.AppendLine($"Character: {(string.IsNullOrWhiteSpace(c.Name) ? "unnamed" : c.Name.Trim())}, level {c.Level} {c.Race} {c.Class}" +
            (string.IsNullOrWhiteSpace(c.Subclass) ? "" : $" ({c.Subclass.Trim()})") + ".");
        sb.AppendLine("Ability scores: " + string.Join(", ", Enum.GetValues<Ability>().Select(a => $"{a} {c.Abilities[a]}")) + ".");
        if (c.SkillProficiencies.Count > 0)
            sb.AppendLine("Skills: " + string.Join(", ", c.SkillProficiencies) + ".");
        if (!string.IsNullOrWhiteSpace(c.Background))
            sb.AppendLine($"Background: {c.Background.Trim()}");
        sb.AppendLine(string.IsNullOrWhiteSpace(request.Concept) ? "The player gave no idea beyond the sheet." : $"The player's idea: {request.Concept.Trim()}");
        foreach (var (label, text) in new[] { ("Story", c.Backstory), ("Personality", c.PersonalityTraits), ("Ideals", c.Ideals), ("Bonds", c.Bonds), ("Flaws", c.Flaws) })
        {
            if (!string.IsNullOrWhiteSpace(text))
                sb.AppendLine($"{label}: {text.Trim()}");
        }
        if (!string.IsNullOrWhiteSpace(c.Equipment))
            sb.AppendLine($"Equipment written so far (keep what fits, improve the rest): {c.Equipment.Trim()}");
        if (!string.IsNullOrWhiteSpace(request.Campaign.Premise))
            sb.AppendLine($"Campaign premise: {request.Campaign.Premise.Trim()}");

        var cantrips = SrdSpells.Cantrips(c.Class, c.Level);
        var spells = SpellCount(request);
        if (cantrips + spells == 0)
            sb.AppendLine($"A level {c.Level} {cls?.Name ?? c.Class} has no spells: leave cantrips and spells empty.");
        if (cantrips > 0)
            sb.AppendLine($"Pick {cantrips} cantrips from: {string.Join(", ", Cantrips(c, edition).Select(s => s.Name))}.");
        if (spells > 0)
            sb.AppendLine($"Pick {spells} spells (spell level up to {SrdSpells.MaxSpellLevel(c.Class, c.Level, edition)}) from: " +
                string.Join(", ", LeveledSpells(c, edition).Select(s => $"{s.Name} ({s.Level})")) + ".");
        sb.AppendLine($"Write the equipment in {request.Campaign.Language}.");
        return sb.ToString().TrimEnd();
    }

    public static string Schema(GearRequest request)
    {
        JsonArray Enum(IEnumerable<string> values) => new(values.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());
        JsonObject List(IReadOnlyList<SrdSpells.SpellInfo> allowed, int count) => allowed.Count == 0 || count == 0
            ? new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["maxItems"] = 0 }
            : new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string", ["enum"] = Enum(allowed.Select(s => s.Name)) }, ["maxItems"] = count };

        var c = request.Draft;
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["equipment"] = new JsonObject { ["type"] = "string" },
                ["gold"] = new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = MaxGold },
                ["cantrips"] = List(Cantrips(c, request.Campaign.Edition), SrdSpells.Cantrips(c.Class, c.Level)),
                ["spells"] = List(LeveledSpells(c, request.Campaign.Edition), SpellCount(request)),
            },
            ["required"] = Enum(["equipment", "gold", "cantrips", "spells"]),
            ["additionalProperties"] = false,
        }.ToJsonString();
    }

    /// <summary>Turns the model's JSON into a suggestion, keeping only the spells the character can have, up to their number.</summary>
    public static GearSuggestion Parse(string json, GearRequest request)
    {
        var start = json.IndexOf('{');
        var end = json.LastIndexOf('}');
        if (start < 0 || end < start)
            throw new DmModelException("Claude no devolvió equipo. Reintentá.", retryable: true);
        try
        {
            using var doc = JsonDocument.Parse(json[start..(end + 1)]);
            var root = doc.RootElement;
            var equipment = root.TryGetProperty("equipment", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()!.Trim() : "";
            if (equipment.Length == 0)
                throw new DmModelException("Claude devolvió el equipo vacío. Reintentá.", retryable: true);
            var gold = root.TryGetProperty("gold", out var g) && g.TryGetInt32(out var n) ? Math.Clamp(n, 0, MaxGold) : 0;
            var c = request.Draft;
            var edition = request.Campaign.Edition;
            return new GearSuggestion(
                equipment.Length > 1000 ? equipment[..1000] : equipment,
                gold,
                [.. PickSpells(root, "cantrips", Cantrips(c, edition), SrdSpells.Cantrips(c.Class, c.Level), edition),
                 .. PickSpells(root, "spells", LeveledSpells(c, edition), SpellCount(request), edition)]);
        }
        catch (JsonException)
        {
            throw new DmModelException("Claude devolvió equipo incompleto. Reintentá.", retryable: true);
        }
    }

    /// <summary>The spells of a JSON array the character can have, in the canonical English name, without repeats, up to the count.</summary>
    internal static IReadOnlyList<string> PickSpells(JsonElement root, string property, IReadOnlyList<SrdSpells.SpellInfo> allowed, int count,
        RulesEdition edition = RulesEdition.Classic2014) =>
        root.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => SrdSpells.Find(x.GetString(), edition))
                .OfType<SrdSpells.SpellInfo>()
                .Where(allowed.Contains)
                .Distinct()
                .Take(count)
                .Select(s => s.Name)
                .ToList()
            : [];
}
