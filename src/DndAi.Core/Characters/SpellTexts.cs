using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Rules;

namespace DndAi.Core.Characters;

/// <summary>A spell as the SRD's spells chapter writes it, in English: its heading, the four lines under it and its text.</summary>
/// <param name="Kind">The italic line under the name: "2nd-level evocation", "Level 2 Abjuration (Bard, Cleric)".</param>
/// <param name="Description">The text in plain words: paragraphs, lists and tables as lines, emphasis marks taken out.</param>
public sealed record SpellText(string Name, string Kind, string CastingTime, string Range, string Components, string Duration, string Description);

/// <summary>
/// The SRD spells' texts (SRD 5.1 for the 2014 rules, SRD 5.2 for 2024), read from the bundled chapter, so the sheet can show a
/// spell's card. The header's usual words have a Spanish of their own (<see cref="Spanish"/>); the text is Claude's to translate
/// (<see cref="SpellTranslator"/>).
/// </summary>
public static partial class SpellTexts
{
    private static readonly Lazy<IReadOnlyList<SpellText>> Classic = new(() => Read(Chapter(RulesEdition.Classic2014)));

    private static readonly Lazy<IReadOnlyList<SpellText>> Revised = new(() => Read(Chapter(RulesEdition.Revised2024)));

    public static IReadOnlyList<SpellText> For(RulesEdition edition) => edition == RulesEdition.Revised2024 ? Revised.Value : Classic.Value;

    /// <summary>The spell a sheet's name means (English or Spanish), in the edition's text, else the other edition's; null when the SRD has none.</summary>
    public static SpellText? Find(string? name, RulesEdition edition)
    {
        var english = SrdSpells.Find(name, edition)?.Name ?? SrdSpells.Find(name)?.Name ?? name?.Trim();
        if (string.IsNullOrEmpty(english))
            return null;
        var other = edition == RulesEdition.Revised2024 ? RulesEdition.Classic2014 : RulesEdition.Revised2024;
        return For(edition).FirstOrDefault(s => string.Equals(s.Name, english, StringComparison.OrdinalIgnoreCase))
            ?? For(other).FirstOrDefault(s => string.Equals(s.Name, english, StringComparison.OrdinalIgnoreCase));
    }

    private static string Chapter(RulesEdition edition) =>
        GameContent.Load().ChaptersFor(edition).FirstOrDefault(c => c.Key.Contains("spell", StringComparison.OrdinalIgnoreCase)).Value ?? "";

    [GeneratedRegex(@"^[a-z]{0,2}\*\*(Casting Time|Range|Components?|Duration)(:\*\*|\*\*:)")]
    private static partial Regex FieldLine();

    /// <summary>
    /// The fields of a header line. A few SRD 5.1 spells have three on one line ("**Casting Time:** 1 action **Range:** 60 feet ..."),
    /// one says "Component", one puts the colon after the bold, and SRD 5.2 has stray letters before one.
    /// </summary>
    [GeneratedRegex(@"\*\*(?<field>Casting Time|Range|Components?|Duration)(?::\*\*|\*\*:)\s*(?<value>.*?)\s*(?=\*\*(?:Casting Time|Range|Components?|Duration)(?::\*\*|\*\*:)|$)")]
    private static partial Regex Field();

