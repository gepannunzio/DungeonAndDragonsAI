using System.Text;

namespace DndAi.Core.Conversation;

/// <summary>A run of text with the inline styles the chat can show.</summary>
public sealed record MarkupSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false)
{
    public static readonly MarkupSpan LineBreak = new("\n");
}

public sealed record MarkupParagraph(IReadOnlyList<MarkupSpan> Spans);

/// <summary>
/// Turns the small subset of Markdown the DM writes (bold, italic, inline code, headings, bullets)
/// into styled spans. Anything it does not understand stays as literal text.
/// </summary>
public static class ChatMarkup
{
    public static IReadOnlyList<MarkupParagraph> Parse(string text)
    {
        var paragraphs = new List<MarkupParagraph>();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var current = new List<MarkupSpan>();

        void Flush()
        {
            if (current.Count > 0)
                paragraphs.Add(new MarkupParagraph(current));
            current = [];
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0)
            {
                Flush();
                continue;
            }

            var heading = false;
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith('#'))
            {
                var hashes = trimmed.TakeWhile(c => c == '#').Count();
                if (hashes <= 6 && trimmed.Length > hashes && trimmed[hashes] == ' ')
                {
                    line = trimmed[(hashes + 1)..];
                    heading = true;
                }
            }
            else if (trimmed.StartsWith("- ") || trimmed.StartsWith("* "))
            {
                line = "• " + trimmed[2..];
            }

            if (current.Count > 0)
                current.Add(MarkupSpan.LineBreak);
            var spans = ParseInline(line);
            current.AddRange(heading ? spans.Select(s => s with { Bold = true }) : spans);
        }

        Flush();
        return paragraphs;
    }

    public static IReadOnlyList<MarkupSpan> ParseInline(string line)
    {
        var spans = new List<MarkupSpan>();
        var plain = new StringBuilder();
        var i = 0;

        void Emit(MarkupSpan span)
        {
            if (plain.Length > 0)
            {
                spans.Add(new MarkupSpan(plain.ToString()));
                plain.Clear();
            }
            spans.Add(span);
        }

        while (i < line.Length)
        {
            if (line[i] == '`' && TryClose(line, i, "`", out var code))
            {
                Emit(new MarkupSpan(code, Code: true));
                i += code.Length + 2;
            }
            else if (line.AsSpan(i).StartsWith("**") && TryClose(line, i, "**", out var bold))
            {
                foreach (var inner in ParseInline(bold))
                    Emit(inner with { Bold = true });
                i += bold.Length + 4;
            }
            else if (line[i] == '*' && TryClose(line, i, "*", out var italic))
            {
                foreach (var inner in ParseInline(italic))
                    Emit(inner with { Italic = true });
                i += italic.Length + 2;
            }
            else
            {
                plain.Append(line[i]);
                i++;
            }
        }

        if (plain.Length > 0)
            spans.Add(new MarkupSpan(plain.ToString()));
        return spans;
    }

    /// <summary>Finds the closing marker; the content must be non-empty and not start or end with a space.</summary>
    private static bool TryClose(string line, int start, string marker, out string content)
    {
        content = "";
        var from = start + marker.Length;
        if (from >= line.Length || line[from] == ' ' || (marker == "*" && line[from] == '*'))
            return false;

        var end = line.IndexOf(marker, from + 1, StringComparison.Ordinal);
        // A single '*' must not close on half of a "**".
        while (marker == "*" && end >= 0 && end + 1 < line.Length && line[end + 1] == '*')
            end = line.IndexOf(marker, end + 2, StringComparison.Ordinal);
        if (end < 0 || line[end - 1] == ' ')
            return false;

        content = line[from..end];
        return true;
    }
}
