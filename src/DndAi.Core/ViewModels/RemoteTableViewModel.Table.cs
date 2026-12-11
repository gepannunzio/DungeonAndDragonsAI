using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Characters;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

public enum RemoteChannelKind
{
    /// <summary>The whole table.</summary>
    Table,

    /// <summary>This player's private channel with the DM.</summary>
    Dm,

    /// <summary>Whispers with another player's character; the DM reads them too.</summary>
    Whisper,
}

/// <summary>A conversation in the joined player's app at a table a person runs, as the DM has them.</summary>
public sealed partial class RemoteChannelViewModel(RemoteChannelKind kind, string name, string? with = null) : ObservableObject
{
    public RemoteChannelKind Kind { get; } = kind;

    public string Name { get; } = name;

    /// <summary>The other character of a whisper.</summary>
    public string? With { get; } = with;

    /// <summary>Lines that came in while the player looked at another channel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    private int _unread;

    public bool HasUnread => Unread > 0;

    public bool Shows(LobbyEntry entry) => Kind switch
    {
        RemoteChannelKind.Whisper => entry.WhisperTo is not null && (Same(entry.WhisperTo, With) || Same(entry.WhisperFrom, With)),
        RemoteChannelKind.Dm => entry.WhisperTo is null && entry.Channel is not null,
        _ => entry.WhisperTo is null && entry.Channel is null,
    };

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Name;
}

