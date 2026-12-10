using System.Threading.Channels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Conversation;
using DndAi.Core.Settings;
using DndAi.Core.Speech;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The DM's voice in the chat: reads each new reply aloud (starting while it is still being written), can be stopped, and can
/// read an older one again. It tells the chat which paragraph it is reading, so the chat can mark it.
/// </summary>
public sealed partial class NarratorViewModel : ObservableObject
{
    /// <summary>Stands for the reply still being written, until the chat shows it as an entry of its own.</summary>
    public static readonly object LiveEntry = new();

    private readonly ISpeaker? _speaker;
    private readonly Func<AppSettings> _settings;
    private readonly SynchronizationContext? _ui;
    private CancellationTokenSource? _current;
    private Channel<SpeechLine>? _live;
    private int _liveQueued;
    private object? _target;

    /// <param name="speaker">Null when there is no voice on this machine; the chat then stays silent.</param>
    public NarratorViewModel(ISpeaker? speaker, Func<AppSettings> settings)
    {
        _speaker = speaker;
        _settings = settings;
        _ui = SynchronizationContext.Current;
        _progress = new Progress<string>(message => Status = message);
    }

    // Made on the UI thread, so download messages come back on it.
    private readonly Progress<string> _progress;

    public bool IsAvailable => _speaker is not null;

    /// <summary>Who speaks with which voice: a paragraph that starts with a character's name in bold is read in theirs.</summary>
    public VoiceCast? Cast { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private bool _isSpeaking;

    /// <summary>A download in progress or a voice problem. Empty while all is well.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>The chat entry being read (or <see cref="LiveEntry"/>), and the paragraph of it, counted from 0; -1 for none.</summary>
    [ObservableProperty]
    private object? _speakingEntry;

    [ObservableProperty]
    private int _speakingParagraph = -1;

    private bool Wanted => _speaker is not null && _settings().VoiceEnabled;

    /// <summary>Reads a new DM reply, if the player wants replies read. <paramref name="entry"/> is where the chat shows it.</summary>
    public Task ReadNewAsync(string narration, object? entry = null) =>
        Wanted ? ReadAsync(narration, entry) : Task.CompletedTask;

    /// <summary>Reads a chat entry again, on request; it interrupts whatever is being read.</summary>
    [RelayCommand]
    private Task ReadEntryAsync(ChatEntry? entry) =>
        entry is { Author: ChatAuthor.DungeonMaster } ? ReadAsync(entry.Text, entry) : Task.CompletedTask;

    private bool CanStop() => IsSpeaking;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        _live?.Writer.TryComplete();
        _live = null;
        _current?.Cancel();
    }

    /// <summary>A reply starts being written: its paragraphs will come one by one with <see cref="LiveParagraphs"/>.</summary>
    public void BeginLive()
    {
        if (!Wanted)
            return;
        _live?.Writer.TryComplete();
        _live = Channel.CreateUnbounded<SpeechLine>();
        _liveQueued = 0;
        _ = SpeakAsync(_live.Reader.ReadAllAsync(), LiveEntry);
    }

    /// <summary>
    /// The reply being written started over (the DM looked a rule up and writes its reply now): what was being read of it
    /// stops, and the new text is read from its start.
    /// </summary>
    public void RestartLive()
    {
        if (_live is null || _liveQueued == 0)
            return;
        Stop();
        BeginLive();
    }

    /// <summary>The finished paragraphs of the reply being written, all of them so far; the new ones are read.</summary>
    public void LiveParagraphs(IReadOnlyList<string> finished)
    {
        if (_live is null)
            return;
        for (; _liveQueued < finished.Count; _liveQueued++)
            Queue(_live, finished[_liveQueued], _liveQueued);
    }

