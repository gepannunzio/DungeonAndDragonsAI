using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>A roll the DM asked this player for, and the roll on their sheet that answers it (null when the sheet lacks it).</summary>
public sealed record RequestedRoll(LobbyRollRequest Request, SheetRoll? Roll)
{
    public string Text => Request.Text + (Request.Private ? " (la ve solo el DM)" : "") + (Roll is { } r ? $" · {r.DiceText}" : "");
}

/// <summary>
/// Someone else's table, joined from this app through the room server: the host's chat, this player's sheet, and the
/// input. The DM runs on the host's PC; messages and rolls go to the host, who sends them to the DM with the next turn.
/// In the host's online room the table also waits for the host to pick a campaign, lets this player make a character
/// for a new one (or for a saved one with no character left for them), and pick one of a saved campaign's characters.
/// </summary>
public sealed partial class RemoteTableViewModel : ObservableObject, IAsyncDisposable, ISheetHost, IImmersivePage, ISpellCardsHost
{
    private readonly Notes.NotesStore? _notesStore;
    private CampaignSettings? _creation;

    /// <summary>How long to wait between tries when the connection drops, before giving up.</summary>
    internal static readonly TimeSpan[] Backoff =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    private readonly string _token;
    private readonly Func<CancellationToken, Task<IRemoteLobby>> _reconnect;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly CancellationTokenSource _stop = new();
    private IRemoteLobby _lobby;
    private long _revision;

    /// <param name="first">The table as it was when the player joined.</param>
    /// <param name="reconnect">Opens a new connection to the same table when the old one drops.</param>
    public RemoteTableViewModel(IRemoteLobby lobby, string token, RemoteState first, Func<CancellationToken, Task<IRemoteLobby>> reconnect,
        NarratorViewModel? narrator = null, Func<TimeSpan, CancellationToken, Task>? delay = null, RollFeedViewModel? rollFeed = null,
        Func<TimeSpan, Task>? trayDelay = null, Notes.NotesStore? notes = null, AmbienceViewModel? ambience = null,
        SheetZoomViewModel? sheetZoom = null, string? imageFolder = null, DmMirrorFactory? dmTable = null)
    {
        _dmFactory = dmTable;
        _imageFolder = imageFolder ?? DefaultImageFolder;
        _tableChannel = new RemoteChannelViewModel(RemoteChannelKind.Table, "Mesa");
        _dmChannel = new RemoteChannelViewModel(RemoteChannelKind.Dm, "DM (privado)");
        Channels.Add(_tableChannel);
        _selectedChannel = _tableChannel;
        SheetZoom = sheetZoom ?? new SheetZoomViewModel();
        _trayDelay = trayDelay;
        RollFeed = rollFeed ?? new RollFeedViewModel();
        // The same tray as the host's, but the host rolls: everyone sees it and it goes to the DM with this player's next message.
        Dice = new DiceTrayViewModel(new Core.Dice.DiceRoller(), _ => { }, trayDelay, RollOnHostAsync);
        Immersive = new ImmersiveViewModel(Dice);
        // The host's board; this player drags only their own character, on its turn, and the move goes in their message.
        Board = new CombatBoardViewModel(token => Seat is { } seat && Combat.BoardBlock.IsFor(token, seat),
            (line, previous) => Input = CombatBoardViewModel.WithMoveLine(Input, line, previous))
        {
            // The board's pictures come from the host's PC once, then stay here; the tokens' portraits too.
            FindPicture = BoardPicture,
            FindPortrait = TokenPortrait,
        };
        // The party's region map, as the host shows it: its picture comes from the host's PC once.
        Region.FindPicture = BoardPicture;
        SheetEditor = new SheetEditorViewModel(EditOnHostAsync, "Se lo mandaste al DM: tu hoja cambia cuando lo apruebe.");
        _selectedPlayerTopic = PlayerTopics[0];
        _lobby = lobby;
        _token = token;
        _reconnect = reconnect;
        _delay = delay ?? Task.Delay;
        _notesStore = notes;
        Narrator = narrator ?? new NarratorViewModel(null, () => new Settings.AppSettings());
        // The characters who speak get a voice of their own here too (genders as the host's DM said them).
        Narrator.Cast = Cast;
        Ambience = ambience ?? new AmbienceViewModel(null, null, null);
        // The music plays softer while the DM speaks.
        Ambience.Follow(Narrator);
        _notes = new Notes.NotesViewModel(notes, Core.Notes.NotesStore.TableKey(first.View.Title, first.View.Seat));
        Apply(first, speak: false);
    }

    /// <summary>How big the full sheet is drawn.</summary>
    public SheetZoomViewModel SheetZoom { get; }

    /// <summary>The card a spell on the sheet opens, translated by Claude on this PC.</summary>
    public SpellCardsViewModel SpellCards { get; } = new();

    /// <summary>The party's journal, as the host's DM keeps it.</summary>
    public JournalViewModel Journal { get; } = new();

    /// <summary>Who speaks with which voice, learned from the DM's replies here and the host's list of voices.</summary>
    public Speech.VoiceCast Cast { get; } = new();

