using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Speech;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// What the DM's replies carry besides the narration for the players' sake (Content/Prompts/dm-story.md): the party's journal,
/// who speaks with which voice, and, when the player asks for them, a few suggested actions.
/// </summary>
public sealed partial class ChatViewModel
{
    private readonly Action<Settings.AppSettings>? _saveSettings;

    /// <summary>The people, places and quests the DM wrote down for the party, rebuilt by replaying the transcript.</summary>
    public JournalViewModel Journal { get; } = new();

    /// <summary>Who speaks with which voice, learned from the replies (the narrator reads the rest).</summary>
    public VoiceCast Cast { get; } = new();

    /// <summary>The latest reply's suggested actions, while suggestions are on; they fill the input box when picked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestions))]
    private IReadOnlyList<string> _suggestions = [];

    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>The player wants the DM to end each reply with a few ideas (kept in the settings).</summary>
    [ObservableProperty]
    private bool _suggestActions;

    partial void OnSuggestActionsChanged(bool value)
    {
        if (!value)
            Suggestions = [];
        if (_saveSettings is { } save && _settings().SuggestActions != value)
            save(_settings() with { SuggestActions = value });
    }

    /// <summary>Suggestions are for playing alone: with others at the table the DM writes none.</summary>
    public bool CanSuggest => Table is null;

    /// <summary>Puts a suggested action in the input box, before anything already written there (a roll, say); it is not sent yet.</summary>
    [RelayCommand]
    private void UseSuggestion(string? suggestion)
    {
        if (string.IsNullOrWhiteSpace(suggestion))
            return;
        Input = Input.Trim().Length == 0 ? suggestion : $"{suggestion}\n{Input.TrimEnd()}";
        Suggestions = [];
    }

    /// <summary>What goes in the app note so the DM writes its ideas only when the player wants them.</summary>
    private string? SuggestionsNote() => SuggestActions && CanSuggest ? ChoicesBlock.AppNote : null;

    /// <summary>Takes the journal, voices and choices blocks out of a reply and keeps what they say.</summary>
    private string TakeStoryBlocks(string text, bool live)
    {
        var (withoutJournal, entries) = JournalBlock.Extract(text);
        var (withoutVoices, voices) = VoicesBlock.Extract(withoutJournal);
        var (narration, choices) = ChoicesBlock.Extract(withoutVoices);
        Journal.Apply(entries, live);
        // Their pins go on the region map once the reply's pictures are read.
        _replyPlaces.AddRange(entries.Where(e => e.Kind == JournalKind.Place));
        Cast.Hint(voices);
        Cast.Learn(narration);
        Suggestions = SuggestActions && CanSuggest ? choices : [];
        return narration;
    }
}
