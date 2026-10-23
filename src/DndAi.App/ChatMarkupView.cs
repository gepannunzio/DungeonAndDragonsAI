using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DndAi.Core.Conversation;

namespace DndAi.App;

/// <summary>Shows a chat message in a read-only RichTextBox, with the formatting parsed by <see cref="ChatMarkup"/>.</summary>
public static class ChatMarkupView
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(ChatMarkupView), new PropertyMetadata(null, OnTextChanged));

    public static string? GetText(DependencyObject element) => (string?)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string? value) => element.SetValue(TextProperty, value);

    private static readonly FontFamily CodeFont = new("Consolas");

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RichTextBox box)
            return;

        var document = new FlowDocument { PagePadding = new Thickness(0) };
        var paragraphs = ChatMarkup.Parse(e.NewValue as string ?? "");
        for (var i = 0; i < paragraphs.Count; i++)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, i == paragraphs.Count - 1 ? 0 : 10) };
            foreach (var span in paragraphs[i].Spans)
                paragraph.Inlines.Add(ToInline(span));
            document.Blocks.Add(paragraph);
        }
        box.Document = document;
    }

    private static Inline ToInline(MarkupSpan span)
    {
        if (ReferenceEquals(span, MarkupSpan.LineBreak))
            return new LineBreak();

        var run = new Run(span.Text);
        if (span.Bold)
            run.FontWeight = FontWeights.SemiBold;
        if (span.Italic)
            run.FontStyle = FontStyles.Italic;
        if (span.Code)
            run.FontFamily = CodeFont;
        return run;
    }
}