    /// <summary>This player's own notes about the campaign, on the back of the sheet. They stay on this PC, one page per campaign and character.</summary>
    [ObservableProperty]
    private Notes.NotesViewModel _notes;

    private string _notesKey = "";

    /// <summary>In a room the campaign and the character change; each pair keeps its own notes.</summary>
    private void UpdateNotes()
    {
        var key = Core.Notes.NotesStore.TableKey(Title, Seat);
        if (key == _notesKey)
            return;
        var first = _notesKey.Length == 0;
        _notesKey = key;
        if (first)
            return;
        Notes.Flush();
        Notes = new Notes.NotesViewModel(_notesStore, key);
    }

    /// <summary>Where the host's online room is; null at a table opened for one campaign, which is always playing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(IsPlaying), nameof(ShowTable))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private LobbyStage? _stage;

    /// <summary>The host has not picked a campaign yet.</summary>
    public bool IsWaiting => Stage == LobbyStage.Waiting;

    public bool IsPlaying => Stage is null or LobbyStage.Playing;

    /// <summary>The host asks this player for a character: for the new campaign, or because no character is left for them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTable), nameof(CreationIntro))]
    private bool _mustCreate;

    /// <summary>The free characters of the saved campaign the host opened, for this player to pick one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsSeat), nameof(ShowTable))]
    private IReadOnlyList<LobbySeatInfo> _freeSeats = [];

    public bool NeedsSeat => FreeSeats.Count > 0 && Seat is null;

    /// <summary>The chat and the board, once this player has a character in the campaign being played.</summary>
    public bool ShowTable => IsPlaying && !MustCreate && !NeedsSeat && !IsDm;

    /// <summary>
    /// The host made this player DM: their app shows the same DM's table the host would have (<see cref="DmTableViewModel"/>),
    /// over a copy of the campaign the host's app keeps.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDm), nameof(ShowTable))]
    private DmTableViewModel? _dmTable;

    /// <summary>The DM's table is on its way: the campaign comes from the host's PC.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDm), nameof(ShowTable))]
    private bool _isLoadingDm;

    public bool IsDm => DmTable is not null || IsLoadingDm;

    private Func<TimeSpan, Task>? _trayDelay;

    /// <summary>Makes the DM's table for this app; null uses the plain one.</summary>
    private readonly DmMirrorFactory? _dmFactory;

    private long _dmVersion = -1;

    private RemoteDmLink? _dmLink;

    private void UpdateDm(LobbyDmView? view, IReadOnlyList<LobbyDiceRoll>? rolls)
    {
        if (view is null)
        {
            _dmVersion = -1;
            _dmLink?.Stop();
            _dmLink = null;
            if (DmTable is { } was)
            {
                DmTable = null;
                was.StopRemote();
            }
            IsLoadingDm = false;
            return;
        }
        if (DmTable is null && !IsLoadingDm)
        {
            _ = LoadDmAsync();
            return;
        }
        DmTable?.ShowRolls(rolls);
        if (DmTable is { } table && view.Version != _dmVersion)
        {
            _dmVersion = view.Version;
            _ = table.SyncAsync();
        }
    }

