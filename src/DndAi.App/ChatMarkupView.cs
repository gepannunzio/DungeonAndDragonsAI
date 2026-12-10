using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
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

    /// <summary>
    /// The DM's narration, dressed as a manuscript: an illuminated drop cap, the names that speak in red and a fleuron for a
    /// scene break (<see cref="Illumination"/>).
    /// </summary>
    public static readonly DependencyProperty IlluminateProperty = DependencyProperty.RegisterAttached(
        "Illuminate", typeof(bool), typeof(ChatMarkupView), new PropertyMetadata(false, OnContentChanged));

    public static bool GetIlluminate(DependencyObject element) => (bool)element.GetValue(IlluminateProperty);

    public static void SetIlluminate(DependencyObject element, bool value) => element.SetValue(IlluminateProperty, value);

    private static readonly FontFamily CodeFont = new("Consolas");

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RichTextBox box)
            return;

        var term = GetSearch(box);
        var mark = box.TryFindResource("HighlightBrush") as Brush;
        var document = new FlowDocument { PagePadding = new Thickness(0) };
        var paragraphs = ChatMarkup.Parse(GetText(box) ?? "");
        var illuminate = GetIlluminate(box);
        var initial = illuminate ? Illumination.Initial(paragraphs) : null;
        if (initial is not null)
            paragraphs = Illumination.WithoutInitial(paragraphs);
        var speakerBrush = illuminate ? box.TryFindResource("MarkBrush") as Brush : null;
        for (var i = 0; i < paragraphs.Count; i++)
        {
            var bottom = i == paragraphs.Count - 1 ? 0 : 10;
            // One block per paragraph, always: the voice's highlight counts them.
            if (illuminate && Illumination.IsSceneBreak(paragraphs[i]))
            {
                var fleuron = new ContentControl { Width = 120, Focusable = false };
                fleuron.SetResourceReference(FrameworkElement.StyleProperty, "Fleuron");
                document.Blocks.Add(new BlockUIContainer(fleuron) { Margin = new Thickness(0, 4, 0, bottom + 4) });
                continue;
            }
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, bottom) };
            if (i == 0 && initial is not null && DropCap(box, initial) is { } cap)
            {
                paragraph.Inlines.Add(cap);
                // The letter stays in the text, too small to see, so copying the paragraph keeps the whole word.
                paragraph.Inlines.Add(new Run(initial) { FontSize = 1, Foreground = Brushes.Transparent });
            }
            else if (i == 0 && initial is not null)
            {
                paragraph.Inlines.Add(new Run(initial));
            }
            var spans = paragraphs[i].Spans;
            for (var s = 0; s < spans.Count; s++)
            {
                var speaker = speakerBrush is not null && Illumination.IsSpeaker(paragraphs[i], s);
                foreach (var inline in ToInlines(spans[s], term, mark))
                {
                    if (speaker)
                        inline.Foreground = speakerBrush;
                    paragraph.Inlines.Add(inline);
                }
            }
            document.Blocks.Add(paragraph);
        }
        box.Document = document;
        MarkReading(box);
    }

    /// <summary>
    /// The illuminated initial: the letter drawn in red with a gold rim, from the top of the first line's capitals down to the
    /// second line's baseline, in a floater the text wraps around. Null when the fonts cannot be measured.
    /// </summary>
    private static Floater? DropCap(RichTextBox box, string letter)
    {
        if (box.TryFindResource("InitialFont") is not FontFamily initialFont)
            return null;
        try
        {
            var size = box.FontSize;
            var dpi = VisualTreeHelper.GetDpi(box).PixelsPerDip;
            var body = new Typeface(box.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            // The document's own lines: the family's line spacing, the first baseline where the family puts it.
            var lineHeight = box.FontFamily.LineSpacing * size;
            var firstBaseline = box.FontFamily.Baseline * size;
            var height = lineHeight + body.CapsHeight * size;
            var face = new Typeface(initialFont, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            if (face.CapsHeight <= 0 || height <= 0)
                return null;
            var text = new FormattedText(letter, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face,
                height / face.CapsHeight, Brushes.Black, dpi);
            var geometry = text.BuildGeometry(new Point(0, 0));
            var bounds = geometry.Bounds;
            if (bounds.IsEmpty || bounds.Width <= 0)
                return null;
            var rim = Math.Max(0.7, size / 22);
            geometry.Transform = new TranslateTransform(rim - bounds.Left, firstBaseline + lineHeight - text.Baseline);
            var path = new Path
            {
                Data = geometry,
                StrokeThickness = rim,
                StrokeLineJoin = PenLineJoin.Round,
                Width = bounds.Width + 2 * rim,
                Height = Math.Ceiling(2 * lineHeight),
                IsHitTestVisible = false,
                SnapsToDevicePixels = true,
            };
            path.SetResourceReference(Shape.FillProperty, "SealBrush");
            path.SetResourceReference(Shape.StrokeProperty, "GoldBrush");
            return new Floater(new BlockUIContainer(path) { Margin = new Thickness(0), Padding = new Thickness(0) })
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = path.Width + size * 0.22,
                Margin = new Thickness(0),
                Padding = new Thickness(0),
            };
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            // A font without the measures (a user's pick) shows the plain letter instead.
            return null;
        }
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
