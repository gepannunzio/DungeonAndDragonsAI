using System.Security.Cryptography;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DndAi.Core.Notes;

/// <summary>
/// The player's own notes about a campaign, written on the back of the sheet. They stay on this PC, one text file per
/// table: nobody else sees them and the DM never gets them.
/// </summary>
public sealed class NotesStore(string folder)
{
    public const int MaxLength = 20_000;

    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "notas");

    /// <summary>The host's notes for one of their campaigns.</summary>
    public static string CampaignKey(Guid campaignId) => "campania-" + campaignId.ToString("N");

    /// <summary>A joined player's notes for someone else's table: the campaign's title and the character they play.</summary>
    public static string TableKey(string title, string? seat) =>
        "mesa-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{title.Trim().ToLowerInvariant()}|{seat?.Trim().ToLowerInvariant()}")))[..24].ToLowerInvariant();

    public string Load(string key)
    {
        try
        {
            var path = PathFor(key);
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }
        catch (IOException)
        {
            return "";
        }
        catch (UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Writes through a temporary file, so a crash mid-write never leaves half the notes.</summary>
    public void Save(string key, string text)
    {
        Directory.CreateDirectory(folder);
        var path = PathFor(key);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text.Length > MaxLength ? text[..MaxLength] : text);
        File.Move(temp, path, overwrite: true);
    }

    private string PathFor(string key) => Path.Combine(folder, key + ".txt");
}

/// <summary>The notes on the back of the sheet: loaded once, saved a moment after the player stops writing.</summary>
public sealed partial class NotesViewModel : ObservableObject
{
    public static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(1);

    private readonly NotesStore? _store;
    private readonly string _key;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private CancellationTokenSource? _pending;

    /// <param name="store">Where the notes live; none keeps them only while the screen is open.</param>
    public NotesViewModel(NotesStore? store, string key, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _store = store;
        _key = key;
        _delay = delay ?? Task.Delay;
        _text = store?.Load(key) ?? "";
    }

    [ObservableProperty]
    private string _text;

    /// <summary>Why the notes could not be saved, if they could not.</summary>
    [ObservableProperty]
    private string? _error;

    /// <summary>The save started last, so tests can wait for it.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    partial void OnTextChanged(string value)
    {
        _pending?.Cancel();
        if (_store is null)
            return;
        var pending = new CancellationTokenSource();
        _pending = pending;
        Saving = SaveLaterAsync(value, pending.Token);
    }

    private async Task SaveLaterAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            await _delay(SaveDelay, cancellationToken);
            Save(text);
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
            Save(Text);
        }
    }

    private void Save(string text)
    {
        try
        {
            _store?.Save(_key, text);
            Error = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = $"No pude guardar las notas: {ex.Message}";
        }
    }
}