    /// <summary>
    /// Reads the chapter: a spell is a "#### Name" heading followed by an italic line and the casting time; its text runs to the
    /// next heading, so its tables and lists stay with it.
    /// </summary>
    internal static IReadOnlyList<SpellText> Read(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var spells = new List<SpellText>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("#### ", StringComparison.Ordinal))
                continue;
            var at = Next(lines, i + 1);
            if (at >= lines.Length || !lines[at].Trim().StartsWith('*') || lines[at].Trim().StartsWith("**", StringComparison.Ordinal))
                continue;
            // "Arcanist’s Magic Aura" is spelled with a straight apostrophe in the app's spell lists.
            var name = lines[i][5..].Replace("*", "").Replace('’', '\'').Trim();
            name = Misspelled.GetValueOrDefault(name, name);
            var kind = lines[at].Trim().Trim('*', '_', ' ');
            var fields = new Dictionary<string, string>();
            var j = at + 1;
            for (; j < lines.Length; j++)
            {
                var line = lines[j].Trim();
                if (line.Length == 0)
                    continue;
                if (!FieldLine().IsMatch(line))
                    break;
                foreach (Match m in Field().Matches(line))
                    fields[m.Groups["field"].Value == "Component" ? "Components" : m.Groups["field"].Value] = Emphasis().Replace(m.Groups["value"].Value, "").Trim();
            }
            if (!fields.ContainsKey("Casting Time"))
                continue;
            var body = new List<string>();
            var duration = fields.GetValueOrDefault("Duration", "");
            // SRD 5.2 runs one spell's first sentence into its duration line.
            if (DurationThenText().Match(duration) is { Success: true } split)
            {
                duration = split.Groups["duration"].Value;
                body.Add(Plain(split.Groups["text"].Value));
            }
            // The text runs to the next heading; a summoned creature's stat block (quoted, with headings of its own) stays with it.
            for (; j < lines.Length && !lines[j].StartsWith('#'); j++)
                body.Add(Plain(Unquoted(lines[j])));
            spells.Add(new SpellText(name, kind, fields["Casting Time"], fields.GetValueOrDefault("Range", ""), fields.GetValueOrDefault("Components", ""),
                duration, Tidy(body)));
            i = j - 1;
        }
        return spells.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    [GeneratedRegex(@"^(?<duration>(?:Concentration, up to |Up to )?\d+ (?:rounds?|minutes?|hours?|days?)|Instantaneous|Until dispelled(?: or triggered)?|Special|Permanent)\s+(?<text>[A-Z].*)$")]
    private static partial Regex DurationThenText();

    /// <summary>A quoted line ("> #### Draconic Spirit", "> **AC** 14") as plain text, its heading marks taken out.</summary>
    private static string Unquoted(string line)
    {
        var trimmed = line.TrimStart();
        if (!trimmed.StartsWith('>'))
            return line;
        trimmed = trimmed.TrimStart('>', ' ');
        return trimmed.StartsWith('#') ? trimmed.TrimStart('#').TrimStart() : trimmed;
    }

    /// <summary>Headings the SRD's conversion spelled wrong, and the names the spell lists use.</summary>
    private static readonly Dictionary<string, string> Misspelled = new() { ["Thunderwavea"] = "Thunderwave" };

    private static int Next(string[] lines, int from)
    {
        while (from < lines.Length && lines[from].Trim().Length == 0)
            from++;
        return from;
    }

    [GeneratedRegex(@"\*+_?|_?\*+|(?<![\w])_(?=\w)|(?<=[\w.:])_(?![\w])")]
    private static partial Regex Emphasis();

    /// <summary>
    /// A line without its emphasis marks ("***At Higher Levels.***" reads "At Higher Levels."); a list's item starts with "• ", and a
    /// table's row is its cells with " · " between them (the line under the header goes).
    /// </summary>
    private static string Plain(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith('|'))
        {
            var cells = trimmed.Trim().Trim('|').Split('|').Select(c => Emphasis().Replace(c, "").Trim()).ToList();
            return cells.All(c => c.Trim('-', ':', ' ').Length == 0) ? "" : string.Join(" · ", cells.Where(c => c.Length > 0));
        }
        var bullet = trimmed.StartsWith("* ", StringComparison.Ordinal) || trimmed.StartsWith("- ", StringComparison.Ordinal);
        var text = Emphasis().Replace(bullet ? trimmed[2..] : line, "").TrimEnd();
        return bullet ? "• " + text.TrimStart() : text;
    }

    /// <summary>The lines as paragraphs: blank runs become one blank line, none at the ends.</summary>
    private static string Tidy(List<string> lines)
    {
        var text = string.Join("\n", lines).Trim();
        return MultiBlank().Replace(text, "\n\n");
    }

    [GeneratedRegex(@"\n\s*\n(\s*\n)+")]
    private static partial Regex MultiBlank();

    // --- The header in Spanish, for the usual words ------------------------------------------------------------------------

    [GeneratedRegex(@"^(?<n>\d+)[ -](?<unit>feet|foot|miles?)$", RegexOptions.IgnoreCase)]
    private static partial Regex Distance();

    [GeneratedRegex(@"^self \((?<n>\d+)[ -]foot[ -](?<shape>cone|line|cube|radius|radius sphere|radius hemisphere|emanation|sphere)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex SelfArea();

    [GeneratedRegex(@"^(?<concentration>concentration,? )?(?<upto>up to )?(?<n>\d+|one) (?<unit>rounds?|minutes?|hours?|days?)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex Time();

    [GeneratedRegex(@"^(?<n>\d+) (?<unit>actions?|bonus actions?|reactions?|minutes?|hours?)(?<ritual> or ritual)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Casting();

    /// <summary>
    /// A header line in Spanish when it is one of the usual ones ("60 feet" → "60 pies", "Concentration, up to 1 minute" →
    /// "Concentración, hasta 1 minuto", "Self (15-foot cone)" → "Personal (cono de 15 pies)"); otherwise the English as it is.
    /// Components keep their material in English (Claude's translation brings it).
    /// </summary>
    public static string Spanish(string english)
    {
        var text = english.Trim();
        switch (text.ToLowerInvariant())
        {
            case "self": return "Personal";
            case "touch": return "Toque";
            case "sight": return "A la vista";
            case "unlimited": return "Ilimitado";
            case "special": return "Especial";
            case "instantaneous": return "Instantánea";
            case "until dispelled": return "Hasta que se disipe";
            case "until dispelled or triggered": return "Hasta que se disipe o se active";
            case "action": return "1 acción";
            case "bonus action": return "1 acción adicional";
            case "reaction": return "1 reacción";
            case "action or ritual": return "1 acción o ritual";
        }
        if (Distance().Match(text) is { Success: true } d)
        {
            var n = int.Parse(d.Groups["n"].Value);
            return d.Groups["unit"].Value.StartsWith("mile", StringComparison.OrdinalIgnoreCase) ? $"{n} {(n == 1 ? "milla" : "millas")}" : $"{n} pies";
        }
        if (SelfArea().Match(text) is { Success: true } a)
        {
            var n = a.Groups["n"].Value;
            var shape = a.Groups["shape"].Value.ToLowerInvariant() switch
            {
                "cone" => $"cono de {n} pies",
                "line" => $"línea de {n} pies",
                "cube" => $"cubo de {n} pies",
                "emanation" => $"emanación de {n} pies",
                "radius hemisphere" => $"semiesfera de {n} pies de radio",
                "radius sphere" or "sphere" => $"esfera de {n} pies de radio",
                _ => $"radio de {n} pies",
            };
            return $"Personal ({shape})";
        }
        if (Time().Match(text) is { Success: true } t)
        {
            var n = int.TryParse(t.Groups["n"].Value, out var number) ? number : 1;
            var unit = Unit(t.Groups["unit"].Value, n);
            var span = $"{n} {unit}";
            if (t.Groups["concentration"].Success)
                return $"Concentración, hasta {span}";
            return t.Groups["upto"].Success ? $"Hasta {span}" : span;
        }
        if (Casting().Match(text) is { Success: true } c)
        {
            var n = int.Parse(c.Groups["n"].Value);
            var unit = c.Groups["unit"].Value.ToLowerInvariant() switch
            {
                var u when u.StartsWith("bonus") => n == 1 ? "acción adicional" : "acciones adicionales",
                var u when u.StartsWith("action") => n == 1 ? "acción" : "acciones",
                var u when u.StartsWith("reaction") => n == 1 ? "reacción" : "reacciones",
                var u => Unit(u, n),
            };
            return $"{n} {unit}" + (c.Groups["ritual"].Success ? " o ritual" : "");
        }
        return text;
    }

    private static string Unit(string unit, int n) => unit.ToLowerInvariant().TrimEnd('s') switch
    {
        "round" => n == 1 ? "asalto" : "asaltos",
        "minute" => n == 1 ? "minuto" : "minutos",
        "hour" => n == 1 ? "hora" : "horas",
        "day" => n == 1 ? "día" : "días",
        var other => other,
    };
}
