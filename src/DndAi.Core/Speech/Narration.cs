using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Conversation;

namespace DndAi.Core.Speech;

/// <summary>A voice the player can pick for the DM.</summary>
/// <param name="Id">Stable id kept in settings, such as "windows:Microsoft Sabina" or "piper:es_AR-daniela-high".</param>
public sealed record VoiceInfo(string Id, string Name, string Language);

/// <summary>One paragraph to say, the voice to say it with, and a number that tells the narrator which paragraph it is.</summary>
public sealed record SpeechLine(string Text, string? VoiceId, int Tag);

/// <summary>Reads text aloud. The app provides one per engine (Windows voices, Piper); tests use a fake.</summary>
public interface ISpeaker
{
    IReadOnlyList<VoiceInfo> Voices { get; }

    /// <summary>Speaks the text with the voice, and finishes when it is done or cancelled.</summary>
    Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Speaks lines as they come (the next may not be written yet), one after another, calling <paramref name="onLine"/> with each
    /// line's tag when it starts. The default says each with <see cref="SpeakAsync"/>; a speaker that can prepare the next line
    /// while one plays does so.
    /// </summary>
    async Task SpeakLinesAsync(IAsyncEnumerable<SpeechLine> lines, double rate, Action<int>? onLine, CancellationToken cancellationToken = default)
    {
        await foreach (var line in lines.WithCancellation(cancellationToken))
        {
            onLine?.Invoke(line.Tag);
            await SpeakAsync(line.Text, line.VoiceId, rate, cancellationToken);
        }
    }
}

/// <summary>A speaker that may have to download or load something first, and says so while it waits.</summary>
public interface IReportsSpeechProgress
{
    IProgress<string>? Progress { get; set; }
}

/// <summary>
/// All the voices on this PC in one list, natural ones first: each voice id names its engine ("supertonic:", "piper:"),
/// and the id picks the speaker. An unknown id goes to the first speaker's default voice.
/// </summary>
public sealed class VoiceRouter : ISpeaker, IReportsSpeechProgress
{
    private readonly IReadOnlyList<ISpeaker> _speakers;
    private IProgress<string>? _progress;

    public VoiceRouter(params ISpeaker[] speakers)
    {
        _speakers = speakers;
        Voices = speakers.SelectMany(s => s.Voices).ToList();
    }

    public IReadOnlyList<VoiceInfo> Voices { get; }

    public IProgress<string>? Progress
    {
        get => _progress;
        set
        {
            _progress = value;
            foreach (var speaker in _speakers.OfType<IReportsSpeechProgress>())
                speaker.Progress = value;
        }
    }

    public Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default)
    {
        var owner = _speakers.FirstOrDefault(s => s.Voices.Any(v => v.Id == voiceId));
        return owner is not null
            ? owner.SpeakAsync(text, voiceId, rate, cancellationToken)
            : _speakers[0].SpeakAsync(text, null, rate, cancellationToken);
    }

    /// <summary>The engine of the first line's voice says them all (a voice it lacks becomes its default one).</summary>
    public async Task SpeakLinesAsync(IAsyncEnumerable<SpeechLine> lines, double rate, Action<int>? onLine, CancellationToken cancellationToken = default)
    {
        await using var reader = lines.GetAsyncEnumerator(cancellationToken);
        if (!await reader.MoveNextAsync())
            return;
        var first = reader.Current;
        var owner = _speakers.FirstOrDefault(s => s.Voices.Any(v => v.Id == first.VoiceId));
        var all = Rest(first, reader);
        if (owner is null)
        {
            owner = _speakers[0];
            all = Rest(first with { VoiceId = null }, reader);
        }
        await owner.SpeakLinesAsync(all, rate, onLine, cancellationToken);

        static async IAsyncEnumerable<SpeechLine> Rest(SpeechLine first, IAsyncEnumerator<SpeechLine> reader)
        {
            yield return first;
            while (await reader.MoveNextAsync())
                yield return reader.Current;
        }
    }
}

/// <summary>Turns a DM reply into what a narrator should say: plain sentences, without formatting or the player's dice lines.</summary>
public static partial class Narration
{
    [GeneratedRegex(@"^\s*(🎲|🗺).*$", RegexOptions.Multiline)]
    private static partial Regex AppLine();

    /// <summary>
    /// What to say for each paragraph of a reply, numbered as the chat shows them (<see cref="LiveNarration.Paragraphs"/>), leaving
    /// out paragraphs with nothing to say (a dice line).
    /// </summary>
    public static IReadOnlyList<(int Index, string Text)> ToSpeechParagraphs(string markdown) =>
        LiveNarration.Paragraphs(markdown)
            .Select((paragraph, index) => (index, ToSpeech(paragraph).Replace('\n', ' ')))
            .Where(p => p.Item2.Length > 0)
            .ToList();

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
