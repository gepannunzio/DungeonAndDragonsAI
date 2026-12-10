using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The party's journal as the players see it: the people, places and quests the DM wrote down, shown over the chat. It marks
/// itself when a live reply changes it while it is closed.
/// </summary>
public sealed partial class JournalViewModel : ObservableObject
{
    private readonly Journal _journal = new();

    public IReadOnlyList<JournalEntry> People => _journal.People;

    public IReadOnlyList<JournalEntry> Places => _journal.Places;

    public IReadOnlyList<JournalEntry> Quests => _journal.Quests;

    public IReadOnlyList<JournalEntry> Entries => _journal.Entries;

    public bool IsEmpty => _journal.IsEmpty;

    public bool HasPeople => People.Count > 0;

    public bool HasPlaces => Places.Count > 0;

    public bool HasQuests => Quests.Count > 0;

    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Something new was written since the player last looked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    private bool _hasNews;

    public string ButtonText => HasNews ? "Diario •" : "Diario";

    /// <summary>A reply's journal entries; a live reply that changes something marks the journal until it is opened.</summary>
    public void Apply(IReadOnlyList<JournalEntry> entries, bool live)
    {
        if (entries.Count == 0 || _journal.Apply(entries) == 0)
            return;
        Refresh();
        if (live && !IsOpen)
            HasNews = true;
    }

    /// <summary>The host's whole journal, for a player who joined from afar.</summary>
    public void Load(IReadOnlyList<JournalEntry>? entries, bool live)
    {
        entries ??= [];
        if (entries.SequenceEqual(_journal.Entries))
            return;
        var grew = entries.Except(_journal.Entries).Any();
        _journal.Clear();
        _journal.Apply(entries);
        Refresh();
        if (live && grew && !IsOpen)
            HasNews = true;
    }

    [RelayCommand]
    private void Open()
    {
        IsOpen = true;
        HasNews = false;
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    private void Refresh()
    {
        OnPropertyChanged(nameof(People));
        OnPropertyChanged(nameof(Places));
        OnPropertyChanged(nameof(Quests));
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasPeople));
        OnPropertyChanged(nameof(HasPlaces));
        OnPropertyChanged(nameof(HasQuests));
    }
}
