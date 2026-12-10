using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DndAi.Core.ViewModels;

/// <summary>
/// Searching the transcript (Ctrl+F): finds the messages that hold some words, without minding capitals or accents, starts at
/// the newest one and steps back and forth between them. The words are marked in the messages on screen, and a message out of
/// the screen's window of the transcript is brought in.
/// </summary>
public sealed partial class ChatSearchViewModel : ObservableObject
{
    /// <summary>Searches start with this many letters, so one letter does not mark the whole transcript.</summary>
    public const int MinLength = 2;

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly ObservableCollection<ChatEntry> _all;
    private readonly TranscriptWindow _window;
    private List<ChatEntry> _hits = [];

    public ChatSearchViewModel(ObservableCollection<ChatEntry> all, TranscriptWindow window)
    {
        _all = all;
        _window = window;
        all.CollectionChanged += OnTranscriptChanged;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Term), nameof(ResultText))]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Term))]
    private string _query = "";

    /// <summary>The words marked in the messages: null while the search is closed or too short.</summary>
    public string? Term => IsOpen && Query.Trim() is { Length: >= MinLength } term ? term : null;

    /// <summary>The message of the current result, which the screen scrolls to.</summary>
    [ObservableProperty]
    private ChatEntry? _focused;

    /// <summary>Which result is shown, counted from 1 (the oldest); 0 when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultText))]
    private int _position;

    public int HitCount => _hits.Count;

    /// <summary>"3 de 12", or why nothing is shown.</summary>
    public string ResultText => !IsOpen || Query.Trim().Length == 0 ? ""
        : Term is null ? $"Escribí al menos {MinLength} letras"
        : _hits.Count == 0 ? "Sin resultados"
        : $"{Position} de {_hits.Count}";

    partial void OnQueryChanged(string value) => Find(keep: null);

    [RelayCommand]
    private void Open()
    {
        if (IsOpen)
        {
            // Ctrl+F again puts the cursor back in the box, where the search was.
            OnPropertyChanged(nameof(IsOpen));
            return;
        }
        IsOpen = true;
        Find(keep: null);
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        Query = "";
        _hits = [];
        Focused = null;
        Position = 0;
        OnPropertyChanged(nameof(HitCount));
    }

    /// <summary>The next result, newer; after the newest it goes back to the oldest.</summary>
    [RelayCommand]
    private void Next() => Move(+1);

    /// <summary>The previous result, older; before the oldest it goes to the newest.</summary>
    [RelayCommand]
    private void Previous() => Move(-1);

    private void Move(int step)
    {
        if (_hits.Count == 0)
            return;
        var next = ((Position - 1 + step) % _hits.Count + _hits.Count) % _hits.Count;
        Show(next);
    }

    private void Find(ChatEntry? keep)
    {
        _hits = Term is { } term ? _all.Where(e => e.HasText && Matches(e.Text, term)).ToList() : [];
        OnPropertyChanged(nameof(HitCount));
        if (_hits.Count == 0)
        {
            Focused = null;
            Position = 0;
            OnPropertyChanged(nameof(ResultText));
            return;
        }
        var kept = keep is null ? -1 : _hits.FindIndex(h => ReferenceEquals(h, keep));
        Show(kept >= 0 ? kept : _hits.Count - 1);
    }

    private void Show(int index)
    {
        var hit = _hits[index];
        _window.Reveal(hit);
        Position = index + 1;
        Focused = hit;
        OnPropertyChanged(nameof(ResultText));
    }

    /// <summary>New messages while searching count too, and the result shown stays.</summary>
    private void OnTranscriptChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Term is not { } term)
            return;
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            // Another channel: the search starts over in it.
            Find(keep: null);
            return;
        }
        var focused = Focused;
        _hits = _all.Where(h => h.HasText && Matches(h.Text, term)).ToList();
        OnPropertyChanged(nameof(HitCount));
        var kept = focused is null ? -1 : _hits.FindIndex(h => ReferenceEquals(h, focused));
        if (kept >= 0)
            Position = kept + 1;
        else if (_hits.Count > 0)
            Show(_hits.Count - 1);
        OnPropertyChanged(nameof(ResultText));
    }

    public static bool Matches(string text, string term) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, term, Loose) >= 0;

    /// <summary>Where the words are in a text (start and length), without minding capitals or accents, for marking them.</summary>
    public static IReadOnlyList<(int Start, int Length)> FindAll(string text, string? term)
    {
        var found = new List<(int, int)>();
        if (string.IsNullOrWhiteSpace(term) || text.Length == 0)
            return found;
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var from = 0;
        while (from < text.Length)
        {
            var index = compare.IndexOf(text.AsSpan(from), term.AsSpan(), Loose, out var length);
            if (index < 0 || length == 0)
                break;
            found.Add((from + index, length));
            from += index + length;
        }
        return found;
    }
}
