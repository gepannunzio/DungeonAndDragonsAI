using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The DM's screen in the app of a player the host made DM: the same channels, rolls, requests, sheets, approvals, notebook
/// and Claude as the host's DM table, over the room server. The campaign stays on the host's PC, which does every command
/// (<see cref="LobbyDmCommand"/>) and rolls every die.
/// </summary>
public sealed partial class RemoteDmViewModel : ObservableObject, IDisposable
{
    private readonly Func<LobbyDmCommand, Task<LobbyDmResult>> _send;
    private readonly Func<byte[], Task<string?>> _upload;
    private readonly Func<string, string, ChatImageViewModel> _picture;
    private readonly string _imageFolder;
    private readonly NotebookStore _notebookMirror;
    private readonly Guid _notebookId = Guid.NewGuid();

    /// <summary>Every line the host sent, as a table message (to know its channel) and as the chat shows it.</summary>
    private readonly List<(LobbyEntry Line, TableMessage Message, ChatEntry Entry)> _lines = [];

    /// <param name="send">Sends a command to the host's app.</param>
    /// <param name="upload">Brings a picture from this PC to the host; returns its name there.</param>
    /// <param name="picture">A picture of the table by its name on the host, brought to this PC when needed.</param>
    /// <param name="notebookFolder">Where the notebook is kept on this PC while it is open; a temporary folder by default.</param>
    public RemoteDmViewModel(Func<LobbyDmCommand, Task<LobbyDmResult>> send, Func<byte[], Task<string?>> upload,
        Func<string, string, ChatImageViewModel> picture, string imageFolder, string title, Func<TimeSpan, Task>? trayDelay = null,
        SheetZoomViewModel? sheetZoom = null, string? notebookFolder = null)
    {
        _send = send;
        _upload = upload;
        _picture = picture;
        _imageFolder = imageFolder;
        SheetZoom = sheetZoom ?? new SheetZoomViewModel();
        Dice = new DiceTrayViewModel(new DiceRoller(), _ => { }, trayDelay, RollOnHostAsync);
        _notebookMirror = new NotebookStore(notebookFolder ?? Path.Combine(Path.GetTempPath(), "DndAi-cuaderno-dm"));
        Notebook = new NotebookViewModel(_notebookMirror,
            new Campaign { Id = _notebookId, SystemPrompt = "", Settings = new CampaignSettings { Name = title, Dm = DmKind.Human } });
        Notebook.Saved += (section, text) => _ = PushNotebookAsync(section, text);
        Channels.Add(new TableChannelViewModel(null, "Mesa"));
        Channels.Add(new TableChannelViewModel(null, "Susurros", whispers: true));
        _selectedChannel = Channels[0];
        _selectedAsk = RollAsk.All[0];
        _selectedTopic = AssistantTopics[0];
    }

    [ObservableProperty]
    private string? _status;

    /// <summary>Who plays whom at the table.</summary>
    [ObservableProperty]
    private string _players = "";

    // --- Channels -----------------------------------------------------------------------------------------------------------