    /// <summary>Brings the campaign from the host's PC and opens the DM's table over it.</summary>
    private async Task LoadDmAsync()
    {
        IsLoadingDm = true;
        var link = new RemoteDmLink(
            (command, ct) => _lobby.DmAsync(_token, command, ct),
            (key, ct) => _lobby.ImageAsync(_token, key, ct),
            (bytes, ct) => _lobby.UploadAsync(_token, "chat", bytes, ct),
            _imageFolder, Path.Combine(_imageFolder, "cuaderno-dm"))
        {
            Typing = (on, channel) => _lobby.TypingAsync(_token, on, channel, _stop.Token),
        };
        _dmLink = link;
        try
        {
            var campaign = await link.LoadCampaignAsync(_stop.Token);
            if (_dmLink != link)
                return;
            var table = _dmFactory?.Invoke(campaign, link) ?? new DmTableViewModel(campaign, delay: _trayDelay, sheetZoom: SheetZoom,
                images: new ImageStudio(null, () => new Settings.AppSettings(), link.Folder), notes: _notesStore,
                notebook: new Notebook.NotebookStore(link.NotebookRoot), remote: link);
            table.SpellCards.Translator ??= SpellCards.Translator;
            DmTable = table;
            IsLoadingDm = false;
            await table.StartRemoteAsync();
            _dmVersion = -1;
        }
        catch (LobbyException ex)
        {
            if (_dmLink == link)
            {
                _dmLink = null;
                IsLoadingDm = false;
                HostStatus = ex.Message;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>This player's character sheet while they make one, filled in like the host's new campaign form.</summary>
    [ObservableProperty]
    private CharacterEditorViewModel? _editor;

    /// <summary>The character this player sent, which the host has not seated yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CreationIntro))]
    private Character? _submitted;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private bool _isSubmitting;

    /// <summary>Whether the host can have Claude make this player's character.</summary>
    private bool _canGenerate;

    public string CreationIntro =>
        !MustCreate || _creation is not { } settings ? ""
        : Submitted is { } sent
            ? $"Mandaste a {sent.Name}. Si cambiás algo, mandalo de nuevo; el anfitrión ve siempre la última versión."
        : Stage == LobbyStage.Creating
            ? $"El anfitrión arma la campaña nueva, al nivel {settings.StartingLevel}. Armá tu personaje y mandáselo; entra al grupo cuando empiece la partida."
            : $"No queda ningún personaje libre en esta campaña. Armá uno nuevo, al nivel {settings.StartingLevel}, y mandáselo al anfitrión para sumarte.";

    /// <summary>
    /// The host left the new campaign to this player, who will run it: their app shows the same form the host would fill in
    /// (the campaign's fields, and «Crear y empezar»), and every change goes to the host's form.
    /// </summary>
    [ObservableProperty]
    private NewCampaignViewModel? _campaignForm;

    private void UpdateCampaignForm(LobbyView view)
    {
        if (view.Creation is not { } creation || view.Stage != LobbyStage.Creating || IsEnded)
        {
            CampaignForm = null;
            return;
        }
        if (CampaignForm is null)
            CampaignForm = NewCampaignViewModel.ForCreator(creation, command => _lobby.CreationAsync(_token, command, _stop.Token));
        else
            CampaignForm.ShowCreation(creation);
    }

    /// <summary>Keeps the character being made in step with what the host asks for.</summary>
    private void UpdateCreation(LobbyView view)
    {
        _canGenerate = view.CanGenerate;
        Submitted = view.Submitted;
        if (!view.MustCreate || view.Settings is not { } settings)
        {
            _creation = null;
            Editor = null;
            return;
        }
        var levelChanged = _creation is { } before && before.StartingLevel != settings.StartingLevel;
        var editionChanged = _creation is { } earlier && earlier.Edition != settings.Edition;
        _creation = settings;
        if (Editor is null)
        {
            Editor = new CharacterEditorViewModel(1, new HostGenerators(this), new Dice.DiceRoller(), () => _creation ?? settings, () => [],
                CharacterController.Player);
            if (view.Submitted is { } sent)
                Editor.Load(sent);
        }
        else if (editionChanged)
        {
            Editor.OnEditionChanged();
        }
        else if (levelChanged)
        {
            Editor.OnLevelChanged();
        }
    }

    private bool CanSubmit() => !IsSubmitting && !IsEnded;

    /// <summary>Sends the character to the host, who checks it the same way and adds it to the party.</summary>
    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private async Task SubmitAsync()
    {
        if (Editor is not { } editor)
            return;
        var character = editor.ToCharacter();
        if (character.Validate() is { Count: > 0 } problems)
        {
            Notice = problems[0];
            return;
        }
        IsSubmitting = true;
        Notice = null;
        try
        {
            await _lobby.SubmitCharacterAsync(_token, character, _stop.Token);
            // The portrait picked while making it goes to the host once this player sits with the character.
            _pendingPortrait = editor.PortraitBytes is { } portrait ? (character.Name, portrait) : null;
        }
        catch (LobbyException ex)
        {
            Notice = ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsSubmitting = false;
        }
    }

    /// <summary>Takes one of the free characters of the saved campaign.</summary>
    [RelayCommand]
    private async Task ChooseSeatAsync(LobbySeatInfo? seat)
    {
        if (seat is null || IsEnded)
            return;
        Notice = null;
        try
        {
            await _lobby.ChooseSeatAsync(_token, seat.Name, _stop.Token);
        }
        catch (LobbyException ex)
        {
            Notice = ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Claude makes this player's character on the host's PC, which has it; this app needs no Claude of its own.</summary>
    private sealed class HostGenerators(RemoteTableViewModel table) : ICharacterGeneratorFactory, ICharacterGenerator
    {
        public GeneratorAvailability CreateGenerator() => table._canGenerate
            ? new(this, null)
            : new(null, "El anfitrión no tiene a Claude listo para crear personajes. Armalo paso a paso.");

        public async Task<Character> GenerateAsync(CharacterRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                return await table._lobby.GenerateAsync(table._token, request.Concept, table._stop.Token);
            }
            catch (LobbyException ex)
            {
                throw new DmModelException(ex.Message, ex);
            }
        }

        public async Task<GearSuggestion> SuggestGearAsync(GearRequest request, CancellationToken cancellationToken = default)
        {
            try
            {
                return await table._lobby.SuggestGearAsync(table._token, request.Concept, request.Draft, table._stop.Token);
            }
            catch (LobbyException ex)
            {
                throw new DmModelException(ex.Message, ex);
            }
        }
    }

    public NarratorViewModel Narrator { get; }

    /// <summary>The music of the mood the host's DM set, played on this PC.</summary>
    public AmbienceViewModel Ambience { get; }

    /// <summary>The combat board, as in the host's app.</summary>
    public CombatBoardViewModel Board { get; }

    /// <summary>The board last applied, as it came from the host, so a refresh that did not change it keeps a drag in place.</summary>
    private string? _boardKey;

    /// <summary>The dice tray, as in the host's app.</summary>
    public DiceTrayViewModel Dice { get; }

    /// <summary>F11: only the story, the board and the input box, with the sheet, the dice and the DM's roll requests in a corner.</summary>
    public ImmersiveViewModel Immersive { get; }

    /// <summary>Everyone's rolls at the table, this player's too, as the host makes them.</summary>
    public RollFeedViewModel RollFeed { get; }

    /// <summary>The rolls of this session at the table that this player may see, their own marked.</summary>
    public RollHistoryViewModel History { get; } = new();

    /// <summary>This player's rolls that go to the DM with their next message.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRolls))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private IReadOnlyList<string> _pendingRolls = [];

    public bool HasPendingRolls => PendingRolls.Count > 0;

    /// <summary>Raised when the player leaves or the table is gone and they go back home.</summary>
    public event Action? Left;

    [ObservableProperty]
    private string _title = "";

    /// <summary>The name this player joined with.</summary>
    [ObservableProperty]
    private string _you = "";

    /// <summary>The character this player plays, if the table has characters to pick.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputPrompt), nameof(NeedsSeat), nameof(ShowTable))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string? _seat;

    public ObservableCollection<ChatEntry> Entries { get; } = [];

    private TranscriptWindow? _transcript;

    /// <summary>The end of the transcript, which is what the screen draws; older messages come in with «Ver anteriores».</summary>
    public TranscriptWindow Transcript => _transcript ??= new TranscriptWindow(Entries);

    private ChatSearchViewModel? _search;

    /// <summary>Searching the transcript (Ctrl+F).</summary>
    public ChatSearchViewModel Search => _search ??= new ChatSearchViewModel(Entries, Transcript);

    /// <summary>Messages from everyone at the table that wait for the DM's next turn ("Lira (Ana): abro la puerta").</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _queued = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSheet), nameof(ShowsLevelUp))]
    private CharacterSheetViewModel? _sheet;

    /// <summary>At a table Claude runs: the host's app says this player's character may go up a level now.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsLevelUp), nameof(LevelUpHint))]
    private bool _levelUpReady;

    /// <summary>The level up button: always at a table a person runs (the DM decides), when it is due at one Claude runs.</summary>
    public bool ShowsLevelUp => HasSheet && (IsHumanDm || LevelUpReady);

    public string LevelUpIntro => IsHumanDm
        ? "Elegí paso a paso. A la derecha ves cómo queda tu hoja; el DM lo revisa y lo aprueba."
        : "Elegí paso a paso. A la derecha ves cómo queda tu hoja; la app del anfitrión lo aplica y se lo cuenta al DM.";

    public string LevelUpSendText => IsHumanDm ? "Mandárselo al DM" : "Subir de nivel";

    public bool HasSheet => Sheet is not null;

    /// <summary>Who is at the table, such as "Anfitrión (Bram) · Ana (Lira)".</summary>
    [ObservableProperty]
    private string _players = "";

    /// <summary>The same people, each with whether their app or page is there right now (the green dot).</summary>
    [ObservableProperty]
    private IReadOnlyList<LobbyPerson> _people = [];

    private TypingSignal? _typingSignal;

    /// <summary>Tells the table this player is writing, and where.</summary>
    private TypingSignal Typing => _typingSignal ??= new TypingSignal((on, channel) => _lobby.TypingAsync(_token, on, channel, _stop.Token));

    /// <summary>Who writes where this player can see it, as the last view said.</summary>
    private IReadOnlyList<LobbyTyping>? _typingSeen;

    /// <summary>The selected channel as the table names it: null for the table, the DM's, or the character a whisper goes to.</summary>
    private string? TypingChannel => SelectedChannel?.Kind switch
    {
        RemoteChannelKind.Dm => LobbyHost.DmChannel,
        RemoteChannelKind.Whisper => SelectedChannel.With,
        _ => null,
    };

    /// <summary>«Lira (Ana) está escribiendo…» in the channel open now; null when nobody writes there.</summary>
    public string? TypingLine => TypingText.In(_typingSeen, TypingChannel);

    partial void OnInputChanged(string value) => SignalTyping();

    private void SignalTyping()
    {
        if (Seat is null || IsEnded)
            Typing.Stop();
        else
            Typing.Typed(Input, TypingChannel);
    }

    [ObservableProperty]
    private bool _dmBusy;

    /// <summary>The host's chat status: what the DM is doing, or an error on the host's side.</summary>
    [ObservableProperty]
    private string? _hostStatus;

    /// <summary>A problem on this side: the connection, a message the host refused.</summary>
    [ObservableProperty]
    private string? _notice;

    /// <summary>The table is gone for this player (kicked, closed, or no connection); only going back is left.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand), nameof(RollFromSheetCommand), nameof(SubmitCommand))]
    private bool _isEnded;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isSending;

    [ObservableProperty]
    private bool _isSheetOpen;

    public string InputPrompt => IsHumanDm
        ? SelectedChannel.Kind switch
        {
            RemoteChannelKind.Dm => "Solo al DM",
            RemoteChannelKind.Whisper => $"Susurro a {SelectedChannel.With} (el DM también lo lee)",
            _ => "A toda la mesa",
        }
        : Seat is null ? "Qué hacés" : $"Qué hace {Seat}";

    /// <summary>A person runs this table: lines and rolls reach it at once, and can go only to the DM.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputPrompt), nameof(DiceHint), nameof(ShowsLevelUp), nameof(LevelUpIntro), nameof(LevelUpSendText), nameof(LevelUpHint))]
    private bool _isHumanDm;

    // At a table a person runs, moves happen on the board at once (if the rules allow them) instead of in the message.
    partial void OnIsHumanDmChanged(bool value)
    {
        // There the board opens big over the chat and shrinks to a bar above it, not inside the board itself.
        Board.CanMinimize = !value;
        Board.CommitMove = value ? MoveOnHostAsync : null;
        AskClaudeCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasChannels));
        OnPropertyChanged(nameof(ShowsBoardBar));
    }

    private async Task<string?> MoveOnHostAsync(Combat.BoardToken token, Combat.GridPos target)
    {
        try
        {
            await _lobby.MoveAsync(_token, target.ToString(), _stop.Token);
            return null;
        }
        catch (LobbyException ex)
        {
            return ex.Message;
        }
    }

    // --- Claude's help, on the host's PC ------------------------------------------------------------------------------------

    public IReadOnlyList<AssistantTopicOption> PlayerTopics { get; } =
    [
        new(AssistantTopic.Rules, "Reglas", "¿Puedo atacar dos veces con dos armas? ¿Cuánto dura Bendición?"),
        new(AssistantTopic.Roleplay, "Cómo jugaría mi personaje", "¿Cómo reaccionaría con el posadero que nos mintió?"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayerQuestionHint))]
    private AssistantTopicOption _selectedPlayerTopic = null!;

    public string PlayerQuestionHint => SelectedPlayerTopic?.Hint ?? "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskClaudeCommand))]
    private string _playerQuestion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlayerAnswer))]
    private string? _playerAnswer;

    public bool HasPlayerAnswer => !string.IsNullOrWhiteSpace(PlayerAnswer);

    /// <summary>The rules Claude cites for the last answer, behind a small button.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlayerAnswerRules))]
    private IReadOnlyList<RuleReference> _playerAnswerRules = [];

    public bool HasPlayerAnswerRules => PlayerAnswerRules.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskClaudeCommand))]
    private bool _isAskingClaude;

    [ObservableProperty]
    private string? _claudeStatus;

    private bool CanAskClaude() => IsHumanDm && !IsAskingClaude && !IsEnded && !string.IsNullOrWhiteSpace(PlayerQuestion);

    /// <summary>Asks Claude on the host's PC; only this player reads the answer.</summary>
    [RelayCommand(CanExecute = nameof(CanAskClaude))]
    private async Task AskClaudeAsync()
    {
        IsAskingClaude = true;
        ClaudeStatus = "Claude está pensando...";
        try
        {
            var (answer, rules) = RulesBlock.Extract(await _lobby.AskAsync(_token, SelectedPlayerTopic.Topic, PlayerQuestion.Trim(), _stop.Token));
            PlayerAnswerRules = rules;
            PlayerAnswer = answer;
            ClaudeStatus = null;
        }
        catch (LobbyException ex)
        {
            ClaudeStatus = ex.Message;
        }
        catch (OperationCanceledException)
        {
            ClaudeStatus = null;
        }
        finally
        {
            IsAskingClaude = false;
        }
    }

    /// <summary>"Te alcanza la experiencia para el nivel 4." or what is missing.</summary>
    public string LevelUpHint => Sheet?.Character is not { } c ? ""
        : c.Level >= 20 ? "Estás en el nivel máximo."
        : LevelUp.HasExperience(c) ? $"Te alcanza la experiencia para el nivel {c.Level + 1}."
        : !IsHumanDm && LevelUpReady ? $"El DM te dio el nivel {c.Level + 1}."
        : $"Para el nivel {c.Level + 1} te faltan {Srd5e.ExperienceAtLevel(c.Level + 1) - c.Experience} PX (el DM igual puede subirte).";

    /// <summary>The table's rules, from the host (2014 until it says).</summary>
    private RulesEdition _edition = RulesEdition.Classic2014;

    /// <summary>The level up the player is putting together, step by step, before sending it to the DM.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLevelUpOpen))]
    private LevelUpViewModel? _levelUpEditor;

    public bool IsLevelUpOpen => LevelUpEditor is not null;

    [ObservableProperty]
    private string? _levelUpStatus;

    /// <summary>Opens the level up with the app's suggestion for the next level.</summary>
    [RelayCommand]
    private void OpenLevelUp()
    {
        if (Sheet?.Character is not { } c || LevelUp.Plan(c, _edition) is not { } plan)
        {
            LevelUpStatus = "Estás en el nivel máximo.";
            return;
        }
        LevelUpStatus = null;
        LevelUpEditor = IsHumanDm ? new LevelUpViewModel(plan)
            : new LevelUpViewModel(plan, rollNote: "la tirada la hace la app del anfitrión al aplicarlo", granted: LevelUpReady);
    }

    [RelayCommand]
    private void CloseLevelUp() => LevelUpEditor = null;

    /// <summary>Sends what the player picked to the DM, who checks it, can change it, and approves it; then the sheet changes by itself.</summary>
    [RelayCommand]
    private async Task RequestLevelUpAsync()
    {
        if (LevelUpEditor is { } editor && editor.Problem is { } problem)
        {
            LevelUpStatus = problem;
            return;
        }
        try
        {
            await _lobby.RequestLevelUpAsync(_token, LevelUpEditor?.Choice, _stop.Token);
            LevelUpEditor = null;
            LevelUpStatus = IsHumanDm
                ? "Le mandaste la subida de nivel al DM. Cuando la apruebe, tu hoja cambia sola."
                : "Listo: la app del anfitrión te sube de nivel y se lo cuenta al DM. Tu hoja cambia sola en un momento.";
        }
        catch (LobbyException ex)
        {
            LevelUpStatus = ex.Message;
        }
    }

    /// <summary>At a table a person runs, the player changes their own sheet; the DM sees each change.</summary>
    public SheetEditorViewModel SheetEditor { get; }

    private async Task<string?> EditOnHostAsync(SheetChange change)
    {
        try
        {
            await _lobby.EditSheetAsync(_token, change, _stop.Token);
            return null;
        }
        catch (LobbyException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>At a table a person runs, this player's next lines and rolls go only to the DM: the DM's channel is open.</summary>
    public bool ToDm
    {
        get => SelectedChannel.Kind == RemoteChannelKind.Dm;
        set => SelectedChannel = value ? _dmChannel : _tableChannel;
    }

    public string DiceHint => !IsHumanDm
        ? "Los dados los tira la PC del anfitrión y todos ven el resultado, para que nadie haga trampa. Tus tiradas van con tu próximo mensaje; si no tenés nada que agregar, tocá Enviar."
        : ToDm
            ? "Los dados los tira la PC del DM. Esta tirada la ve solo el DM."
            : "Los dados los tira la PC del DM y toda la mesa ve el resultado.";

    /// <summary>The rolls the DM asked this player for, with the numbers of their sheet.</summary>
    public ObservableCollection<RequestedRoll> RollRequests { get; } = [];

    public bool HasRollRequests => RollRequests.Count > 0;

    /// <summary>The DM's request a roll set up in the tray answers, and whether it goes only to the DM.</summary>
    private sealed record Answering(long Id, bool Private);

    /// <summary>Sets the tray up for what the DM asked, from this player's sheet; the player rolls with «Tirar».</summary>
    [RelayCommand]
    private Task RollRequestedAsync(RequestedRoll? asked)
    {
        if (asked?.Roll is { } roll && !IsEnded)
            Dice.Prepare(roll.Label, roll.Expression, new Answering(asked.Request.Id, asked.Request.Private));
        return Task.CompletedTask;
    }

    private void UpdateRequests(IReadOnlyList<LobbyRollRequest>? requests)
    {
        var next = (requests ?? []).Select(r => new RequestedRoll(r, Sheet?.RollFor(r.Kind, r.Name))).ToList();
        if (next.SequenceEqual(RollRequests))
            return;
        if (next.Any(n => RollRequests.All(r => r.Request.Id != n.Request.Id)))
            Audio.Attention.Request(Audio.AttentionReason.RollRequested);
        RollRequests.Clear();
        foreach (var request in next)
            RollRequests.Add(request);
        OnPropertyChanged(nameof(HasRollRequests));
    }

    /// <summary>Starts following the table. Call it once, from the thread that shows it.</summary>
    public void Start() => _ = FollowAsync(_stop.Token);

    private async Task FollowAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested && !IsEnded)
        {
            try
            {
                var state = await _lobby.StateAsync(_token, _revision, stop);
                Apply(state, speak: true);
                Notice = null;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (LobbyException ex) when (ex.Gone)
            {
                End("Ya no estás en la mesa: el anfitrión te sacó o cerró el lobby.");
            }
            catch (LobbyException)
            {
                if (!await ReconnectAsync(stop) && !stop.IsCancellationRequested)
                    End("Se perdió la conexión con la mesa. Si el anfitrión sigue jugando, volvé a unirte con la misma invitación.");
            }
        }
    }

    private async Task<bool> ReconnectAsync(CancellationToken stop)
    {
        foreach (var wait in Backoff)
        {
            Notice = "Se cortó la conexión con la mesa. Reconectando...";
            try
            {
                await _delay(wait, stop);
                var fresh = await _reconnect(stop);
                var old = _lobby;
                _lobby = fresh;
                await old.DisposeAsync();
                return true;
            }
            catch (LobbyException)
            {
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }
        return false;
    }

    private void End(string notice)
    {
        Notice = notice;
        DmBusy = false;
        IsEnded = true;
        Ambience.Stop();
        UpdateDm(null, null);
        CampaignForm = null;
    }

    private void Apply(RemoteState state, bool speak)
    {
        var view = state.View;
        _revision = view.Revision;
        Title = view.Title;
        You = view.You;
        Seat = view.Seat;
        Stage = view.Stage;
        FreeSeats = view.FreeSeats ?? [];
        UpdateCreation(view);
        UpdateCampaignForm(view);
        MustCreate = view.MustCreate;
        UpdateNotes();
        DmBusy = view.DmBusy;
        HostStatus = view.Status;
        Players = string.Join(" · ", view.Players);
        People = view.People ?? view.Players.Select(p => new LobbyPerson(p, true)).ToList();
        _typingSeen = view.Typing;
        OnPropertyChanged(nameof(TypingLine));
        if (_dmLink is { } dmLink)
            dmLink.People = People.Where(p => p.Name != view.You + " (DM)").ToList();
        DmTable?.ShowTyping(view.Typing, People);
        Queued = view.Queued.Select(q => $"{q.Speaker}: {q.Text}").ToList();
        PendingRolls = view.PendingRolls ?? [];
        IsHumanDm = view.HumanDm;
        UpdateBoard(view.Board, live: speak);
        Board.IsLocked = view.DmBusy;
        RollFeed.Show(view.Rolls);
        var me = view.Seat is null ? view.You : $"{view.Seat} ({view.You})";
        History.AddTable(view.Rolls, r => r.Roller == me);
        _edition = view.Edition ?? RulesEdition.Classic2014;
        SheetEditor.Edition = _edition;
        SpellCards.Edition = _edition;
        UpdateChannels(view);
        Journal.Load(view.Journal, speak);
        Region.Show(view.Region?.ToMap() ?? Story.RegionMap.Empty, quietly: !speak);
        Region.SetUnplaced(Journal.Entries);
        Cast.Hint(view.Voices);
        UpdateEntries(view.Entries, speak && view.Dm is null);
        UpdateDm(view.Dm, view.Rolls);
        UpdateSheet(state.Character, live: speak);
        Sheet?.SetHistory(view.Sheet?.History);
        LevelUpReady = view.Sheet?.LevelUpReady ?? false;
        UpdateRequests(view.RollRequests);
        // Something written just reached this player's sheet: it comes sealed over the chat.
        var before = _handouts?.Count ?? 0;
        var handouts = SetHandouts(view.Sheet?.Handouts);
        if (speak && handouts.Count > before)
        {
            Audio.Sfx.Play(Audio.SoundEffect.Letter);
            foreach (var letter in handouts.Skip(before))
                Letters.Arrive(letter);
        }
        ShowPortrait(view.Sheet?.Portrait, view.Sheet?.PortraitVersion);
        OnPropertyChanged(nameof(CanAttachImage));
        _ = Ambience.SetMoodAsync(Core.Ambience.AmbienceLibrary.Mood(view.Ambience?.Mood));
        if (speak && view.Ambience?.Mood is "victory" && _lastMood != "victory")
            Drama.Show(DramaMoment.Victory);
        _lastMood = view.Ambience?.Mood;
        if (!view.IsOpen)
            End("El anfitrión cerró el lobby.");
    }

    private bool _wasMyTurn;

    private void UpdateBoard(LobbyBoard? board, bool live = false)
    {
        var key = board is null ? null : System.Text.Json.JsonSerializer.Serialize(board, LobbyRpc.Json);
        if (key == _boardKey)
            return;
        // A fight just started (or the DM just showed the board): drums. Not on joining, when the board was already there.
        if (live && _boardKey is null && key is not null)
            Audio.Sfx.Play(Audio.SoundEffect.CombatStart);
        _boardKey = key;
        _tokenPortraits.Clear();
        foreach (var token in board?.Tokens ?? [])
        {
            if (token.Portrait is { } portrait && Images.ImageFiles.FileName().IsMatch(portrait))
                _tokenPortraits[token.Id] = (portrait, token.PortraitVersion);
        }
        // The host sends the fog with the board, already stripped of what the party does not see.
        Board.Apply(board is null ? Combat.BoardUpdate.End : new Combat.BoardUpdate(board.ToState(), false), board?.ReadFog(), live);
        UpdateBoardRows(board);
        // This player's character just got the turn.
        var myTurn = Seat is { } seat && Board.State is { Turn: { } turn } state
            && state.Tokens.Any(t => t.Id == turn && Combat.BoardBlock.IsFor(t, seat));
        if (myTurn && !_wasMyTurn)
            Audio.Attention.Request(Audio.AttentionReason.YourTurn);
        _wasMyTurn = myTurn;
    }

    private void UpdateSheet(Character? character, bool live = false)
    {
        SheetEditor.Load(IsHumanDm ? character : null);
        OnPropertyChanged(nameof(LevelUpHint));
        if (character is null)
            Sheet = null;
        else if (Sheet is null || Sheet.Name != character.Name)
        {
            Sheet = new CharacterSheetViewModel(character);
            HookOwnPortrait(Sheet);
            if (_pendingPortrait is { } pending && string.Equals(pending.Name, character.Name, StringComparison.OrdinalIgnoreCase))
            {
                _pendingPortrait = null;
                _ = SendPendingPortraitAsync(pending.Bytes);
            }
        }
        else
        {
            var level = Sheet.Character.Level;
            var standing = Sheet.MaxHitPoints > 0 && Sheet.HitPoints > 0;
            Sheet.Update(character);
            if (live && character.Level > level)
            {
                Audio.Sfx.Play(Audio.SoundEffect.LevelUp);
                Drama.Show(DramaMoment.LevelUp(Sheet.Name, character.Level));
            }
            if (live && standing && Sheet.HitPoints <= 0)
                Drama.Show(DramaMoment.Fall([Sheet.Name]));
        }
        Drama.SetDying(Sheet is { MaxHitPoints: > 0, HitPoints: <= 0 } dying ? [dying.Name] : []);
    }

    /// <summary>The dramatic moments over the chat: a fall to 0 hit points, a level up, the victory music.</summary>
    public DramaViewModel Drama { get; } = new();

    /// <summary>The mood the table had, to mark the moment the DM plays the victory music.</summary>
    private string? _lastMood;

    /// <summary>The portrait this player picked while making the character they sent, until they sit with it.</summary>
    private (string Name, byte[] Bytes)? _pendingPortrait;

    private async Task SendPendingPortraitAsync(byte[] portrait)
    {
        try
        {
            await _lobby.UploadAsync(_token, "portrait", portrait, _stop.Token);
            if (Sheet is { } sheet)
                sheet.PortraitStatus = "Retrato enviado: en un momento aparece.";
        }
        catch (LobbyException ex)
        {
            if (Sheet is { } sheet)
                sheet.PortraitStatus = ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>A message, or just the rolls made since the last one.</summary>
    private bool CanSend() => !IsEnded && !IsSending && IsPlaying && (Stage is null || Seat is not null) && (!string.IsNullOrWhiteSpace(Input) || HasPendingRolls || AttachedImage is not null);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        IsSending = true;
        Notice = null;
        try
        {
            if (IsHumanDm && SelectedChannel is { Kind: RemoteChannelKind.Whisper, With: { } to })
            {
                if (_attachedKey is not null)
                {
                    Notice = "Las imágenes no van en los susurros: mandala a la mesa o al DM.";
                    return;
                }
                await _lobby.WhisperAsync(_token, Input.Trim(), to, _stop.Token);
            }
            else
                await _lobby.SayAsync(_token, Input.Trim(), IsHumanDm && ToDm, _stop.Token, _attachedKey);
            Input = "";
            DropImage();
        }
        catch (LobbyException ex)
        {
            Notice = ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            IsSending = false;
        }
    }

    private bool CanRoll() => !IsEnded;

    /// <summary>Rolls a number from the sheet in the tray; the host makes the roll.</summary>
    [RelayCommand(CanExecute = nameof(CanRoll))]
    private Task RollFromSheetAsync(SheetRoll? roll)
    {
        // The click only sets the tray up; the player rolls with «Tirar».
        if (roll is not null)
            Dice.Prepare(roll.Label, roll.Expression);
        return Task.CompletedTask;
    }

    private async Task<Core.Dice.DiceRoll> RollOnHostAsync(Core.Dice.DiceExpression expression, Core.Dice.RollMode mode, string? label)
    {
        if (IsEnded)
            throw new LobbyException("Ya no estás en la mesa.");
        Notice = null;
        try
        {
            var answering = Dice.Context as Answering;
            var toDm = IsHumanDm && (ToDm || answering?.Private == true);
            return (await _lobby.RollAsync(_token, expression.ToString(), label, mode, toDm, answering?.Id, _stop.Token)).ToDiceRoll();
        }
        catch (OperationCanceledException ex)
        {
            throw new LobbyException("Se cortó la conexión con la mesa.", ex);
        }
    }

    [RelayCommand]
    private void OpenSheet() => ShowSheet(Sheet is not null);

    private void ShowSheet(bool show)
    {
        // Again while it is open: the window comes to the front.
        if (show && IsSheetOpen)
            OnPropertyChanged(nameof(IsSheetOpen));
        IsSheetOpen = show;
    }

    /// <summary>Opens this player's sheet ready to change it right on it, at a table a person runs.</summary>
    [RelayCommand]
    private void EditSheet()
    {
        OpenSheet();
        if (IsSheetOpen && SheetEditor.HasCharacter)
            SheetEditor.StartEditingCommand.Execute(null);
    }

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    /// <summary>Leaves the table: the character goes back to the host.</summary>
    [RelayCommand]
    private async Task LeaveAsync()
    {
        if (!IsEnded)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await _lobby.LeaveAsync(_token, timeout.Token);
            }
            catch (Exception ex) when (ex is LobbyException or OperationCanceledException)
            {
                // The host frees the seat by itself once this player goes quiet.
            }
        }
        await DisposeAsync();
        Left?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (_stop.IsCancellationRequested)
            return;
        Notes.Flush();
        UpdateDm(null, null);
        _stop.Cancel();
        IsEnded = true;
        Narrator.StopCommand.Execute(null);
        Ambience.Stop();
        await _lobby.DisposeAsync();
    }
}
