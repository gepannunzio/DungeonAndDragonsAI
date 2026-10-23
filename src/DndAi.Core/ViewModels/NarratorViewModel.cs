using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Settings;
using DndAi.Core.Speech;

namespace DndAi.Core.ViewModels;

/// <summary>The DM's voice in the chat: reads each new reply aloud, can be stopped, and can read an older one again.</summary>
public sealed partial class NarratorViewModel : ObservableObject
{
    private readonly ISpeaker? _speaker;
    private readonly Func<AppSettings> _settings;
    private CancellationTokenSource? _current;

    /// <param name="speaker">Null when there is no voice on this machine; the chat then stays silent.</param>
    public NarratorViewModel(ISpeaker? speaker, Func<AppSettings> settings)
    {
        _speaker = speaker;
        _settings = settings;
        _progress = new Progress<string>(message => Status = message);
    }

    // Made on the UI thread, so download messages come back on it.
    private readonly Progress<string> _progress;

    public bool IsAvailable => _speaker is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopCommand))]
    private bool _isSpeaking;

    /// <summary>A download in progress or a voice problem. Empty while all is well.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Reads a new DM reply, if the player wants replies read.</summary>
    public Task ReadNewAsync(string narration) =>
        _settings().VoiceEnabled ? ReadAsync(narration) : Task.CompletedTask;

    /// <summary>Reads a chat entry again, on request; it interrupts whatever is being read.</summary>
    [RelayCommand]
    private Task ReadEntryAsync(ChatEntry? entry) =>
        entry is { Author: ChatAuthor.DungeonMaster } ? ReadAsync(entry.Text) : Task.CompletedTask;

    private bool CanStop() => IsSpeaking;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => _current?.Cancel();

    private async Task ReadAsync(string markdown)
    {
        if (_speaker is null)
            return;
        var text = Narration.ToSpeech(markdown);
        if (text.Length == 0)
            return;
        _current?.Cancel();
        using var cts = new CancellationTokenSource();
        _current = cts;
        var settings = _settings();
        if (_speaker is IReportsSpeechProgress reporting)
            reporting.Progress = _progress;
        IsSpeaking = true;
        try
        {
            await _speaker.SpeakAsync(text, settings.VoiceId, settings.VoiceRate, cts.Token);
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
            }
        }
    }
}