    public ObservableCollection<TableChannelViewModel> Channels { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputPrompt), nameof(DiceHint))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private TableChannelViewModel _selectedChannel;

    partial void OnSelectedChannelChanged(TableChannelViewModel value)
    {
        if (value is null)
        {
            SelectedChannel = Channels[0];
            return;
        }
        ShowChannel();
    }

    public ObservableCollection<ChatEntry> Entries { get; } = [];

    private void ShowChannel()
    {
        Entries.Clear();
        SelectedChannel.Unread = 0;
        foreach (var (_, message, entry) in _lines.Where(l => SelectedChannel.Shows(l.Message)))
            Entries.Add(entry);
    }

    public string InputPrompt => SelectedChannel.IsWhispers ? "Los susurros son entre jugadores: para escribir, elegí otro canal"
        : SelectedChannel.IsPublic ? "A toda la mesa" : $"Solo a {SelectedChannel.Name}";

    /// <summary>Takes in what the host sent: channels, lines, sheets and requests.</summary>
    public void Apply(LobbyDmView view)
    {
        foreach (var name in view.Channels)
        {
            if (!Channels.Any(c => c.Seat is not null && string.Equals(c.Seat, name, StringComparison.OrdinalIgnoreCase)))
                Channels.Insert(Channels.Count - 1, new TableChannelViewModel(name, name));
        }
        UpdateLines(view.Entries);
        UpdateParty(view.Characters);
        Replace(SheetRequests, view.SheetRequests);
        Replace(LevelUps, view.LevelUps);
        OnPropertyChanged(nameof(HasSheetRequests));
        OnPropertyChanged(nameof(HasLevelUps));
        Players = view.Seated.Count == 0 ? "Todavía no hay jugadores con personaje." : "En la mesa: " + string.Join(" · ", view.Seated);
    }

    private void UpdateLines(IReadOnlyList<LobbyEntry> entries)
    {
        var grows = entries.Count >= _lines.Count && _lines.Select((l, i) => l.Line == entries[i]).All(same => same);
        if (!grows)
            _lines.Clear();
        var added = entries.Skip(_lines.Count).Select(e => (e, ToMessage(e), ToEntry(e))).ToList();
        _lines.AddRange(added);
        if (!grows)
        {
            ShowChannel();
            return;
        }
        foreach (var (_, message, entry) in added)
        {
            foreach (var channel in Channels.Where(c => c.Shows(message)))
            {
                if (channel == SelectedChannel)
                    Entries.Add(entry);
                else
                    channel.Unread++;
            }
        }
    }

    private static TableMessage ToMessage(LobbyEntry e) => new()
    {
        Speaker = e.Speaker ?? "", Text = e.Text, Channel = e.Channel, WhisperFrom = e.WhisperFrom, WhisperTo = e.WhisperTo,
        FromDm = e.Author == "dm", DmOnly = e.Hidden == true, Kind = e.Author == "system" ? TableMessageKind.Note : TableMessageKind.Say,
    };

    private ChatEntry ToEntry(LobbyEntry e) => new(e.Author switch
    {
        "dm" => ChatAuthor.DungeonMaster,
        "player" => ChatAuthor.Player,
        _ => ChatAuthor.System,
    }, e.Text)
    {
        Speaker = e.Speaker,
        Tag = e.Hidden == true ? "oculta" : e.WhisperTo is not null ? $"susurro a {e.WhisperTo}" : e.Channel is not null ? "privado" : null,
        Image = e.Image is { } key ? _picture(key, e.Text) : null,
    };

    private static void Replace<T>(ObservableCollection<T> list, IReadOnlyList<T> items)
    {
        if (list.SequenceEqual(items))
            return;
        list.Clear();
        foreach (var item in items)
            list.Add(item);
    }

    // --- Writing --------------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isSending;

    private string? _attachedKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAttachedImage))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private ChatImageViewModel? _attachedImage;

    public bool HasAttachedImage => AttachedImage is not null;

    [ObservableProperty]
    private bool _isUploading;

    [RelayCommand]
    private void DropImage()
    {
        AttachedImage = null;
        _attachedKey = null;
    }

    /// <summary>A picture from this PC (its path), taken to the host to go with the next message.</summary>
    [RelayCommand]
    private async Task AttachFileAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || IsUploading)
            return;
        IsUploading = true;
        Status = "Subiendo la imagen…";
        try
        {
            var bytes = Images.ImageFiles.Read(path);
            var key = await _upload(bytes);
            if (key is null || !Images.ImageFiles.FileName().IsMatch(key))
                throw new LobbyException("El anfitrión no guardó la imagen. Actualicen los dos a la misma versión.");
            Directory.CreateDirectory(_imageFolder);
            await File.WriteAllBytesAsync(Path.Combine(_imageFolder, key), bytes);
            _attachedKey = key;
            AttachedImage = ChatImageViewModel.ForFile(Path.Combine(_imageFolder, key), Path.GetFileNameWithoutExtension(path));
            Status = null;
        }
        catch (Images.ImageImportException ex)
        {
            Status = ex.Message;
        }
        catch (LobbyException ex)
        {
            Status = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"No pude guardar la imagen: {ex.Message}";
        }
        finally
        {
            IsUploading = false;
        }
    }

    private bool CanSend() => !IsSending && !SelectedChannel.IsWhispers && (!string.IsNullOrWhiteSpace(Input) || _attachedKey is not null);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        IsSending = true;
        try
        {
            if (await RunAsync(new LobbyDmCommand("say", Input.Trim(), SelectedChannel.Seat, _attachedKey)) is not null)
            {
                Input = "";
                DropImage();
            }
        }
        finally
        {
            IsSending = false;
        }
    }

    /// <summary>Sends a command; shows why not. Null when it failed.</summary>
    private async Task<LobbyDmResult?> RunAsync(LobbyDmCommand command)
    {
        try
        {
            var result = await _send(command);
            if (result.Error is { } error)
            {
                Status = error;
                return null;
            }
            Status = null;
            return result;
        }
        catch (LobbyException ex)
        {
            Status = ex.Message;
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    // --- Dice -----------------------------------------------------------------------------------------------------------------

    /// <summary>The dice tray, as the host's; the host's PC rolls.</summary>
    public DiceTrayViewModel Dice { get; }

    /// <summary>The DM's next rolls stay behind the screen: only the DM sees them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiceHint))]
    private bool _hiddenRoll;

    public string DiceHint => HiddenRoll
        ? "Tirada oculta: solo la ves vos."
        : SelectedChannel.IsPublic ? "Tus tiradas las ve toda la mesa." : $"Tus tiradas las ve solo {SelectedChannel.Name}.";

    private async Task<DiceRoll> RollOnHostAsync(DiceExpression expression, RollMode mode, string? label)
    {
        LobbyDmResult result;
        try
        {
            result = await _send(new LobbyDmCommand("roll", Channel: SelectedChannel.Seat, Expression: expression.ToString(), Label: label,
                Mode: mode, Hidden: HiddenRoll));
        }
        catch (OperationCanceledException ex)
        {
            throw new LobbyException("Se cortó la conexión con la mesa.", ex);
        }
        if (result.Error is { } error || result.Roll is not { } roll)
            throw new LobbyException(result.Error ?? "El anfitrión no tiró los dados.");
        return roll.ToDiceRoll();
    }

    /// <summary>The DM rolls from any sheet.</summary>
    [RelayCommand]
    private Task RollFromSheetAsync(SheetRoll? roll) =>
        roll is null || Dice.IsRolling ? Task.CompletedTask : Dice.RollForAsync(roll.Label, roll.Expression);

    // --- Asking for rolls -----------------------------------------------------------------------------------------------------

    public IReadOnlyList<RollAsk> RollAsks => RollAsk.All;

    [ObservableProperty]
    private RollAsk _selectedAsk;

    [ObservableProperty]
    private bool _askPrivately;

    [RelayCommand]
    private Task RequestRollAsync() => SelectedAsk is { } ask
        ? RunAsync(new LobbyDmCommand("ask-roll", Channel: SelectedChannel.Seat, Kind: ask.Kind, Name: ask.Name, Private: AskPrivately))
        : Task.CompletedTask;

    // --- Sheets and approvals -------------------------------------------------------------------------------------------------

    public ObservableCollection<CharacterSheetViewModel> Party { get; } = [];

    public bool HasParty => Party.Count > 0;

    [ObservableProperty]
    private CharacterSheetViewModel? _selectedMember;

    [ObservableProperty]
    private bool _isSheetOpen;

    public SheetZoomViewModel SheetZoom { get; }

    /// <summary>The full sheet asks for notes; the DM's are not kept here.</summary>
    public Notes.NotesViewModel Notes { get; } = new(null, "dm-remoto");

    [RelayCommand]
    private void OpenSheet() => IsSheetOpen = SelectedMember is not null;

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    private void UpdateParty(IReadOnlyDictionary<string, Characters.Character> characters)
    {
        foreach (var gone in Party.Where(p => !characters.ContainsKey(p.Name)).ToList())
            Party.Remove(gone);
        foreach (var (name, character) in characters)
        {
            if (Party.FirstOrDefault(p => p.Name == name) is { } sheet)
                sheet.Update(character);
            else
                Party.Add(new CharacterSheetViewModel(character));
        }
        SelectedMember ??= Party.FirstOrDefault();
        OnPropertyChanged(nameof(HasParty));
    }

    public ObservableCollection<LobbyDmRequest> SheetRequests { get; } = [];

    public bool HasSheetRequests => SheetRequests.Count > 0;

    public ObservableCollection<LobbyDmRequest> LevelUps { get; } = [];

    public bool HasLevelUps => LevelUps.Count > 0;

    [RelayCommand]
    private Task ApproveSheetChangeAsync(LobbyDmRequest? request) => Decide("approve-sheet", request);

    [RelayCommand]
    private Task RejectSheetChangeAsync(LobbyDmRequest? request) => Decide("reject-sheet", request);

    [RelayCommand]
    private Task ApproveLevelUpAsync(LobbyDmRequest? request) => Decide("approve-level", request);

    [RelayCommand]
    private Task RejectLevelUpAsync(LobbyDmRequest? request) => Decide("reject-level", request);

    private Task Decide(string action, LobbyDmRequest? request) =>
        request is null ? Task.CompletedTask : RunAsync(new LobbyDmCommand(action, Character: request.Character, Details: request.Details));

    // --- Notebook -------------------------------------------------------------------------------------------------------------

    /// <summary>The campaign's notebook, brought from the host's PC when opened; each saved page goes back to it.</summary>
    public NotebookViewModel Notebook { get; }

    [ObservableProperty]
    private bool _isNotebookOpen;

    [RelayCommand]
    private async Task OpenNotebookAsync()
    {
        Status = "Trayendo el cuaderno…";
        foreach (var section in NotebookSections.All)
        {
            if (await RunAsync(new LobbyDmCommand("notebook-read", Section: section)) is not { } read)
                return;
            _notebookMirror.Write(_notebookId, section, read.Text ?? "");
        }
        Status = null;
        Notebook.Refresh();
        IsSheetOpen = false;
        IsAssistantOpen = false;
        IsNotebookOpen = true;
    }

    [RelayCommand]
    private void CloseNotebook()
    {
        Notebook.Save();
        IsNotebookOpen = false;
    }

    private async Task PushNotebookAsync(NotebookSection section, string text)
    {
        text = text.Replace("\r\n", "\n");
        var offset = 0;
        do
        {
            var piece = text.Substring(offset, Math.Min(LobbyHost.NotebookPiece, text.Length - offset));
            if (await RunAsync(new LobbyDmCommand("notebook-write", piece, Section: section, Offset: offset, Total: text.Length)) is null)
            {
                Notebook.Status = Status ?? "No se pudo guardar en la PC del anfitrión.";
                return;
            }
            offset += piece.Length;
        }
        while (offset < text.Length);
        Notebook.Status = "Guardado en la PC del anfitrión.";
    }

    // --- Claude ---------------------------------------------------------------------------------------------------------------

    /// <summary>What the remote DM can ask Claude on the host's PC. Pictures are drawn only at the host's table for now.</summary>
    public IReadOnlyList<AssistantTopicOption> AssistantTopics { get; } =
    [
        new(AssistantTopic.Rules, "Reglas", "¿Cómo funciona agarrar a alguien? ¿Qué hace el conjuro Sueño?"),
        new(AssistantTopic.Narrative, "Narración y PNJ", "Describí la entrada a la mina abandonada / ¿Qué le dice el posadero a Lira?"),
        new(AssistantTopic.Summary, "Resumen de la sesión", "Opcional: en qué hacer foco. Lee lo que se dijo en la Mesa."),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuestionHint))]
    [NotifyCanExecuteChangedFor(nameof(AskCommand))]
    private AssistantTopicOption _selectedTopic;

    public string QuestionHint => SelectedTopic.Hint;

    [ObservableProperty]
    private bool _isAssistantOpen;

    [RelayCommand]
    private void ToggleAssistant() => IsAssistantOpen = !IsAssistantOpen;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskCommand))]
    private string _question = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskCommand))]
    private bool _isAsking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnswer))]
    private string? _answer;

    public bool HasAnswer => !string.IsNullOrWhiteSpace(Answer);

    [ObservableProperty]
    private IReadOnlyList<RuleReference> _answerRules = [];

    [ObservableProperty]
    private string? _assistantStatus;

    private bool CanAsk() => !IsAsking && (SelectedTopic.Topic == AssistantTopic.Summary || !string.IsNullOrWhiteSpace(Question));

    [RelayCommand(CanExecute = nameof(CanAsk))]
    private async Task AskAsync()
    {
        IsAsking = true;
        AssistantStatus = "Claude está pensando...";
        try
        {
            var result = await _send(new LobbyDmCommand("assist", Question.Trim(), SelectedChannel.Seat, Topic: SelectedTopic.Topic));
            if (result.Error is { } error)
            {
                AssistantStatus = error;
                return;
            }
            AnswerRules = result.Rules ?? [];
            Answer = result.Text;
            AssistantStatus = null;
        }
        catch (LobbyException ex)
        {
            AssistantStatus = ex.Message;
        }
        catch (OperationCanceledException)
        {
            AssistantStatus = null;
        }
        finally
        {
            IsAsking = false;
        }
    }

    [RelayCommand]
    private void UseAnswer()
    {
        if (!HasAnswer)
            return;
        Input = string.IsNullOrWhiteSpace(Input) ? Answer! : Input.TrimEnd() + "\n\n" + Answer;
        IsAssistantOpen = false;
    }

    /// <summary>The notebook's copy on this PC goes when the DM leaves.</summary>
    public void Dispose()
    {
        try
        {
            var folder = _notebookMirror.Folder(_notebookId);
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
