using System.Collections.ObjectModel;
using System.Collections.Specialized;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The end of a long transcript, which is what the screen draws: a campaign with hundreds of replies opens at once, and the
/// player brings older messages in, a page at a time, with «Ver anteriores» (or a search does it for them). New messages at the
/// end show as they come. The full list stays where it was; this is only what is on screen.
/// </summary>
public sealed partial class TranscriptWindow : ObservableObject
{
    /// <summary>How many messages open on screen, and how many more each «Ver anteriores» brings.</summary>
    public const int PageSize = 60;

    private readonly ObservableCollection<ChatEntry> _all;
    private readonly int _page;
    private bool _rebuilding;

    public TranscriptWindow(ObservableCollection<ChatEntry> all, int pageSize = PageSize)
    {
        _all = all;
        _page = Math.Max(1, pageSize);
        Reset(_page);
        all.CollectionChanged += OnChanged;
    }

    /// <summary>The messages on screen: the last ones of the transcript.</summary>
    public ObservableCollection<ChatEntry> Items { get; } = [];

    /// <summary>How many older messages are not on screen.</summary>
    public int Hidden => _all.Count - Items.Count;

    public bool HasHidden => Hidden > 0;

    public string MoreText => Hidden == 1 ? "Ver el mensaje anterior" : $"Ver {Math.Min(_page, Hidden)} mensajes anteriores (quedan {Hidden})";

    /// <summary>Brings the previous page of messages in, above the ones on screen.</summary>
    [RelayCommand]
    private void ShowMore() => ShowFrom(Math.Max(0, Hidden - _page));

    /// <summary>Makes sure a message is on screen, bringing in every message from it on.</summary>
    public void Reveal(ChatEntry entry)
    {
        var index = IndexOf(entry);
        if (index >= 0 && index < Hidden)
            ShowFrom(index);
    }

    private int IndexOf(ChatEntry entry)
    {
        for (var i = 0; i < _all.Count; i++)
        {
            if (ReferenceEquals(_all[i], entry))
                return i;
        }
        return -1;
    }

    /// <summary>Shows every message from <paramref name="first"/> on.</summary>
    private void ShowFrom(int first)
    {
        var hidden = Hidden;
        if (first >= hidden)
            return;
        // Older messages go in on top, nearest first, so the ones on screen keep their place.
        for (var i = hidden - 1; i >= first; i--)
            Items.Insert(0, _all[i]);
        Notify();
    }

    /// <summary>
    /// The transcript was emptied and filled again (another channel): the last page of it goes on screen. Until this is called
    /// after a clear, what is added is not shown, so a long channel does not go on screen whole.
    /// </summary>
    public void ShowLatest()
    {
        _rebuilding = false;
        Reset(_page);
    }

    private void OnChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            _rebuilding = true;
            Items.Clear();
            Notify();
            return;
        }
        if (_rebuilding)
            return;
        // Messages are almost always added at the end; anything else starts over with what was on screen.
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is { } added && e.NewStartingIndex == _all.Count - added.Count)
        {
            foreach (ChatEntry entry in added)
                Items.Add(entry);
            Notify();
            return;
        }
        Reset(Math.Max(_page, Items.Count));
    }

    private void Reset(int count)
    {
        Items.Clear();
        foreach (var entry in _all.Skip(Math.Max(0, _all.Count - count)))
            Items.Add(entry);
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(Hidden));
        OnPropertyChanged(nameof(HasHidden));
        OnPropertyChanged(nameof(MoreText));
    }
}
