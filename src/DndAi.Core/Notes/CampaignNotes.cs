using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DndAi.Core.Notes;

/// <summary>One of the player's notes: a title and its text.</summary>
public sealed record NoteEntry(string Title, string Text, DateTimeOffset Updated);

/// <summary>
/// The player's own notes about a campaign, written on the back of the sheet. They stay on this PC, one file per table with
/// every note in it: nobody else sees them and the DM never gets them.
/// </summary>
public sealed class NotesStore(string folder)
{
    public const int MaxLength = 20_000;

    public const int MaxTitle = 80;

    public const int MaxNotes = 200;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "notas");

    /// <summary>The host's notes for one of their campaigns.</summary>
    public static string CampaignKey(Guid campaignId) => "campania-" + campaignId.ToString("N");

    /// <summary>A joined player's notes for someone else's table: the campaign's title and the character they play.</summary>
    public static string TableKey(string title, string? seat) =>
        "mesa-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title.Trim().ToLowerInvariant()}|{seat?.Trim().ToLowerInvariant()}")))[..24].ToLowerInvariant();

    /// <summary>The single text of the notes as they were kept before there could be several (<c>&lt;key&gt;.txt</c>).</summary>
    public string Load(string key)
    {
        try
        {
            var path = PathFor(key);
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Writes a single text the old way, through a temporary file.</summary>
    public void Save(string key, string text)
    {
        Directory.CreateDirectory(folder);
        WriteThrough(PathFor(key), text.Length > MaxLength ? text[..MaxLength] : text);
    }

    /// <summary>
    /// Every note of the table, in the player's order. Notes kept before there could be several come back as one note,
    /// «Notas»; the old file stays as it was.
    /// </summary>
    public IReadOnlyList<NoteEntry> LoadAll(string key)
    {
        try
        {
            var path = ListPathFor(key);
            if (File.Exists(path))
                return Clean(JsonSerializer.Deserialize<List<NoteEntry>>(File.ReadAllText(path), Json) ?? []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A damaged list falls back to the old single text, if there is one.
        }
        var old = Load(key);
        return old.Trim().Length == 0 ? [] : [new NoteEntry("Notas", old, DateTimeOffset.UtcNow)];
    }

    /// <summary>Writes every note through a temporary file, so a crash mid-write never loses them.</summary>
    public void SaveAll(string key, IEnumerable<NoteEntry> notes)
    {
        Directory.CreateDirectory(folder);
        WriteThrough(ListPathFor(key), JsonSerializer.Serialize(Clean(notes), Json));
    }

    private static List<NoteEntry> Clean(IEnumerable<NoteEntry> notes) => notes
        .Where(n => n is not null)
        .Take(MaxNotes)
        .Select(n => new NoteEntry(Cut(n.Title ?? "", MaxTitle), Cut(n.Text ?? "", MaxLength), n.Updated))
        .ToList();

    private static string Cut(string text, int max) => text.Length > max ? text[..max] : text;

    private static void WriteThrough(string path, string text)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }

    private string PathFor(string key) => Path.Combine(folder, key + ".txt");

    private string ListPathFor(string key) => Path.Combine(folder, key + ".notas.json");
}

/// <summary>One note in the list: its title (or its first line) and its text.</summary>
public sealed partial class NoteViewModel : ObservableObject
{
    private readonly Action _changed;

    public NoteViewModel(NoteEntry entry, Action changed)
    {
        _title = entry.Title;
        _text = entry.Text;
        Updated = entry.Updated;
        _changed = changed;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    private string _title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label), nameof(Preview))]
    private string _text;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdatedText))]
    private DateTimeOffset _updated;

    /// <summary>The name in the list: the title, or the text's first line, or «Sin título».</summary>
    public string Label => Title.Trim() is { Length: > 0 } title ? title
        : FirstLine(Text) is { Length: > 0 } line ? (line.Length > 40 ? line[..40] + "…" : line)
        : "Sin título";

    /// <summary>A bit of the text under the title in the list.</summary>
    public string Preview
    {
        get
        {
            var text = string.Join(" ", Text.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            return text.Length > 70 ? text[..70] + "…" : text;
        }
    }

    public string UpdatedText => Updated.ToLocalTime().ToString("d/M HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    internal NoteEntry ToEntry() => new(Title.Trim(), Text, Updated);

    internal bool Matches(string search) =>
        search.Length == 0 || Title.Contains(search, StringComparison.CurrentCultureIgnoreCase) || Text.Contains(search, StringComparison.CurrentCultureIgnoreCase);

    partial void OnTitleChanged(string value) => Touch();

    partial void OnTextChanged(string value) => Touch();

    private void Touch()
    {
        Updated = DateTimeOffset.UtcNow;
        _changed();
    }

    private static string FirstLine(string text) =>
        text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
}

/// <summary>
/// The notes on the back of the sheet: a list the player adds to, searches and reads one at a time. Loaded once, saved a moment
/// after the player stops writing and on leaving.
/// </summary>
public sealed partial class NotesViewModel : ObservableObject
{
    public static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly NotesStore? _store;
    private readonly string _key;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private CancellationTokenSource? _pending;
    private bool _loading;

    /// <param name="store">Where the notes live; none keeps them only while the screen is open.</param>
    public NotesViewModel(NotesStore? store, string key, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _store = store;
        _key = key;
        _delay = delay ?? Task.Delay;
        _loading = true;
        foreach (var entry in store?.LoadAll(key) ?? [])
            Items.Add(new NoteViewModel(entry, Changed));
        _loading = false;
        Refilter();
        SelectedNote = Shown.FirstOrDefault();
    }

    /// <summary>Every note, in the player's order (the newest first).</summary>
    public ObservableCollection<NoteViewModel> Items { get; } = [];

    /// <summary>The notes the search finds, for the list.</summary>
    public ObservableCollection<NoteViewModel> Shown { get; } = [];

    /// <summary>The note open on the page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Title), nameof(HasSelection), nameof(ListSelection))]
    [NotifyCanExecuteChangedFor(nameof(DeleteNoteCommand))]
    private NoteViewModel? _selectedNote;

    /// <summary>
    /// The list's selection: the open note when the search shows it. The list clears it while it is rebuilt, so a null from it
    /// never closes the open note.
    /// </summary>
    public NoteViewModel? ListSelection
    {
        get => SelectedNote is { } note && Shown.Contains(note) ? note : null;
        set
        {
            if (value is not null)
                SelectedNote = value;
        }
    }

    public bool HasSelection => SelectedNote is not null;

    public bool HasNotes => Items.Count > 0;

    public string CountText => Items.Count switch
    {
        0 => "Todavía no escribiste ninguna nota.",
        1 => "1 nota",
        var n => $"{n} notas",
    };

    /// <summary>Finds notes by a word in their title or text.</summary>
    [ObservableProperty]
    private string _search = "";

    partial void OnSearchChanged(string value) => Refilter();

    /// <summary>The open note's text. Writing with no note open starts one.</summary>
    public string Text
    {
        get => SelectedNote?.Text ?? "";
        set
        {
            if (SelectedNote is null)
            {
                if (value.Length == 0)
                    return;
                AddNote();
            }
            if (SelectedNote!.Text == value)
                return;
            SelectedNote.Text = value;
            OnPropertyChanged();
        }
    }

    /// <summary>The open note's title.</summary>
    public string Title
    {
        get => SelectedNote?.Title ?? "";
        set
        {
            if (SelectedNote is null || SelectedNote.Title == value)
                return;
            SelectedNote.Title = value.Length > NotesStore.MaxTitle ? value[..NotesStore.MaxTitle] : value;
            OnPropertyChanged();
        }
    }

    /// <summary>Why the notes could not be saved, if they could not.</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>The note deleted last, until another one is, to bring it back.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUndoDelete), nameof(UndoText))]
    private NoteViewModel? _lastDeleted;

    public bool CanUndoDelete => LastDeleted is not null;

    public string UndoText => LastDeleted is { } note ? $"↶ Recuperar «{note.Label}»" : "";

    /// <summary>The save started last, so tests can wait for it.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>A new, empty note at the top of the list, open to write.</summary>
    [RelayCommand]
    private void AddNote()
    {
        if (Items.Count >= NotesStore.MaxNotes)
        {
            Error = $"Llegaste a {NotesStore.MaxNotes} notas: borrá alguna para escribir otra.";
            return;
        }
        var note = new NoteViewModel(new NoteEntry($"Nota {Items.Count + 1}", "", DateTimeOffset.UtcNow), Changed);
        Items.Insert(0, note);
        Search = "";
        Refilter();
        SelectedNote = note;
        Changed();
    }

    private bool CanDelete() => SelectedNote is not null;

    /// <summary>Deletes the open note; it can be brought back until another one is deleted.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void DeleteNote()
    {
        if (SelectedNote is not { } note)
            return;
        var index = Shown.IndexOf(note);
        Items.Remove(note);
        LastDeleted = note;
        Refilter();
        SelectedNote = Shown.Count == 0 ? null : Shown[Math.Clamp(index, 0, Shown.Count - 1)];
        Changed();
    }

    [RelayCommand]
    private void UndoDelete()
    {
        if (LastDeleted is not { } note)
            return;
        Items.Insert(0, note);
        LastDeleted = null;
        Search = "";
        Refilter();
        SelectedNote = note;
        Changed();
    }

    private void Refilter()
    {
        var search = Search.Trim();
        var keep = SelectedNote;
        Shown.Clear();
        foreach (var note in Items.Where(n => n.Matches(search)))
            Shown.Add(note);
        // The open note stays open while the player searches, even if it is not in the results.
        SelectedNote = keep is not null && Items.Contains(keep) ? keep : null;
        OnPropertyChanged(nameof(ListSelection));
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>Something changed: the list is saved a moment later.</summary>
    private void Changed()
    {
        if (_loading)
            return;
        OnPropertyChanged(nameof(CountText));
        if (SelectedNote is not null)
        {
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(Title));
        }
        _pending?.Cancel();
        if (_store is null)
            return;
        var pending = new CancellationTokenSource();
        _pending = pending;
        var snapshot = Items.Select(n => n.ToEntry()).ToList();
        Saving = SaveLaterAsync(snapshot, pending.Token);
    }

    private async Task SaveLaterAsync(IReadOnlyList<NoteEntry> notes, CancellationToken cancellationToken)
    {
        try
        {
            await _delay(SaveDelay, cancellationToken);
            Save(notes);
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Saves now, for when the screen closes.</summary>
    public void Flush()
    {
        if (_pending is { IsCancellationRequested: false } pending)
        {
            pending.Cancel();
            Save(Items.Select(n => n.ToEntry()).ToList());
        }
    }

    private void Save(IReadOnlyList<NoteEntry> notes)
    {
        try
        {
            _store?.SaveAll(_key, notes);
            Error = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = $"No pude guardar las notas: {ex.Message}";
        }
    }
}