    /// <summary>
    /// The reply is done: what was not read yet is read, and the marks move to the entry the chat shows it in. Without a live
    /// reading (live text off, or the voice was off when it began) the whole reply is read now.
    /// </summary>
    public Task EndLiveAsync(string narration, object? entry)
    {
        if (_live is not { } live)
            return ReadNewAsync(narration, entry);
        _live = null;
        _target = entry;
        if (ReferenceEquals(SpeakingEntry, LiveEntry))
            SpeakingEntry = entry;
        var paragraphs = LiveNarration.Paragraphs(narration);
        for (var i = _liveQueued; i < paragraphs.Count; i++)
            Queue(live, paragraphs[i], i);
        live.Writer.TryComplete();
        return Task.CompletedTask;
    }

    /// <summary>The reply being written failed: what it said is not part of the story, so the voice stops.</summary>
    public void CancelLive()
    {
        if (_live is null)
            return;
        Stop();
    }

    private void Queue(Channel<SpeechLine> live, string paragraph, int index)
    {
        var settings = _settings();
        foreach (var line in Lines(paragraph, index, settings.VoiceId, settings.NpcVoices))
            live.Writer.TryWrite(line);
    }

    /// <summary>
    /// What to say for a paragraph: the narrator's voice, and each character's lines in their own voice (without their name)
    /// when the narrator's is a natural voice and the player wants them; otherwise the whole paragraph, names included.
    /// </summary>
    private IEnumerable<SpeechLine> Lines(string paragraph, int index, string narrator, bool npcVoices)
    {
        var cast = npcVoices ? Cast : null;
        var parts = Dialogue.Parts(paragraph);
        if (cast is null || parts.All(p => p.Speaker is null))
        {
            var text = Narration.ToSpeech(paragraph).Replace('\n', ' ');
            if (text.Length > 0)
                yield return new SpeechLine(text, narrator, index);
            yield break;
        }
        foreach (var (speaker, words) in parts)
        {
            var text = Narration.ToSpeech(words).Replace('\n', ' ');
            if (text.Length > 0)
                yield return new SpeechLine(text, speaker is null ? narrator : cast.VoiceFor(speaker, narrator) ?? narrator, index);
        }
    }

    private Task ReadAsync(string markdown, object? entry)
    {
        if (_speaker is null)
            return Task.CompletedTask;
        var settings = _settings();
        var lines = LiveNarration.Paragraphs(markdown).SelectMany((p, i) => Lines(p, i, settings.VoiceId, settings.NpcVoices)).ToList();
        if (lines.Count == 0)
            return Task.CompletedTask;
        _live?.Writer.TryComplete();
        _live = null;
        return SpeakAsync(ToAsync(lines), entry);
    }

    private static async IAsyncEnumerable<SpeechLine> ToAsync(IEnumerable<SpeechLine> lines)
    {
        foreach (var line in lines)
            yield return line;
        await Task.CompletedTask;
    }

    private async Task SpeakAsync(IAsyncEnumerable<SpeechLine> lines, object? entry)
    {
        _current?.Cancel();
        using var cts = new CancellationTokenSource();
        _current = cts;
        _target = entry;
        var settings = _settings();
        if (_speaker is IReportsSpeechProgress reporting)
            reporting.Progress = _progress;
        try
        {
            // Speaking starts with the first line; until then a live reply may still be on its first paragraph.
            await _speaker!.SpeakLinesAsync(lines, settings.VoiceRate, tag => OnUi(() =>
            {
                if (_current != cts)
                    return;
                IsSpeaking = true;
                SpeakingEntry = _target;
                SpeakingParagraph = tag;
            }), cts.Token);
            Status = null;
        }
        catch (OperationCanceledException)
        {
            Status = null;
        }
        catch (SpeechException ex)
        {
            Status = ex.Message;
        }
        finally
        {
            if (_current == cts)
            {
                _current = null;
                IsSpeaking = false;
                SpeakingEntry = null;
                SpeakingParagraph = -1;
            }
        }
    }

    private void OnUi(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
            action();
        else
            _ui.Post(_ => action(), null);
    }
}
