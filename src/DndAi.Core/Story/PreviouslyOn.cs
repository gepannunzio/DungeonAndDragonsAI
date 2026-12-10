using System.Text.RegularExpressions;

namespace DndAi.Core.Story;

/// <summary>
/// «Previamente en…»: what a campaign shows when it opens again, from its notebook. The last entry of the session log the DM
/// keeps, or, before the first one, where the game stands (the notebook's state, which has no spoilers).
/// </summary>
public static partial class PreviouslyOn
{
    public const int MaxLength = 1500;

    [GeneratedRegex(@"^#{1,3}[ \t]+", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"^#{1,3}[ \t]+[^\n]*\n?", RegexOptions.Multiline)]
    private static partial Regex HeadingLine();

    /// <summary>The recap's text, or null when the notebook has nothing to tell.</summary>
    public static string? Text(string sessions, string state)
    {
        // The state's own title ("# Estado") says nothing; a session's ("Sesión 3") stays as its first line.
        var text = LastEntry(sessions) ?? Clean(HeadingLine().Replace(state.Replace("\r\n", "\n"), ""));
        if (text is null)
            return null;
        if (text.Length > MaxLength)
        {
            // Cut at the last line that fits.
            var cut = text[..MaxLength];
            var line = cut.LastIndexOf('\n');
            text = (line > MaxLength / 2 ? cut[..line] : cut).TrimEnd() + "…";
        }
        return text;
    }

    /// <summary>
    /// The session log's last entry: from its last entry heading ("## Sesión 3") to the end, with the headings as plain lines.
    /// The entries are the log's top-level headings: deeper ones ("### Botín") belong to an entry.
    /// </summary>
    public static string? LastEntry(string sessions)
    {
        var log = sessions.Replace("\r\n", "\n").Trim();
        if (log.Length == 0)
            return null;
        var headings = Heading().Matches(log).Select(m => (m.Index, Level: m.Value.TrimEnd().Length)).ToList();
        // A lone "# Sesiones" on the first line, over the entries' own headings, is the log's title.
        if (headings.Count > 1 && headings[0] is { Index: 0, Level: 1 } && headings.Skip(1).All(h => h.Level > 1))
            headings.RemoveAt(0);
        if (headings.Count > 0)
        {
            var level = headings.Min(h => h.Level);
            return Clean(log[headings.Last(h => h.Level == level).Index..]);
        }
        // Without headings the latest is at the end: past the limit, show the end.
        if (log.Length <= MaxLength)
            return Clean(log);
        var tail = log[^(MaxLength - 1)..];
        var line = tail.IndexOf('\n');
        return Clean(line >= 0 && line < MaxLength / 2 ? tail[(line + 1)..] : tail) is { } text ? "…" + text : null;
    }

    private static string? Clean(string text)
    {
        text = Heading().Replace(text.Replace("\r\n", "\n"), "").Trim();
        return text.Length == 0 ? null : text;
    }
}
