using System.Reflection;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Rules;

namespace DndAi.Core.Characters;

/// <summary>A magic item on a sheet: what it is, how rare, whether it needs attunement and whether the character is attuned to it.</summary>
public sealed record MagicItem
{
    public const int MaxName = 80;
    public const int MaxDescription = 1500;

    /// <summary>A character can be attuned to at most this many items at once.</summary>
    public const int MaxAttuned = 3;

    public required string Name { get; init; }

    /// <summary>The category in Spanish, such as "Objeto maravilloso" or "Arma".</summary>
    public string Kind { get; init; } = "";

    /// <summary>Rarity id from <see cref="MagicItems.Rarities"/>; empty when not set.</summary>
    public string Rarity { get; init; } = "";

    public bool RequiresAttunement { get; init; }

    public bool Attuned { get; init; }

    public string Description { get; init; } = "";

    /// <summary>"Objeto maravilloso · Raro · sintonizado", for the sheet.</summary>
    public string Detail()
    {
        var parts = new List<string>();
        if (Kind.Trim().Length > 0)
            parts.Add(Kind.Trim());
        if (MagicItems.RarityName(Rarity) is { Length: > 0 } rarity)
            parts.Add(rarity);
        if (RequiresAttunement)
            parts.Add(Attuned ? "sintonizado" : "requiere sintonización (sin sintonizar)");
        return string.Join(" · ", parts);
    }

    /// <summary>One line for the DM: "Bag of Holding / Bolsa de contención (uncommon, attuned): ...".</summary>
    public string DmText()
    {
        var facts = new List<string>();
        if (Rarity.Length > 0)
            facts.Add(Rarity.Replace('-', ' '));
        if (RequiresAttunement)
            facts.Add(Attuned ? "attuned" : "requires attunement, not attuned");
        var text = Name + (facts.Count > 0 ? $" ({string.Join(", ", facts)})" : "");
        var description = Description.Replace("\r\n", " ").Replace('\n', ' ').Trim();
        return description.Length == 0 ? text : $"{text}: {(description.Length > 300 ? description[..300] + "…" : description)}";
    }
}

/// <summary>The SRD's magic items (both editions), with Spanish names, so the DM can pick one for a sheet.</summary>
public static partial class MagicItems
{
    public sealed record RarityInfo(string Id, string Name);

    public static readonly IReadOnlyList<RarityInfo> Rarities =
    [
        new("", "—"),
        new("common", "Común"),
        new("uncommon", "Poco común"),
        new("rare", "Raro"),
        new("very-rare", "Muy raro"),
        new("legendary", "Legendario"),
        new("artifact", "Artefacto"),
        new("varies", "Rareza variable"),
    ];

    public static string RarityName(string? id) => Rarities.FirstOrDefault(r => r.Id == id && r.Id.Length > 0)?.Name ?? "";

    /// <summary>An item from the SRD: the English name is the SRD's, the description its text (in English).</summary>
    public sealed record SrdItem(string EnglishName, string SpanishName, string Kind, string Rarity, bool RequiresAttunement, string Description)
    {
        /// <summary>"Bolsa de contención (Bag of Holding)", for the list.</summary>
        public string Label => SpanishName == EnglishName ? EnglishName : $"{SpanishName} ({EnglishName})";

        public MagicItem ToItem() => new()
        {
            Name = SpanishName,
            Kind = Kind,
            Rarity = Rarity,
            RequiresAttunement = RequiresAttunement,
            Description = Description.Length > MagicItem.MaxDescription ? Description[..(MagicItem.MaxDescription - 1)].TrimEnd() + "…" : Description,
        };
    }

    private static readonly Lazy<IReadOnlyDictionary<string, string>> SpanishNames = new(LoadSpanishNames);

    private static readonly Lazy<IReadOnlyList<SrdItem>> Classic = new(() => Read(Chapter(RulesEdition.Classic2014)));

    private static readonly Lazy<IReadOnlyList<SrdItem>> Revised = new(() => Read(Chapter(RulesEdition.Revised2024)));

    public static IReadOnlyList<SrdItem> For(RulesEdition edition) => edition == RulesEdition.Revised2024 ? Revised.Value : Classic.Value;

