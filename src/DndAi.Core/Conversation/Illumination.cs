using System.Text.RegularExpressions;

namespace DndAi.Core.Conversation;

/// <summary>
/// How the chat dresses the DM's narration as an illuminated manuscript: a drop cap on the first letter of a reply, the
/// names of the characters who speak in red, and a fleuron for a scene break. It only reads the parsed paragraphs; the
/// text stays the same, so search, copying and the voice see what the DM wrote.
/// </summary>
public static partial class Illumination
{
    /// <summary>The shortest first paragraph that gets a drop cap: shorter ones would not wrap around it.</summary>
    public const int MinLength = 100;

    /// <summary>
    /// The drop cap of a reply: the first letter of its first paragraph, when that paragraph is narration (not a heading, a
    /// list, a name that speaks or a line of code), starts with a letter and is long enough to wrap around it; else null.
    /// </summary>
    public static string? Initial(IReadOnlyList<MarkupParagraph> paragraphs)
    {
        if (paragraphs.Count == 0 || paragraphs[0].Spans is not [var first, ..] || first.Bold || first.Code)
            return null;
        if (first.Text.Length == 0 || !char.IsLetter(first.Text[0]))
            return null;
        // A letter that a combining accent follows ("A" + "́") stays whole.
        var length = first.Text.Length > 1 && char.GetUnicodeCategory(first.Text[1]) == System.Globalization.UnicodeCategory.NonSpacingMark ? 2 : 1;
        if (paragraphs[0].Spans.Sum(s => s.Text.Length) < MinLength)
            return null;
        return first.Text[..length];
    }

    /// <summary>The paragraphs with the drop cap's letter taken off the first one (the same paragraphs when there is none).</summary>
    public static IReadOnlyList<MarkupParagraph> WithoutInitial(IReadOnlyList<MarkupParagraph> paragraphs)
    {
        if (Initial(paragraphs) is not { } initial)
            return paragraphs;
        var spans = paragraphs[0].Spans.ToList();
        spans[0] = spans[0] with { Text = spans[0].Text[initial.Length..] };
        if (spans[0].Text.Length == 0)
            spans.RemoveAt(0);
        return [new MarkupParagraph(spans), .. paragraphs.Skip(1)];
    }

    /// <summary>
    /// Whether this span is the name of someone who speaks: bold, at the start of a line, and ending in a colon
    /// ("**Mara:**", or "**Mara**:" where the colon follows), the way the DM marks dialogue for the voices.
    /// </summary>
    public static bool IsSpeaker(MarkupParagraph paragraph, int index)
    {
        var spans = paragraph.Spans;
        if (index < 0 || index >= spans.Count)
            return false;
        var span = spans[index];
        if (!span.Bold || span.Code || ReferenceEquals(span, MarkupSpan.LineBreak))
            return false;
        if (index > 0 && !ReferenceEquals(spans[index - 1], MarkupSpan.LineBreak))
            return false;
        var text = span.Text.Trim();
        string name;
        if (text.EndsWith(':'))
            name = text[..^1].TrimEnd();
        else if (index + 1 < spans.Count && !spans[index + 1].Bold && spans[index + 1].Text.TrimStart().StartsWith(':'))
            name = text;
        else
            return false;
        return name.Length is > 0 and <= 40 && !name.Contains('*');
    }

    [GeneratedRegex(@"^(-{3,}|_{3,}|\*{3,}|(\* *){3,}|• \* \*|⁂|~{3,})$")]
    private static partial Regex Break();

    /// <summary>A line that only separates two scenes ("---", "***", "* * *", "⁂"): the chat draws a fleuron there.</summary>
    public static bool IsSceneBreak(MarkupParagraph paragraph)
    {
        if (paragraph.Spans.Any(s => ReferenceEquals(s, MarkupSpan.LineBreak)))
            return false;
        var text = string.Concat(paragraph.Spans.Select(s => s.Text)).Trim();
        return text.Length > 0 && Break().IsMatch(text);
    }
}
