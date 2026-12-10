using System.Text.RegularExpressions;

namespace DndAi.Core.Conversation;

/// <summary>
/// What the chat shows of a DM reply while it is still being written: the narration before its first fenced block (the board,
/// the sheets and the rest come at the end and are never shown as text), cut at the last finished sentence so words do not
/// flicker in half. Its paragraphs, numbered like <see cref="ChatMarkup.Parse"/> numbers them, go to the narrator one by one.
/// </summary>
public static partial class LiveNarration
{
    [GeneratedRegex(@"\n[ \t]*\n\s*")]
    private static partial Regex ParagraphBreak();

    /// <summary>The narration written so far, before any fenced block and without a block's first backticks.</summary>
    public static string Narration(string raw)
    {
        var text = raw.Replace("\r\n", "\n");
        var fence = text.IndexOf("```", StringComparison.Ordinal);
        if (fence >= 0)
            text = text[..fence];
        // "`" or "``" at the very end may be the start of a block.
        return text.TrimEnd('`');
    }

    /// <summary>The narration so far, up to its last finished sentence or line.</summary>
    public static string Visible(string raw)
    {
        var text = Narration(raw);
        for (var i = text.Length - 1; i >= 0; i--)
        {
            var c = text[i];
            if (c == '\n')
                return text[..i].TrimEnd();
            if (".!?…:;»\")".Contains(c) && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
                return text[..(i + 1)].TrimEnd();
        }
        return "";
    }

    /// <summary>The paragraphs of a text, as the chat splits them (blank lines between).</summary>
    public static IReadOnlyList<string> Paragraphs(string text) =>
        ParagraphBreak().Split(text.Replace("\r\n", "\n")).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    /// <summary>
    /// The paragraphs already finished: every one but the last, which may still be growing, unless a blank line or a fenced
    /// block came after it.
    /// </summary>
    public static IReadOnlyList<string> FinishedParagraphs(string raw)
    {
        var narration = Narration(raw);
        var paragraphs = Paragraphs(narration);
        var lastDone = raw.Contains("```", StringComparison.Ordinal) || narration.TrimEnd(' ', '\t').EndsWith("\n\n", StringComparison.Ordinal);
        return lastDone || paragraphs.Count == 0 ? paragraphs : paragraphs.Take(paragraphs.Count - 1).ToList();
    }
}
