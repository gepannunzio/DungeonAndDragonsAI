using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Conversation;

namespace DndAi.Core.Speech;

/// <summary>A voice the player can pick for the DM.</summary>
/// <param name="Id">Stable id kept in settings, such as "windows:Microsoft Sabina" or "piper:es_AR-daniela-high".</param>
public sealed record VoiceInfo(string Id, string Name, string Language);

/// <summary>Reads text aloud. The app provides one per engine (Windows voices, Piper); tests use a fake.</summary>
public interface ISpeaker
{
    IReadOnlyList<VoiceInfo> Voices { get; }

    /// <summary>Speaks the text with the voice, and finishes when it is done or cancelled.</summary>
    Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default);
}

/// <summary>Turns a DM reply into what a narrator should say: plain sentences, without formatting or the player's dice lines.</summary>
public static partial class Narration
{
    [GeneratedRegex(@"^\s*(🎲|🗺).*$", RegexOptions.Multiline)]
    private static partial Regex AppLine();

    /// <summary>One paragraph per line, so the speaker can start on the first while it makes the rest.</summary>
    public static string ToSpeech(string markdown)
    {
        var paragraphs = new List<string>();
        foreach (var paragraph in ChatMarkup.Parse(AppLine().Replace(markdown, "")))
        {
            // Each line of a paragraph (a heading, a list item) becomes a sentence of its own.
            var lines = new List<string>();
            var line = new StringBuilder();
            foreach (var span in paragraph.Spans.Append(MarkupSpan.LineBreak))
            {
                if (!ReferenceEquals(span, MarkupSpan.LineBreak))
                {
                    line.Append(span.Text);
                    continue;
                }
                var text = line.ToString().Replace("•", "").Trim();
                line.Clear();
                if (text.Length > 0)
                    lines.Add(".!?…:;»\"".Contains(text[^1]) ? text : text + ".");
            }
            if (lines.Count > 0)
                paragraphs.Add(string.Join(" ", lines));
        }
        return string.Join("\n", paragraphs);
    }
}
