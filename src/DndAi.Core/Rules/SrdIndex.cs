using System.Globalization;
using System.Text;

namespace DndAi.Core.Rules;

/// <param name="FromBook">From one of the player's imported books, whose headings come from font sizes and may miss an entry,
/// so its body is searched even when no heading matches.</param>
public sealed record SrdSection(string Chapter, string Title, IReadOnlyList<string> Path, int Level, string Body, bool FromBook = false);

/// <summary>
/// Splits the SRD markdown into sections by heading and finds the ones that best match a query.
/// Matching is keyword based: heading matches weigh more than body matches.
/// </summary>
public sealed class SrdIndex
{
    private readonly List<SrdSection> _sections;

    /// <param name="books">The player's own imported books (2024 campaigns), searched after the SRD's own headings.</param>
    public SrdIndex(IEnumerable<KeyValuePair<string, string>> chapters, IEnumerable<KeyValuePair<string, string>>? books = null)
    {
        _sections = chapters.SelectMany(c => Parse(c.Key, c.Value)).ToList();
        if (books is not null)
            _sections.AddRange(books.SelectMany(b => Parse(b.Key, b.Value)).Select(s => s with { FromBook = true }));
    }

    private SrdIndex(List<SrdSection> sections) => _sections = sections;

    /// <summary>A smaller index over some of these sections, sharing their text (the books but the rules, for ideas).</summary>
    public SrdIndex Where(Func<SrdSection, bool> keep) => new(_sections.Where(keep).ToList());

    public IReadOnlyList<SrdSection> Sections => _sections;

    public IReadOnlyList<SrdSection> Search(string query, int maxResults = 3)
    {
        var terms = Tokenize(query);
        if (terms.Count == 0)
            return [];
        var normalizedQuery = Normalize(query).Trim();

        return _sections
            .Select(s => (Section: s, Score: Score(s, terms, normalizedQuery)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Section.Body.Length)
            .Take(maxResults)
            .Select(x => x.Section)
            .ToList();
    }

    /// <summary>
    /// A looser search for ideas in books (a DM's question in plain words): sections with the most of the query's words in their
    /// heading or body, at least two of them (or the only one).
    /// </summary>
    public IReadOnlyList<SrdSection> SearchLoose(string query, int maxResults = 3)
    {
        var terms = Tokenize(query).Where(t => t.Length > 3).ToList();
        if (terms.Count == 0)
            return [];
        var needed = Math.Min(2, terms.Count);
        return _sections
            .Select(s =>
            {
                var title = Normalize(s.Title);
                var body = Normalize(s.Body);
                var hits = terms.Count(t => body.Contains(t, StringComparison.Ordinal) || title.Contains(t, StringComparison.Ordinal));
                return (Section: s, Hits: hits, Score: hits * 10 + terms.Count(t => title.Contains(t, StringComparison.Ordinal)) * 5);
            })
            .Where(x => x.Hits >= needed && x.Section.Body.Trim().Length > 80)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Section.Body.Length)
            .Take(maxResults)
            .Select(x => x.Section)
            .ToList();
    }

    /// <summary>Formats search results for the model, keeping the answer under <paramref name="maxChars"/>.</summary>
    public string Lookup(string query, int maxResults = 3, int maxChars = 6000)
    {
        var results = Search(query, maxResults);
        if (results.Count == 0)
            return $"No SRD section matched \"{query}\". Try a shorter query or the exact English name (for example \"Fireball\", \"Goblin\", \"Grappled\").";

        var sb = new StringBuilder();
        foreach (var section in results)
        {
            var header = $"## {string.Join(" > ", section.Path)} ({section.Chapter})\n";
            var remaining = maxChars - sb.Length - header.Length;
            if (remaining < 200)
                break;
            sb.Append(header);
            var body = section.Body.Trim();
            sb.Append(body.Length > remaining ? body[..remaining] + "\n[...truncated]" : body);
            sb.Append("\n\n");
        }
        return sb.ToString().TrimEnd();
    }

    private static int Score(SrdSection section, List<string> terms, string normalizedQuery)
    {
        var title = Normalize(section.Title);
        var titleTokens = Tokenize(section.Title);
        var score = 0;
        if (title == normalizedQuery)
            score += 100;
        foreach (var term in terms)
        {
            if (titleTokens.Contains(term))
                score += 10;
            else if (title.Contains(term, StringComparison.Ordinal))
                score += 4;
            if (section.Path.Take(section.Path.Count - 1).Any(p => Normalize(p).Contains(term, StringComparison.Ordinal)))
                score += 2;
        }
        // Body matches only count when the heading already matched something, so long
        // chapters that mention a word in passing do not drown out the real entry.
        if (score > 0)
        {
            var body = Normalize(section.Body);
            score += terms.Count(t => body.Contains(t, StringComparison.Ordinal));
        }
        else if (section.FromBook)
        {
            // A book page counts only when it has every word, and much more when it has the exact phrase
            // (a subclass or spell named in a column the heading pass missed).
            var body = Normalize(section.Body);
            if (terms.All(t => body.Contains(t, StringComparison.Ordinal)))
                score = terms.Count + (terms.Count > 1 && Collapse(body).Contains(Collapse(normalizedQuery), StringComparison.Ordinal) ? 15 : 0);
        }
        return score;
    }

    internal static IEnumerable<SrdSection> Parse(string chapter, string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var path = new List<(int Level, string Title)>();
        var body = new StringBuilder();
        (int Level, string Title)? current = null;

        SrdSection? Flush()
        {
            if (current is null)
                return null;
            var section = new SrdSection(chapter, current.Value.Title, path.Select(p => p.Title).ToList(), current.Value.Level, body.ToString());
            body.Clear();
            return section;
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            int level = 0;
            string? title = null;

            if (line.StartsWith('#'))
            {
                level = line.TakeWhile(c => c == '#').Count();
                if (level <= 6 && line.Length > level && line[level] == ' ')
                    title = line[(level + 1)..].Trim().TrimEnd('#').Trim();
            }
            else if (i + 1 < lines.Length && !string.IsNullOrWhiteSpace(line) && IsSetextUnderline(lines[i + 1], out var setextLevel))
            {
                level = setextLevel;
                title = line.Trim();
                i++; // skip the underline
            }

            if (title is null)
            {
                if (current is not null)
                    body.AppendLine(line);
                continue;
            }

            if (Flush() is { } done)
                yield return done;
            while (path.Count > 0 && path[^1].Level >= level)
                path.RemoveAt(path.Count - 1);
            path.Add((level, title));
            current = (level, title);
        }

        if (Flush() is { } last)
            yield return last;
    }

    private static string Collapse(string normalized) =>
        string.Join(' ', normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool IsSetextUnderline(string line, out int level)
    {
        var trimmed = line.Trim();
        level = 0;
        if (trimmed.Length < 3)
            return false;
        if (trimmed.All(c => c == '='))
            level = 1;
        else if (trimmed.All(c => c == '-'))
            level = 2;
        return level > 0;
    }

    private static List<string> Tokenize(string text) =>
        Normalize(text)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length > 1 && !StopWords.Contains(t))
            .Distinct()
            .ToList();

    private static readonly HashSet<string> StopWords = ["the", "of", "and", "a", "an", "to", "in", "on", "for", "or"];

    private static string Normalize(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }
        return sb.ToString();
    }
}