public sealed partial class RemoteTableViewModel
{
    /// <summary>Where a joined player's app keeps the pictures the DM shared.</summary>
    public static string DefaultImageFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "mesas-imagenes");

    private readonly string _imageFolder;
    private readonly RemoteChannelViewModel _tableChannel;
    private readonly RemoteChannelViewModel _dmChannel;

    /// <summary>Every line this player can read, as the host sent it and as the chat shows it.</summary>
    private readonly List<(LobbyEntry Line, ChatEntry Entry)> _lines = [];

    private readonly HashSet<string> _fetching = [];
    private IReadOnlyList<Handout>? _handouts;

    // --- Channels -----------------------------------------------------------------------------------------------------------

    /// <summary>The table, the private channel with the DM, and a whisper channel per other player, at a table a person runs.</summary>
    public ObservableCollection<RemoteChannelViewModel> Channels { get; } = [];

    public bool HasChannels => IsHumanDm && Channels.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputPrompt), nameof(DiceHint), nameof(ToDm))]
    private RemoteChannelViewModel _selectedChannel;

    partial void OnSelectedChannelChanged(RemoteChannelViewModel value)
    {
        if (value is null)
        {
            SelectedChannel = _tableChannel;
            return;
        }
        ShowChannel();
        // Still writing, now somewhere else.
        SignalTyping();
        OnPropertyChanged(nameof(TypingLine));
    }

    private void ShowChannel()
    {
        Entries.Clear();
        SelectedChannel.Unread = 0;
        foreach (var (line, entry) in _lines.Where(l => SelectedChannel.Shows(l.Line)))
            Entries.Add(entry);
        Transcript.ShowLatest();
    }

    private void UpdateChannels(LobbyView view)
    {
        if (!view.HumanDm)
            return;
        if (view.Seat is not null && !Channels.Contains(_dmChannel))
            Channels.Insert(1, _dmChannel);
        // The players at the table now, and anyone this player whispered with before.
        var partners = (view.WhisperTargets ?? [])
            .Concat(view.Entries.Where(e => e.WhisperTo is not null).Select(e => Same(e.WhisperFrom, view.Seat) ? e.WhisperTo! : e.WhisperFrom ?? ""))
            .Where(n => n.Length > 0 && !Same(n, view.Seat))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var partner in partners)
        {
            if (!Channels.Any(c => c.Kind == RemoteChannelKind.Whisper && Same(c.With, partner)))
                Channels.Add(new RemoteChannelViewModel(RemoteChannelKind.Whisper, $"🤫 {partner}", partner));
        }
        OnPropertyChanged(nameof(HasChannels));
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void UpdateEntries(IReadOnlyList<LobbyEntry> entries, bool speak)
    {
        // Usually lines are only added; when the host's view moved on (older lines dropped), start over.
        var grows = entries.Count >= _lines.Count && _lines.Select((l, i) => l.Line == entries[i]).All(same => same);
        if (!grows)
        {
            _lines.Clear();
            speak = false;
        }
        // Lines that arrive while playing fade in; the first view and a fresh start just show.
        var added = entries.Skip(_lines.Count).Select(e => (e, ToEntry(e) with { Appear = speak })).ToList();
        _lines.AddRange(added);
        // The characters who speak, in the order they first do, so each keeps a voice of their own.
        foreach (var (_, entry) in added.Where(a => a.Item2.Author == ChatAuthor.DungeonMaster))
            Cast.Learn(entry.Text);
        if (!grows)
        {
            ShowChannel();
            return;
        }
        // Something new at the table while this player looks elsewhere: the app blinks in the taskbar.
        if (speak && added.Count > 0)
            Audio.Attention.Request(added.Any(a => a.Item2.Author == ChatAuthor.DungeonMaster) ? Audio.AttentionReason.DmReplied : Audio.AttentionReason.Message);
        foreach (var (line, entry) in added)
        {
            foreach (var channel in Channels.Where(c => c.Shows(line)))
            {
                if (channel == SelectedChannel)
                    Entries.Add(entry);
                else
                    channel.Unread++;
            }
            if (!IsHumanDm && !Channels.Any(c => c.Shows(line)))
                Entries.Add(entry);
            if (speak && entry.Author == ChatAuthor.DungeonMaster)
                _ = Narrator.ReadNewAsync(entry.Text, entry);
        }
    }

    private ChatEntry ToEntry(LobbyEntry e) => new(e.Author switch
    {
        "dm" => ChatAuthor.DungeonMaster,
        "player" => ChatAuthor.Player,
        _ => ChatAuthor.System,
    }, e.Text)
    {
        Speaker = e.Speaker,
        Tag = e.WhisperTo is not null ? $"susurro a {e.WhisperTo}" : e.Channel is null ? null : "privado",
        Image = e.Image is { } key ? Picture(key, e.Text) : null,
        Rules = e.Rules ?? [],
    };

    // --- Pictures -----------------------------------------------------------------------------------------------------------

    private ChatImageViewModel Picture(string key, string caption)
    {
        var image = ChatImageViewModel.ForFile(Path.Combine(_imageFolder, Path.GetFileName(key)), caption);
        if (!image.HasImage)
        {
            image.Status = "Trayendo la imagen del DM…";
            _ = FetchAsync(key);
        }
        return image;
    }

    /// <summary>Brings a picture from the DM's PC once, then shows it wherever it goes (lines and handouts).</summary>
    private async Task FetchAsync(string key)
    {
        if (!_fetching.Add(key))
            return;
        try
        {
            var bytes = await _lobby.ImageAsync(_token, key, _stop.Token);
            if (bytes is null)
                return;
            Directory.CreateDirectory(_imageFolder);
            await File.WriteAllBytesAsync(Path.Combine(_imageFolder, Path.GetFileName(key)), bytes, _stop.Token);
            foreach (var (line, entry) in _lines.Where(l => l.Line.Image == key))
            {
                entry.Image?.Refresh();
                if (entry.Image is not null)
                    entry.Image.Status = null;
            }
            SetHandouts(_handouts);
            Board.RefreshPictures();
            if (Region.Map.Picture == key)
                Region.Refresh();
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
        }
        finally
        {
            _fetching.Remove(key);
        }
    }

    /// <summary>The party's region map, as the host shows it (only the places this player's party knows).</summary>
    public RegionMapViewModel Region { get; } = new();

    /// <summary>A picture of the board (the map's, or the region's) on this PC; one not here yet is brought, and the screen looks again then.</summary>
    private string? BoardPicture(string key)
    {
        var path = Path.Combine(_imageFolder, Path.GetFileName(key));
        if (File.Exists(path))
            return path;
        _ = FetchAsync(key);
        return null;
    }

    /// <summary>The portrait each token wears on the host's board, by token id: its file there and its version.</summary>
    private readonly Dictionary<string, (string File, long? Version)> _tokenPortraits = [];

    /// <summary>A token's portrait on this PC, each version its own file; one not here yet is brought, and the board looks again.</summary>
    private string? TokenPortrait(Combat.BoardToken token)
    {
        if (!_tokenPortraits.TryGetValue(token.Id, out var portrait))
            return null;
        var local = Path.Combine(_imageFolder, $"{Path.GetFileNameWithoutExtension(portrait.File)}-{portrait.Version ?? 0}{Path.GetExtension(portrait.File)}");
        if (File.Exists(local))
            return local;
        _ = FetchTokenPortraitAsync(portrait.File, local);
        return null;
    }

    private async Task FetchTokenPortraitAsync(string key, string local)
    {
        if (!_fetching.Add(local))
            return;
        try
        {
            var bytes = await _lobby.ImageAsync(_token, key, _stop.Token);
            if (bytes is null)
                return;
            Directory.CreateDirectory(_imageFolder);
            await File.WriteAllBytesAsync(local, bytes, _stop.Token);
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return;
        }
        finally
        {
            _fetching.Remove(local);
        }
        Board.RefreshPictures();
    }

    /// <summary>The handouts on this player's sheet, with their pictures once they are on this PC.</summary>
    private IReadOnlyList<Handout> SetHandouts(IReadOnlyList<Handout>? handouts)
    {
        _handouts = handouts;
        var shown = (handouts ?? []).Select(h =>
        {
            if (h.Image is not { } key)
                return h;
            var path = Path.Combine(_imageFolder, Path.GetFileName(key));
            if (File.Exists(path))
                return h with { ImagePath = path };
            _ = FetchAsync(key);
            return h;
        }).ToList();
        Sheet?.SetHandouts(handouts is null ? null : shown);
        // A letter waiting over the chat gets its picture too.
        Letters.Refresh(shown);
        return shown;
    }

    /// <summary>Something written the DM just gave this player's character, sealed over the chat until it is read.</summary>
    public LetterTrayViewModel Letters { get; } = new();

    private GalleryViewModel? _gallery;

    /// <summary>The pictures this player was shown, in order (the ones that already reached this PC), then their portrait.</summary>
    public GalleryViewModel Gallery => _gallery ??= new GalleryViewModel(() =>
        _lines.Select(l => l.Entry.Image).Concat(Entries.Select(e => e.Image)).Concat([Sheet?.Portrait]).OfType<ChatImageViewModel>()
            .Where(i => i.ImagePath is not null)
            .Select(i => new GalleryPicture(i.ImagePath!, i.Caption, i.IsPortrait))
            .Concat((Sheet?.Handouts ?? []).Where(h => h.ImagePath is not null).Select(h => new GalleryPicture(h.ImagePath!, h.Title, false))));

    // --- Pictures this player brings -----------------------------------------------------------------------------------------

    /// <summary>The name the host gave the picture to go with the next line.</summary>
    private string? _attachedKey;

    /// <summary>A picture from this PC, already on the host, to go with the next message (at a table a person runs).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAttachedImage))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private ChatImageViewModel? _attachedImage;

    public bool HasAttachedImage => AttachedImage is not null;

    /// <summary>Pictures go in lines at a table a person runs, not in whispers.</summary>
    public bool CanAttachImage => IsHumanDm && !IsEnded;

    [ObservableProperty]
    private bool _isUploading;

    [RelayCommand]
    private void DropImage()
    {
        AttachedImage = null;
        _attachedKey = null;
    }

    /// <summary>Takes a picture from this PC (its path) to the host, to go with the next message.</summary>
    [RelayCommand]
    private async Task AttachFileAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !CanAttachImage || IsUploading)
            return;
        IsUploading = true;
        Notice = "Subiendo la imagen…";
        try
        {
            var bytes = Images.ImageFiles.Read(path);
            var key = await _lobby.UploadAsync(_token, "chat", bytes, _stop.Token);
            if (key is null || !Images.ImageFiles.FileName().IsMatch(key))
                throw new LobbyException("El anfitrión no guardó la imagen. Actualicen los dos a la misma versión.");
            // This player's own copy, so the line shows it without bringing it back.
            Directory.CreateDirectory(_imageFolder);
            await File.WriteAllBytesAsync(Path.Combine(_imageFolder, key), bytes, _stop.Token);
            _attachedKey = key;
            AttachedImage = ChatImageViewModel.ForFile(Path.Combine(_imageFolder, key), Path.GetFileNameWithoutExtension(path));
            Notice = null;
        }
        catch (Images.ImageImportException ex)
        {
            Notice = ex.Message;
        }
        catch (LobbyException ex)
        {
            Notice = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = $"No pude guardar la imagen: {ex.Message}";
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsUploading = false;
        }
    }

    /// <summary>This player brings a picture of their own as their character's portrait; the host keeps it and sends it back.</summary>
    private void HookOwnPortrait(CharacterSheetViewModel sheet)
    {
        sheet.OwnPortraitChooser = async path =>
        {
            if (IsEnded)
                return "Ya no estás en la mesa.";
            try
            {
                await _lobby.UploadAsync(_token, "portrait", Images.ImageFiles.Read(path), _stop.Token);
                return "Retrato enviado: en un momento aparece.";
            }
            catch (LobbyException ex)
            {
                return ex.Message;
            }
        };
        ShowPortrait(_portraitKey, _portraitVersion);
    }

    private string? _portraitKey;
    private long? _portraitVersion;

    /// <summary>The portrait the host has for this player's character, brought to this PC once per version.</summary>
    private void ShowPortrait(string? key, long? version)
    {
        _portraitKey = key;
        _portraitVersion = version;
        if (Sheet is not { } sheet || key is null || !Images.ImageFiles.FileName().IsMatch(key))
            return;
        // Each version of the portrait is its own file here, so a new one is fetched and not the old one shown.
        var local = Path.Combine(_imageFolder, $"{Path.GetFileNameWithoutExtension(key)}-{version ?? 0}{Path.GetExtension(key)}");
        if (File.Exists(local))
        {
            if (sheet.Portrait?.Path != local)
            {
                sheet.Portrait = ChatImageViewModel.OwnPortrait(local, sheet.Name);
                sheet.PortraitStatus = null;
            }
            return;
        }
        _ = FetchPortraitAsync(key, local, version);
    }

    private async Task FetchPortraitAsync(string key, string local, long? version)
    {
        if (!_fetching.Add(local))
            return;
        try
        {
            var bytes = await _lobby.ImageAsync(_token, key, _stop.Token);
            if (bytes is null)
                return;
            Directory.CreateDirectory(_imageFolder);
            await File.WriteAllBytesAsync(local, bytes, _stop.Token);
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return;
        }
        finally
        {
            _fetching.Remove(local);
        }
        if (_portraitKey == key && _portraitVersion == version)
            ShowPortrait(key, version);
    }

    // --- The board ----------------------------------------------------------------------------------------------------------

    /// <summary>The board, big, over the chat, as the DM has it, with the list of tokens under it.</summary>
    [ObservableProperty]
    private bool _isBoardOpen;

    [RelayCommand]
    private void ToggleBoard() => IsBoardOpen = HasBoard && !IsBoardOpen;

    public bool HasBoard => BoardRows.Count > 0 || _boardKey is not null;

    /// <summary>The bar above the chat while the board the DM showed is shrunk: «Abrir tablero» opens it big again.</summary>
    public bool ShowsBoardBar => IsHumanDm && HasBoard && !IsBoardOpen;

    public string BoardBarText => Board.Header is { Length: > 0 } header ? $"🗺 El DM muestra el tablero · {header}" : "🗺 El DM muestra el tablero";

    /// <summary>The tokens in initiative order: the party's hit points, and what anyone has on (the creatures' hit points are the DM's).</summary>
    public ObservableCollection<BoardTokenRow> BoardRows { get; } = [];

    private void UpdateBoardRows(LobbyBoard? board)
    {
        var had = HasBoardRows;
        BoardRows.Clear();
        if (board?.ToState() is { } state)
        {
            foreach (var token in state.InitiativeOrder)
                BoardRows.Add(DmBoardViewModel.Row(token, state, hideHitPoints: token.Side != Combat.TokenSide.Party));
        }
        else
            IsBoardOpen = false;
        // The DM just showed the board: it opens big, unless the player is reading Claude's answer; «Minimizar» shrinks it.
        if (!had && HasBoardRows && IsHumanDm && !IsClaudeOpen)
            IsBoardOpen = true;
        OnPropertyChanged(nameof(HasBoard));
        OnPropertyChanged(nameof(ShowsBoardBar));
        OnPropertyChanged(nameof(BoardBarText));
    }

    private bool HasBoardRows => BoardRows.Count > 0;

    // --- Claude, like the DM's -------------------------------------------------------------------------------------------------

    /// <summary>Claude's help over the chat: only this player reads the answer until they use it.</summary>
    [ObservableProperty]
    private bool _isClaudeOpen;

    [RelayCommand]
    private void ToggleClaude() => IsClaudeOpen = !IsClaudeOpen;

    partial void OnIsClaudeOpenChanged(bool value)
    {
        if (value)
            IsBoardOpen = false;
    }

    partial void OnIsBoardOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowsBoardBar));
        if (value)
            IsClaudeOpen = false;
    }

    /// <summary>The answer goes in this player's message box, to change it and send it where they want.</summary>
    [RelayCommand]
    private void UsePlayerAnswer()
    {
        if (!HasPlayerAnswer)
            return;
        Input = string.IsNullOrWhiteSpace(Input) ? PlayerAnswer! : Input.TrimEnd() + "\n\n" + PlayerAnswer;
        IsClaudeOpen = false;
    }
}
