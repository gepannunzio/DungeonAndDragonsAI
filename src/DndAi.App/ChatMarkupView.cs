using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DndAi.Core.Conversation;
using DndAi.Core.ViewModels;

namespace DndAi.App;

/// <summary>
/// Shows a chat message in a read-only RichTextBox, with the formatting parsed by <see cref="ChatMarkup"/>. It can mark the
/// paragraph the DM's voice is reading (<c>Highlight</c>, counted from 0) and the words a search looks for (<c>Search</c>).
/// </summary>
public static class ChatMarkupView
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(ChatMarkupView), new PropertyMetadata(null, OnContentChanged));

    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    /// <summary>The words a search looks for, marked wherever they appear; null marks nothing.</summary>
    public static readonly DependencyProperty SearchProperty = DependencyProperty.RegisterAttached(
        "Search", typeof(string), typeof(ChatMarkupView), new PropertyMetadata(null, OnContentChanged));

    public static string? GetSearch(DependencyObject element) => (string?)element.GetValue(SearchProperty);

    public static void SetSearch(DependencyObject element, string? value) => element.SetValue(SearchProperty, value);

    /// <summary>The paragraph being read aloud, counted from 0; -1 for none.</summary>
    public static readonly DependencyProperty HighlightProperty = DependencyProperty.RegisterAttached(
        "Highlight", typeof(int), typeof(ChatMarkupView), new PropertyMetadata(-1, OnHighlightChanged));

    public static int GetHighlight(DependencyObject element) => (int)element.GetValue(HighlightProperty);

    public static void SetHighlight(DependencyObject element, int value) => element.SetValue(HighlightProperty, value);

    private static readonly FontFamily CodeFont = new("Consolas");

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RichTextBox box)
            return;

        var term = GetSearch(box);
        var mark = box.TryFindResource("HighlightBrush") as Brush;
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        var paragraphs = ChatMarkup.Parse(GetText(box) ?? "");
        for (var i = 0; i < paragraphs.Count; i++)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, i == paragraphs.Count - 1 ? 0 : 10) };
            foreach (var span in paragraphs[i].Spans)
            {
                foreach (var inline in ToInlines(span, term, mark))
                    paragraph.Inlines.Add(inline);
            }
            document.Blocks.Add(paragraph);
        }
        box.Document = document;
        MarkReading(box);
    }

    private static void OnHighlightChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RichTextBox box)
            MarkReading(box);
    }

    /// <summary>Gives the paragraph being read a soft background, and takes it off the others.</summary>
    private static void MarkReading(RichTextBox box)
    {
        var index = GetHighlight(box);
        var brush = index < 0 ? null : box.TryFindResource("SpeakingBrush") as Brush;
        var i = 0;
        foreach (var block in box.Document.Blocks)
        {
            block.Background = i == index ? brush : null;
            i++;
        }
    }

    private static IEnumerable<Inline> ToInlines(MarkupSpan span, string? term, Brush? mark)
    {
        if (ReferenceEquals(span, MarkupSpan.LineBreak))
        {
            yield return new LineBreak();
            yield break;
        }
        var found = ChatSearchViewModel.FindAll(span.Text, term);
        var at = 0;
        foreach (var (start, length) in found)
        {
            if (start > at)
                yield return Styled(span, span.Text[at..start], null);
            yield return Styled(span, span.Text.Substring(start, length), mark);
            at = start + length;
        }
        if (at < span.Text.Length)
            yield return Styled(span, span.Text[at..], null);
    }

    private static Run Styled(MarkupSpan span, string text, Brush? background)
    {
        var run = new Run(text);
        if (span.Bold)
            run.FontWeight = FontWeights.SemiBold;
        if (span.Italic)
            run.FontStyle = FontStyles.Italic;
        if (span.Code)
            run.FontFamily = CodeFont;
        if (background is not null)
            run.Background = background;
        return run;
    }
}