    /// <summary>The edition's items whose Spanish or English name holds every word typed, best matches first.</summary>
    public static IReadOnlyList<SrdItem> Search(RulesEdition edition, string? query, int max = 30)
    {
        var words = Weapons.Normalize(query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return For(edition)
            .Select(i => (Item: i, Text: Weapons.Normalize(i.SpanishName + " " + i.EnglishName)))
            .Where(x => words.All(w => x.Text.Contains(w, StringComparison.Ordinal)))
            .OrderBy(x => words.Length > 0 && Weapons.Normalize(x.Item.SpanishName).StartsWith(words[0], StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Item.SpanishName, StringComparer.CurrentCulture)
            .Take(max)
            .Select(x => x.Item)
            .ToList();
    }

    public static string SpanishName(string englishName) => SpanishNames.Value.GetValueOrDefault(englishName.Trim()) ?? englishName.Trim();

    /// <summary>The SRD item a name means (English or Spanish, either edition, accents and case aside), or null.</summary>
    public static SrdItem? Find(string? name)
    {
        var wanted = Weapons.Normalize((name ?? "").Trim());
        if (wanted.Length == 0)
            return null;
        return For(RulesEdition.Revised2024).Concat(For(RulesEdition.Classic2014))
            .FirstOrDefault(i => Weapons.Normalize(i.EnglishName) == wanted || Weapons.Normalize(i.SpanishName) == wanted);
    }

    /// <summary>Whether a sheet's item is the one a name means: the same name, or the same SRD item by its other name.</summary>
    public static bool SameItem(string itemName, string name)
    {
        if (Weapons.Normalize(itemName.Trim()) == Weapons.Normalize(name.Trim()))
            return true;
        return Find(name) is { } srd && Weapons.Normalize(srd.SpanishName) == Weapons.Normalize(itemName.Trim());
    }

    private static string Chapter(RulesEdition edition) =>
        GameContent.Load().ChaptersFor(edition).FirstOrDefault(c => c.Key.Contains("magic items", StringComparison.OrdinalIgnoreCase)).Value ?? "";

    [GeneratedRegex(@"\b(very rare|uncommon|common|rare|legendary|artifact|varies)\b")]
    private static partial Regex RarityWord();

    [GeneratedRegex(@"^\*(?<type>[^*]+)\*")]
    private static partial Regex TypeLine();

    /// <summary>
    /// Reads the SRD chapter: an item is a "#### Name" heading followed by an italic "*Wondrous item, rare (requires attunement)*"
    /// line; its description runs to the next item, so the tables under it stay with it.
    /// </summary>
    internal static IReadOnlyList<SrdItem> Read(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var items = new List<SrdItem>();
        string? name = null, type = null;
        var body = new List<string>();
        void Flush()
        {
            if (name is not null && type is not null)
                items.Add(Make(name, type, string.Join("\n", body).Trim()));
            body.Clear();
        }
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("# ", StringComparison.Ordinal))
            {
                Flush();
                name = type = null;
                continue;
            }
            if (line.StartsWith("#### ", StringComparison.Ordinal))
            {
                var next = i + 1;
                while (next < lines.Length && lines[next].Trim().Length == 0)
                    next++;
                if (next < lines.Length && TypeLine().Match(lines[next].Trim()) is { Success: true } m && !lines[next].TrimStart().StartsWith("**", StringComparison.Ordinal))
                {
                    Flush();
                    name = line[5..].Replace("*", "").Trim();
                    type = m.Groups["type"].Value.Trim();
                    var rest = lines[next].Trim()[m.Length..].Trim();
                    if (rest.Length > 0)
                        body.Add(rest);
                    i = next;
                    continue;
                }
            }
            if (name is not null)
                body.Add(line);
        }
        Flush();
        return items.GroupBy(x => x.EnglishName, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    private static SrdItem Make(string name, string type, string description)
    {
        var lower = type.ToLowerInvariant();
        // "uncommon (+1), rare (+2), or very rare (+3)": more than one rarity means it depends on the item.
        var rarities = RarityWord().Matches(lower).Select(m => m.Value.Replace(' ', '-')).Distinct().ToList();
        var rarity = rarities.Count == 1 ? rarities[0] : "varies";
        var kind = lower switch
        {
            _ when lower.StartsWith("armor") => "Armadura",
            _ when lower.StartsWith("weapon") => "Arma",
            _ when lower.StartsWith("wondrous") => "Objeto maravilloso",
            _ when lower.StartsWith("ring") => "Anillo",
            _ when lower.StartsWith("rod") => "Vara",
            _ when lower.StartsWith("staff") => "Bastón",
            _ when lower.StartsWith("wand") => "Varita",
            _ when lower.StartsWith("potion") => "Poción",
            _ when lower.StartsWith("scroll") => "Pergamino",
            _ => "",
        };
        return new SrdItem(name, SpanishName(name), kind, rarity, lower.Contains("requires attunement"), description);
    }

    private static IReadOnlyDictionary<string, string> LoadSpanishNames()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DndAi.Content.MagicItems.nombres-es.tsv");
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (stream is null)
            return names;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split('\t');
            if (parts.Length == 2 && parts[0].Trim().Length > 0 && parts[1].Trim().Length > 0)
                names[parts[0].Trim()] = parts[1].Trim();
        }
        return names;
    }
}
