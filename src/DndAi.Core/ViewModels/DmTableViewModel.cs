using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>
/// One conversation at the table: the open one with the whole party, the DM's private one with a character, or the players'
/// whispers to each other, which the DM reads but does not write in.
/// </summary>
public sealed partial class TableChannelViewModel(string? seat, string name, bool whispers = false) : ObservableObject
{
    /// <summary>The players' whispers to each other.</summary>
    public bool IsWhispers { get; } = whispers;

    /// <summary>The character whose private channel this is; null for the whole party.</summary>
    public string? Seat { get; } = seat;

    public string Name { get; } = name;

    public bool IsPublic => Seat is null && !IsWhispers;

    /// <summary>Lines that came in while the DM looked at another channel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    private int _unread;

    public bool HasUnread => Unread > 0;

    public bool Shows(TableMessage message) => IsWhispers ? message.IsWhisper
        : message.IsWhisper ? false
        : Seat is null ? message.Channel is null
        : string.Equals(message.Channel, Seat, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Name;
}

/// <summary>A level up waiting for the DM's approval, with what the player picked (null when the DM started it).</summary>
public sealed record LevelUpRequest(string Character, string By, LevelUpChoice? Choice, LevelUpProposal Proposal, bool HasExperience)
{
    public string Title => By == LobbyHost.DmSpeaker ? $"{Character} → nivel {Proposal.Next.Level}" : $"{By} pide nivel {Proposal.Next.Level}";

    public string Details => (Choice is null && By != LobbyHost.DmSpeaker ? "Sin elegir nada todavía: revisalo vos. " : "")
        + Proposal.Summary + (HasExperience ? "" : " · todavía no tiene la experiencia");
}

/// <summary>A change a player made to their own sheet, waiting for the DM to approve it.</summary>
public sealed record SheetRequest(string Character, string By, SheetChange Change, string Description)
{
    public string Title => $"{By} pide cambiar la hoja de {Character}";
}

public sealed record AssistantTopicOption(AssistantTopic Topic, string Name, string Hint)
{
    public override string ToString() => Name;
}

/// <summary>
/// The table of a campaign a person runs (<see cref="DmKind.Human"/>), on the DM's PC: the open channel with the whole party,
/// a private channel with each character, every sheet, and the dice. The players sit at the online room; what they say and
/// roll reaches this page through <see cref="LobbyHost.TakeTableEvents"/> and is kept in <see cref="Campaign.Table"/>.
/// </summary>
public sealed partial class DmTableViewModel : ObservableObject, ISheetHost, ISpellCardsHost
{
    private readonly Func<Campaign, Task>? _save;
    private readonly Func<AssistantRequest, CancellationToken, Task<string>>? _assistant;
    private readonly ImageStudio _images;
    private readonly DiceRoller _roller;
    private readonly SemaphoreSlim _saving = new(1, 1);
    private LobbyHost? _roomHost;
    private bool _seating;

    /// <param name="room">The online room; the players join it. Without it the DM plays at one PC with everyone around it.</param>
    /// <param name="roomSeats">Who in the room plays which character, by participant id, for a campaign just made in it.</param>
    /// <param name="save">Saves the campaign after every line, and when a player joins with a new character.</param>
    public DmTableViewModel(Campaign campaign, DiceRoller? roller = null, Func<TimeSpan, Task>? delay = null, LobbyViewModel? room = null,
        IReadOnlyDictionary<string, string>? roomSeats = null, Func<Campaign, Task>? save = null, Notes.NotesStore? notes = null,
        SheetZoomViewModel? sheetZoom = null, Func<AssistantRequest, CancellationToken, Task<string>>? assistant = null, ImageStudio? images = null,
        Combat.CreatureTranslationStore? creatureTranslations = null, Notebook.NotebookStore? notebook = null,
        HostPlayerFactory? hostPlayer = null, RemoteDmLink? remote = null)
    {
        _ui = SynchronizationContext.Current;
        _remote = remote;
        // The remote DM asks the host's Claude.
        assistant ??= remote is null ? null : remote.AssistAsync;
        _hostPlayerFactory = hostPlayer;
        Campaign = campaign;
        Notebook = new NotebookViewModel(notebook, campaign);
        _notebookStore = notebook;
        _save = save;
        _assistant = assistant;
        _images = images ?? ImageStudio.None;
        _selectedTopic = AssistantTopics[0];
        SheetZoom = sheetZoom ?? new SheetZoomViewModel();
        SpellCards = new SpellCardsViewModel { Edition = campaign.Settings.Edition };
        Notes = new Notes.NotesViewModel(notes, Core.Notes.NotesStore.CampaignKey(campaign.Id));
        roller ??= new DiceRoller();
        _roller = roller;
        // The DM's rolls go straight to the table, not into the message being written.
        Dice = new DiceTrayViewModel(roller, _ => { }, delay);
        Dice.Rolled += OnDmRolled;
        RollFeed = new RollFeedViewModel(delay, roller, skip: r => r.Roller == LobbyHost.DmSpeaker);
        Party = new(campaign.Party.Select(c => new CharacterSheetViewModel(c)));
        // The sheets as play left them: every change, level up and handout at the table, in order.
        foreach (var message in campaign.Table)
            Replay(message);
        // The portraits the players brought; the DM can bring one for any character too.
        _images.ShowOwnPortraits(Party);
        if (!ReferenceEquals(_images, ImageStudio.None))
        {
            foreach (var sheet in Party)
            {
                sheet.OwnPortraitChooser = remote is not null ? path => SendPortraitAsync(sheet, path) : path =>
                {
                    sheet.Portrait = _images.SetOwnPortrait(sheet.Character.Name, ImageFiles.Read(path));
                    // Set further down; the sheet's button is only pressed once the table is up.
                    BoardEditor?.Board.RefreshPictures();
                    Publish();
                    return Task.FromResult<string?>(null);
                };
            }
        }
        SheetEditor = new SheetEditorViewModel(change => Task.FromResult(ApplySheet(change, LobbyHost.DmSpeaker)));
        SheetEditor.Edition = campaign.Settings.Edition;
        _selectedMember = Party.FirstOrDefault();
        SheetEditor.Load(_selectedMember?.Character);
        BoardEditor = new DmBoardViewModel(campaign.Settings.Edition, campaign.Board, roller, () => Party.Select(p => p.Character).ToList(),
            OnBoardChanged, change => ApplySheet(change, LobbyHost.DmSpeaker), campaign.BoardShown, RollForCreatureAsync, assistant,
            campaign.Creatures, SaveLibrary, campaign.Maps, creatureTranslations);
        // The map's picture: a file of this table's pictures. A remote DM's goes up to the host's PC, where the table is kept.
        BoardEditor.Board.FindPicture = _images.PathOf;
        // Each character's token wears their portrait (the one their player brought, or the DM); a creature's, the one the DM
        // brought for it.
        BoardEditor.Board.FindPortrait = _images.TokenPortrait;
        if (!ReferenceEquals(_images, ImageStudio.None))
        {
            BoardEditor.ImportPicture = remote is not null
                ? async path => await remote.UploadAsync(ImageFiles.Read(path), remote.Stopping) ?? throw new ImageImportException("No pude subir la imagen.")
                : path => Task.FromResult(System.IO.Path.GetFileName(_images.SaveUpload(ImageFiles.Read(path), "Mapa").Path));
            BoardEditor.CreaturePortrait = remote is not null ? SendCreaturePortraitAsync : (creature, path) =>
            {
                try
                {
                    return Task.FromResult(KeepCreaturePortrait(creature, path is null ? null : ImageFiles.Read(path)));
                }
                catch (ImageImportException ex)
                {
                    return Task.FromResult<string?>(ex.Message);
                }
            };
        }
        SetUpRegion();
        Channels.Add(new TableChannelViewModel(null, "Mesa"));
        foreach (var sheet in Party.Where(p => !p.IsCompanion))
            Channels.Add(new TableChannelViewModel(sheet.Name, sheet.Name));
        Channels.Add(new TableChannelViewModel(null, "Susurros", whispers: true));
        _selectedChannel = Channels[0];
        _selectedAsk = RollAsk.All[0];
        ShowChannel();
        Lobby = room;
        _typing = new TypingSignal((on, channel) =>
        {
            // From the DM's own app, through the host; here, straight to the room.
            if (_remote is { } link)
                return link.TypingAsync(on, channel);
            Table?.HostTyping(on, channel);
            return Task.CompletedTask;
        });
        if (remote is not null)
            StartMirror(remote);
        if (room is not null)
        {
            room.Changed += OnRoomChanged;
            room.TypingChanged += OnTypingChanged;
            AttachRoom(roomSeats);
            FollowRemoteDm();
        }
    }

    /// <summary>
    /// Keeps (or takes away, with no bytes) the portrait every token of a creature wears, in this table's pictures, and shows it to
    /// the players. Returns why not.
    /// </summary>
    private string? KeepCreaturePortrait(string creature, byte[]? bytes)
    {
        var name = ImageStudio.CreaturePortraitName(creature);
        try
        {
            if (bytes is null)
                _images.RemoveOwnPortrait(name);
            else
                _images.SetOwnPortrait(name, bytes);
        }
        catch (ImageImportException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"No pude guardar el retrato: {ex.Message}";
        }
        BoardEditor.Board.RefreshPictures();
        Publish();
        return null;
    }

    public Campaign Campaign { get; }

    private readonly Notebook.NotebookStore? _notebookStore;

    /// <summary>The DM's notebook for this campaign (plan, world, NPCs, sessions), which they write here and Claude reads when it helps.</summary>
    public NotebookViewModel Notebook { get; }

    [ObservableProperty]
    private bool _isNotebookOpen;

    [RelayCommand]
    private void OpenNotebook()
    {
        Notebook.Refresh();
        IsNotebookOpen = true;
    }

    [RelayCommand]
    private void CloseNotebook()
    {
        Notebook.Save();
        IsNotebookOpen = false;
    }

    public string Title => Campaign.Settings.Name;

    /// <summary>"Dirigís vos · Nivel 3 · D&D 5.5e (2024)".</summary>
    public string Details =>
        $"Dirigís vos · Nivel {Campaign.Settings.StartingLevel} · " +
        (Campaign.Settings.Edition == RulesEdition.Revised2024 ? "D&D 5.5e (2024)" : "D&D 5e (2014)");

    /// <summary>A new name from the campaign list, while the campaign is open, so its next save keeps it.</summary>
    public void Rename(string name)
    {
        Campaign.Settings = Campaign.Settings with { Name = name };
        OnPropertyChanged(nameof(Title));
    }

    /// <summary>The online room, when it was open as the campaign opened. The players sit at it.</summary>
    public LobbyViewModel? Lobby { get; }

    /// <summary>The room while this campaign has it.</summary>
    private LobbyHost? Table => Lobby?.Host is { IsRoom: true, IsOpen: true } host && host.IsOwnedBy(this) ? host : null;

    /// <summary>Players are at the online room, so the DM can ask them for rolls.</summary>
    public bool HasPlayers => Table is not null || _remote is not null;

    /// <summary>What the header says about who is at the table.</summary>
    public string Players
    {
        get
        {
            if (_remote is not null)
                return _remote.Players;
            if (Table is not { } table)
                return Lobby is null
                    ? "Sin sala online: jugás en esta PC. Para que entren a distancia, abrí la sala online desde la barra lateral antes de abrir la campaña."
                    : "La sala online está cerrada. Abrila desde la barra lateral para que entren los jugadores.";
            var seated = table.Participants.Where(p => p.Seat is not null).Select(p => $"{p.Name} ({p.Seat})").ToList();
            return seated.Count == 0 ? "Sala abierta: todavía no entró ningún jugador." : "En la mesa: " + string.Join(" · ", seated);
        }
    }

    /// <summary>The players at the table, each with whether their app is there right now (the green dot); empty shows <see cref="Players"/>.</summary>
    public IReadOnlyList<LobbyPerson> People =>
        _remote is not null ? _remote.People
        : Table is { } table ? table.Participants.Where(p => p.Seat is not null).Select(p => new LobbyPerson($"{p.Name} ({p.Seat})", p.Connected)).ToList()
        : [];

    public bool HasPeople => People.Count > 0;

    public ObservableCollection<TableChannelViewModel> Channels { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputPrompt), nameof(DiceHint))]
    private TableChannelViewModel _selectedChannel;

    partial void OnSelectedChannelChanged(TableChannelViewModel value)
    {
        value ??= Channels[0];
        ShowChannel();
        // Still writing, now somewhere else.
        SignalTyping();
        OnPropertyChanged(nameof(TypingLine));
    }

    /// <summary>The lines of the channel the DM is looking at.</summary>
    public ObservableCollection<ChatEntry> Entries { get; } = [];

    private TranscriptWindow? _transcript;

    /// <summary>The end of the transcript, which is what the screen draws; older messages come in with «Ver anteriores».</summary>
    public TranscriptWindow Transcript => _transcript ??= new TranscriptWindow(Entries);

    private ChatSearchViewModel? _search;

    /// <summary>Searching the transcript (Ctrl+F).</summary>
    public ChatSearchViewModel Search => _search ??= new ChatSearchViewModel(Entries, Transcript);

    private void ShowChannel()
    {
        Entries.Clear();
        SelectedChannel.Unread = 0;
        // The open channel also shows the DM's hidden rolls, to the DM only.
        foreach (var message in Campaign.Table.Where(SelectedChannel.Shows))
            Entries.Add(ToEntry(message));
        Transcript.ShowLatest();
    }

    private GalleryViewModel? _gallery;

    /// <summary>
    /// Every picture of the table, in order: the ones posted (hidden or private ones too: this is the DM's view), the
    /// handouts' pictures, then the party's portraits.
    /// </summary>
    public GalleryViewModel Gallery => _gallery ??= new GalleryViewModel(() =>
        Campaign.Table.SelectMany(m => new[]
            {
                m.Image is { } image ? new GalleryPicture(System.IO.Path.Combine(_images.Folder, image), GalleryViewModel.CaptionOf(m.Text), false) : null,
                m.Handout is { Image: { } drawn } handout ? new GalleryPicture(System.IO.Path.Combine(_images.Folder, drawn), handout.Title, false) : null,
            }.OfType<GalleryPicture>())
            .Concat(Party.Select(p => p.Portrait).OfType<ChatImageViewModel>().Where(i => i.ImagePath is not null)
                .Select(i => new GalleryPicture(i.ImagePath!, i.Caption, true))));

    public ChatEntry ToEntry(TableMessage message) =>
        new(message.FromDm ? ChatAuthor.DungeonMaster : message.IsNote ? ChatAuthor.System : ChatAuthor.Player, message.DmDetail ?? message.Text)
        {
            Speaker = message.IsNote ? null : message.Speaker,
            Tag = message.DmOnly ? "oculta" : message.IsWhisper ? $"susurro a {message.WhisperTo}" : message.Channel is not null ? "privado" : null,
            Image = message.Image is { } image ? ChatImageViewModel.ForFile(System.IO.Path.Combine(_images.Folder, image), message.Text) : null,
        };

    public string InputPrompt => SelectedChannel.IsWhispers ? "Los susurros son entre jugadores: para escribir, elegí otro canal"
        : SelectedChannel.IsPublic ? "A toda la mesa" : $"Solo a {SelectedChannel.Name}";

    public string DiceHint => HiddenRoll
        ? "Tirada oculta: solo la ves vos."
        : SelectedChannel.IsPublic ? "Tus tiradas las ve toda la mesa." : $"Tus tiradas las ve solo {SelectedChannel.Name}.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    /// <summary>Tells the players the DM is writing, in the channel open now (whispers are only read).</summary>
    private readonly TypingSignal _typing;

    partial void OnInputChanged(string value) => SignalTyping();

    private void SignalTyping()
    {
        if ((Table is null && _remote is null) || SelectedChannel is null or { IsWhispers: true })
            _typing.Stop();
        else
            _typing.Typed(Input, SelectedChannel.Seat);
    }

    /// <summary>Who writes to the DM in the channel open now: the table, or that character's private channel; the mirror gets it from its view.</summary>
    private IReadOnlyList<LobbyTyping>? _remoteTyping;

    /// <summary>«Lira (Ana) está escribiendo…» under the open channel; null when nobody writes there.</summary>
    public string? TypingLine
    {
        get
        {
            if (SelectedChannel is null or { IsWhispers: true })
                return null;
            var typing = _remote is not null ? _remoteTyping : Table?.TypingForHost();
            return TypingText.In(typing, SelectedChannel.Seat);
        }
    }

    /// <summary>On the DM's own app: who writes and who is there, as the host's view for this DM says.</summary>
    public void ShowTyping(IReadOnlyList<LobbyTyping>? typing, IReadOnlyList<LobbyPerson>? people = null)
    {
        _remoteTyping = typing;
        OnPropertyChanged(nameof(TypingLine));
        if (people is not null)
        {
            OnPropertyChanged(nameof(People));
            OnPropertyChanged(nameof(HasPeople));
        }
    }

    private void OnTypingChanged() => OnPropertyChanged(nameof(TypingLine));

    /// <summary>The DM's next rolls stay behind the screen: only the DM sees them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiceHint))]
    private bool _hiddenRoll;

    [ObservableProperty]
    private string? _status;

    private bool CanSend() => !SelectedChannel.IsWhispers && (!string.IsNullOrWhiteSpace(Input) || AttachedImage is not null);

    /// <summary>A picture Claude drew, to go with the DM's next message.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAttachedImage))]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private ChatImageViewModel? _attachedImage;

    public bool HasAttachedImage => AttachedImage is not null;

    [RelayCommand]
    private void DropImage() => AttachedImage = null;

    /// <summary>A picture from this PC (its path) to go with the DM's next message.</summary>
    [RelayCommand]
    private void AttachFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || ReferenceEquals(_images, ImageStudio.None))
            return;
        if (_remote is not null)
        {
            _ = AttachRemoteFileAsync(path);
            return;
        }
        try
        {
            AttachedImage = _images.SaveUpload(ImageFiles.Read(path), System.IO.Path.GetFileNameWithoutExtension(path));
            Status = null;
        }
        catch (ImageImportException ex)
        {
            Status = ex.Message;
        }
    }

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var text = Input.Replace("\r\n", "\n").Trim();
        // From a player's PC, the line passes the host's checks: here first, so a refused line stays in the box.
        if (_remote is not null && RemoteLineRefusal(text) is { } refused)
        {
            Status = refused;
            return;
        }
        var image = AttachedImage is { ImagePath: { } path } ? System.IO.Path.GetFileName(path) : null;
        Input = "";
        AttachedImage = null;
        Post(new TableMessage
        {
            Speaker = LobbyHost.DmSpeaker, Text = text.Length > 0 ? text : "🖼", FromDm = true, Channel = SelectedChannel.Seat, Image = image,
        });
    }

    /// <summary>The tray's context for a creature's roll (attack, save, check): it stays hidden unless the DM shows creature rolls.</summary>
    private static readonly object CreatureRoll = new();

    /// <summary>A click on a creature's sheet sets the tray up; the DM rolls with «Tirar».</summary>
    private Task RollForCreatureAsync(string label, DiceExpression dice)
    {
        Dice.Prepare(label, dice, CreatureRoll);
        return Task.CompletedTask;
    }

    private void OnDmRolled(DiceRoll roll, string? label)
    {
        var creature = Dice.Context == CreatureRoll;
        History.AddOwn(roll, label, LobbyHost.DmSpeaker);
        PostDmRoll(roll, label, SelectedChannel.Seat, HiddenRoll || (creature && !BoardEditor.ShowCreatureRolls), creature: creature);
    }

    /// <summary>
    /// A roll of the DM's goes to a channel (null for everyone), or behind the screen when hidden. A creature's roll the players
    /// see shows them the dice and the total; its bonuses stay with the DM.
    /// </summary>
    private void PostDmRoll(DiceRoll roll, string? label, string? channel, bool hidden, bool creature = false)
    {
        var full = "🎲 " + roll.Describe(label);
        var shown = creature && !hidden;
        Post(new TableMessage
        {
            Speaker = LobbyHost.DmSpeaker, Text = shown ? "🎲 " + roll.DescribeTotal(label) : full, Kind = TableMessageKind.Roll, FromDm = true,
            Channel = hidden ? null : channel, DmOnly = hidden, DmDetail = shown ? full : null,
        });
        // Open rolls also fly across the screens of everyone who sees them, as the players' do.
        if (!hidden)
            FlyRoll(roll, label, creature, channel);
    }

    private void FlyRoll(DiceRoll roll, string? label, bool creature, string? channel)
    {
        if (_remote is not null)
            _remote.Queue(new LobbyDmCommand("fly", System.Text.Json.JsonSerializer.Serialize(roll, LobbyRpc.Json), channel, Label: label, Hidden: creature));
        else
            Table?.RecordHostRoll(roll, label, hideDetail: creature, toSeat: channel);
    }

    /// <summary>Everyone's rolls at the table as they happen, the private ones too: the DM sees them all.</summary>
    public RollFeedViewModel RollFeed { get; }

    /// <summary>The rolls of this session: the DM's own (hidden ones too) and the players'.</summary>
    public RollHistoryViewModel History { get; } = new();

    /// <summary>The table's latest rolls: the new ones fly across the screen and go in the history.</summary>
    public void ShowRolls(IReadOnlyList<LobbyDiceRoll>? rolls)
    {
        RollFeed.Show(rolls);
        // The DM's own rolls are already in the history, from the tray.
        History.AddTable((rolls ?? []).Where(r => r.Roller != LobbyHost.DmSpeaker).ToList(), _ => false);
    }

    public DiceTrayViewModel Dice { get; }

    // --- Asking for rolls ---------------------------------------------------------------------------------------------------

    public IReadOnlyList<RollAsk> RollAsks => RollAsk.All;

    [ObservableProperty]
    private RollAsk _selectedAsk;

    /// <summary>The roll asked for goes only to the DM, like a secret Perception check.</summary>
    [ObservableProperty]
    private bool _askPrivately;

    /// <summary>
    /// Asks the player of the channel's character for a roll from their sheet, or every player in the open channel. A button
    /// shows up in their app; the result reaches the table (or only the DM) when they roll it.
    /// </summary>
    [RelayCommand]
    private void RequestRoll() => Status = RequestRollFor(SelectedChannel.Seat, SelectedAsk, AskPrivately);

    /// <summary>Asks the player of <paramref name="seat"/>'s character for a roll, or every player when null. Returns why not, or null.</summary>
    private string? RequestRollFor(string? seat, RollAsk? ask, bool privately)
    {
        if (_remote is not null && ask is not null)
        {
            // The host's table asks the players and says so; the lines come back with the next sync.
            _remote.Queue(new LobbyDmCommand("ask-roll", Channel: seat, Kind: ask.Kind, Name: ask.Name, Private: privately), done => { _ = SyncAsync(); });
            return null;
        }
        if (Table is not { } table || ask is null)
            return "Los jugadores tienen que estar en la sala online para pedirles tiradas.";
        var made = table.RequestRoll(seat, ask.Kind, ask.Name, privately);
        if (made.Count == 0)
            return seat is null ? "Nadie juega un personaje todavía." : $"Nadie juega a {seat} ahora.";
        // A private roll is said only in each asked character's channel with the DM, never in «Mesa».
        if (privately)
        {
            foreach (var asked in made.Select(r => r.Seat).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                Post(new TableMessage
                {
                    Speaker = "", Kind = TableMessageKind.Note, Channel = asked,
                    Text = $"El DM te pide en privado: {ask.Text} (la ve solo el DM).",
                });
            }
            return null;
        }
        var who = seat is null ? "a todos" : $"a {seat}";
        Post(new TableMessage
        {
            Speaker = "", Kind = TableMessageKind.Note, Channel = seat,
            Text = $"El DM pide {who}: {ask.Text}.",
        });
        return null;
    }

    // --- Sheets -------------------------------------------------------------------------------------------------------------

    /// <summary>Every sheet: the DM sees the whole party.</summary>
    public ObservableCollection<CharacterSheetViewModel> Party { get; }

    public bool HasParty => Party.Count > 0;

    [ObservableProperty]
    private CharacterSheetViewModel? _selectedMember;

    partial void OnSelectedMemberChanged(CharacterSheetViewModel? value) => SheetEditor.Load(value?.Character);

    /// <summary>The DM changes the selected sheet: hit points, coins, items... Each change is logged in that character's channel.</summary>
    public SheetEditorViewModel SheetEditor { get; }

    /// <summary>
    /// A change to a sheet, by the DM or by the character's player (<paramref name="by"/>): applied, kept in the table's log
    /// (in the character's private channel, which the DM reads), and published. Returns why not, or null.
    /// </summary>
    private string? ApplySheet(SheetChange change, string by, bool approved = false)
    {
        if (Party.FirstOrDefault(p => string.Equals(p.Name, change.Name, StringComparison.OrdinalIgnoreCase)) is not { } sheet)
            return $"{change.Name} no está en el grupo.";
        var before = sheet.Character;
        var after = change.ApplyTo(before);
        var description = SheetChange.Describe(before, after);
        if (description.Length == 0)
            return "No cambiaste nada.";
        sheet.Update(after);
        sheet.Remember(before, HistoryWhy(change, by), _sessions.Tick(DateTimeOffset.UtcNow), _sessions.Last);
        var who = by == LobbyHost.DmSpeaker ? "El DM" : by;
        Post(new TableMessage
        {
            Speaker = by, Kind = TableMessageKind.Sheet, Channel = sheet.IsCompanion ? null : sheet.Name, Sheet = change with { Name = sheet.Name },
            Text = $"📝 {who} cambia la hoja de {sheet.Name}{(approved ? " (aprobado por el DM)" : "")}: {description}",
        });
        if (SelectedMember == sheet)
            SheetEditor.Load(after);
        BoardEditor.SyncCharacter(after);
        return null;
    }

    // --- Players' changes, for the DM to approve ----------------------------------------------------------------------------

    public const int MaxSheetRequests = 20;

    /// <summary>Changes the players made to their own sheets: nothing changes until the DM approves.</summary>
    public ObservableCollection<SheetRequest> SheetRequests { get; } = [];

    public bool HasSheetRequests => SheetRequests.Count > 0;

    /// <summary>A player's change arrives: it waits for the DM, and the player's channel says so.</summary>
    private void AskSheetChange(SheetChange change, string by, bool announce = true)
    {
        if (SheetOf(change.Name) is not { } sheet)
            return;
        var description = SheetChange.Describe(sheet.Character, change.ApplyTo(sheet.Character));
        if (description.Length == 0)
            return;
        // The player's reason goes with it, so the DM reads why before approving.
        if (change.WhyText is { Length: > 0 } why)
            description += $" (motivo: {why})";
        if (SheetRequests.Count >= MaxSheetRequests)
            SheetRequests.RemoveAt(0);
        SheetRequests.Add(new SheetRequest(sheet.Name, by, change with { Name = sheet.Name }, description));
        OnPropertyChanged(nameof(HasSheetRequests));
        if (!announce)
            return;
        Post(new TableMessage
        {
            Speaker = "", Kind = TableMessageKind.Note, Channel = sheet.IsCompanion ? null : sheet.Name,
            Text = $"📝 {by} pide cambiar la hoja de {sheet.Name}: {description}. Queda esperando que el DM lo apruebe.",
        });
    }

    [RelayCommand]
    private void ApproveSheetChange(SheetRequest? request)
    {
        if (request is null || !SheetRequests.Remove(request))
            return;
        OnPropertyChanged(nameof(HasSheetRequests));
        if (ApplySheet(request.Change, request.By, approved: true) is { } refused)
            Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Channel = request.Character, Text = $"No se pudo cambiar la hoja de {request.Character}: {refused}" });
    }

    [RelayCommand]
    private void RejectSheetChange(SheetRequest? request)
    {
        if (request is null || !SheetRequests.Remove(request))
            return;
        OnPropertyChanged(nameof(HasSheetRequests));
        Post(new TableMessage
        {
            Speaker = "", Kind = TableMessageKind.Note, Channel = request.Character,
            Text = $"El DM no aprobó el cambio a la hoja de {request.Character}: {request.Description}.",
        });
    }

    private CharacterSheetViewModel? SheetOf(string? name) =>
        Party.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A long rest, for one character or (with none) the whole party: full hit points, no temporary ones, half the hit dice
    /// back and the death saves cleared, as sheet changes each logged in the character's channel. The table hears of it.
    /// </summary>
    [RelayCommand]
    private void LongRest(CharacterSheetViewModel? member)
    {
        var resting = member is null ? Party.ToList() : [member];
        if (resting.Count == 0)
            return;
        Post(new TableMessage
        {
            Speaker = "", Kind = TableMessageKind.Note,
            Text = member is null ? "🛏 El grupo hace un descanso largo." : $"🛏 {member.Name} hace un descanso largo.",
        });
        foreach (var sheet in resting)
            ApplySheet(LongRestChange(sheet.Character, Campaign.Settings.Edition), LobbyHost.DmSpeaker);
    }

    /// <summary>
    /// What a long rest does to a sheet: hit points to the maximum, every spell slot and the hit dice back, all of them with
    /// the 2024 rules (SRD 5.2) and up to half the level (at least one) with the 2014 rules (SRD 5.1).
    /// </summary>
    public static SheetChange LongRestChange(Character character, RulesEdition edition) => new(character.Name)
    {
        HitPoints = character.MaxHitPoints,
        TemporaryHitPoints = 0,
        HitDiceUsed = edition == RulesEdition.Revised2024 ? 0 : Math.Max(0, character.HitDiceUsed - Math.Max(1, character.Level / 2)),
        DeathSaveSuccesses = 0,
        DeathSaveFailures = 0,
        SpellSlotsUsed = SpellSlots.Rested(character),
        Why = "Descanso largo",
    };

    /// <summary>The sessions of this table, counted from its lines' times, for the sheets' history.</summary>
    private readonly Story.SessionClock _sessions = new();

    /// <summary>Why a sheet changed at this table: the reason written with it, and who asked for it when it was a player.</summary>
    internal static string HistoryWhy(SheetChange change, string by) =>
        by == LobbyHost.DmSpeaker || by.Length == 0 ? change.WhyText
        : change.WhyText.Length > 0 ? $"Lo pidió {by}: {change.WhyText}" : $"Lo pidió {by}";

    /// <summary>What a saved line does to the sheets when the campaign opens again.</summary>
    private void Replay(TableMessage message)
    {
        var session = _sessions.Tick(message.Timestamp);
        if (message is { Kind: TableMessageKind.Sheet, Sheet: { } change } && SheetOf(change.Name) is { } changed)
        {
            var was = changed.Character;
            changed.Update(change.ApplyTo(was));
            changed.Remember(was, HistoryWhy(change, message.Speaker), session, message.Timestamp);
        }
        if (message is { Kind: TableMessageKind.LevelUp, NewSheet: { } next } && SheetOf(next.Name) is { } levelled)
        {
            var was = levelled.Character;
            levelled.Update(next);
            levelled.Remember(was, ChatViewModel.LevelUpReason, session, message.Timestamp);
        }
        if (message.Handout is { } handout)
            File(handout);
    }

    /// <summary>A handout goes in the story tab of every sheet it is for.</summary>
    private void File(Handout handout)
    {
        if (handout.Image is { } image)
            handout = handout with { ImagePath = System.IO.Path.Combine(_images.Folder, image) };
        foreach (var sheet in Party.Where(p => handout.IsFor(p.Character)))
            sheet.AddHandout(handout);
    }

    // --- Levels -------------------------------------------------------------------------------------------------------------

    /// <summary>Level ups waiting for the DM: asked by a player, or started by the DM from a sheet.</summary>
    public ObservableCollection<LevelUpRequest> LevelUps { get; } = [];

    public bool HasLevelUps => LevelUps.Count > 0;

    private void AskLevelUp(string character, string by, LevelUpChoice? choice = null)
    {
        if (SheetOf(character) is not { } sheet)
            return;
        if (LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan)
        {
            Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Channel = sheet.Name, Text = $"{sheet.Name} ya está en el nivel 20." });
            return;
        }
        // A choice that does not fit the sheet as it is now (sent before a change) is shown as the app's default.
        var proposal = LevelUp.Apply(plan, choice is not null && LevelUp.Check(plan, choice) is null ? choice : LevelUp.DefaultChoice(plan));
        LevelUps.Remove(LevelUps.FirstOrDefault(l => l.Character == sheet.Name)!);
        LevelUps.Add(new LevelUpRequest(sheet.Name, by, choice, proposal, LevelUp.HasExperience(sheet.Character)));
        OnPropertyChanged(nameof(HasLevelUps));
        // The remote DM's app lists it too.
        Publish();
    }

    /// <summary>The DM levels up the selected character: the wizard opens with the app's suggestion.</summary>
    [RelayCommand]
    private void LevelUpSelected()
    {
        if (SelectedMember is not { } member)
            return;
        AskLevelUp(member.Name, LobbyHost.DmSpeaker);
        ReviewLevelUp(LevelUps.FirstOrDefault(l => l.Character == member.Name));
    }

    /// <summary>The level up the DM is looking at, step by step, before approving it.</summary>
    [ObservableProperty]
    private LevelUpViewModel? _levelUpEditor;

    [ObservableProperty]
    private LevelUpRequest? _reviewedLevelUp;

    public bool IsLevelUpOpen => LevelUpEditor is not null;

    partial void OnLevelUpEditorChanged(LevelUpViewModel? value)
    {
        OnPropertyChanged(nameof(IsLevelUpOpen));
        if (value is not null)
        {
            IsAssistantOpen = false;
            IsBoardOpen = false;
        }
    }

    [ObservableProperty]
    private string? _levelUpStatus;

    [RelayCommand]
    private void ReviewLevelUp(LevelUpRequest? request)
    {
        if (request is null || SheetOf(request.Character) is not { } sheet || LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan)
            return;
        ReviewedLevelUp = request;
        LevelUpStatus = request.Choice is { } choice && LevelUp.Check(plan, choice) is { } problem
            ? $"Lo que eligió no encaja con la hoja de ahora ({problem}). Revisalo."
            : null;
        var editor = new LevelUpViewModel(plan, request.Choice);
        LevelUpEditor = editor;
    }

    [RelayCommand]
    private void CloseLevelUp()
    {
        LevelUpEditor = null;
        ReviewedLevelUp = null;
        LevelUpStatus = null;
    }

    /// <summary>
    /// Approves a level up as the wizard has it now (or, from the list, as the player sent it): a roll for hit points is made
    /// here and goes to the character's channel, the new sheet replaces the old one, and the line keeps it for the replay.
    /// </summary>
    [RelayCommand]
    private void ApproveLevelUp(LevelUpRequest? request)
    {
        request ??= ReviewedLevelUp;
        if (request is null || SheetOf(request.Character) is not { } sheet || LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan)
            return;
        // Worked out again from the sheet as it is now.
        var choice = LevelUpEditor is { } editor && ReviewedLevelUp == request ? editor.Choice : request.Choice ?? LevelUp.DefaultChoice(plan);
        if (LevelUp.Check(plan, choice) is { } problem)
        {
            if (LevelUpEditor is null)
                ReviewLevelUp(request);
            LevelUpStatus = problem;
            return;
        }
        int? rolled = null;
        var channel = sheet.IsCompanion ? null : sheet.Name;
        if (choice.HitPoints == HitPointMethod.Roll)
        {
            rolled = _roller.RollDie(plan.HitDie);
            Post(new TableMessage
            {
                Speaker = LobbyHost.DmSpeaker, Kind = TableMessageKind.Roll, Channel = channel,
                Text = $"🎲 Puntos de golpe de {sheet.Name} (1d{plan.HitDie}): {rolled}",
            });
        }
        var proposal = LevelUp.Apply(plan, choice, rolled);
        LevelUps.Remove(request);
        OnPropertyChanged(nameof(HasLevelUps));
        CloseLevelUp();
        var was = sheet.Character;
        sheet.Update(proposal.Next);
        sheet.Remember(was, ChatViewModel.LevelUpReason, _sessions.Tick(DateTimeOffset.UtcNow), _sessions.Last);
        Post(new TableMessage
        {
            Speaker = LobbyHost.DmSpeaker, Kind = TableMessageKind.LevelUp, Channel = channel, NewSheet = proposal.Next, LevelUpChoice = choice,
            Text = $"⬆ {sheet.Name} sube de nivel: {proposal.Summary}",
        });
        if (SelectedMember == sheet)
            SheetEditor.Load(proposal.Next);
        BoardEditor.SyncCharacter(proposal.Next);
        Audio.Sfx.Play(Audio.SoundEffect.LevelUp);
    }

    [RelayCommand]
    private void RejectLevelUp(LevelUpRequest? request)
    {
        request ??= ReviewedLevelUp;
        if (request is null)
            return;
        LevelUps.Remove(request);
        OnPropertyChanged(nameof(HasLevelUps));
        if (ReviewedLevelUp == request)
            CloseLevelUp();
        if (request.By != LobbyHost.DmSpeaker)
            Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Channel = request.Character, Text = $"El DM no aprobó todavía la subida de nivel de {request.Character}." });
    }

    // --- Claude's help ------------------------------------------------------------------------------------------------------

    public IReadOnlyList<AssistantTopicOption> AssistantTopics { get; } =
    [
        new(AssistantTopic.Rules, "Reglas", "¿Cómo funciona agarrar a alguien? ¿Qué hace el conjuro Sueño?"),
        new(AssistantTopic.Narrative, "Narración y PNJ", "Describí la entrada a la mina abandonada / ¿Qué le dice el posadero a Lira?"),
        new(AssistantTopic.Summary, "Resumen de la sesión", "Opcional: en qué hacer foco. Lee lo que se dijo en la Mesa."),
        new(AssistantTopic.Image, "Imagen", "Describí qué dibujar: el dragón rojo en su guarida, la ciudad bajo la lluvia..."),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuestionHint))]
    private AssistantTopicOption _selectedTopic;

    public string QuestionHint => SelectedTopic.Hint;

    [ObservableProperty]
    private bool _isAssistantOpen;

    [RelayCommand]
    private void ToggleAssistant() => IsAssistantOpen = !IsAssistantOpen;

    // One overlay at a time over the chat.
    partial void OnIsAssistantOpenChanged(bool value)
    {
        if (!value)
            return;
        IsBoardOpen = false;
        LevelUpEditor = null;
    }

    partial void OnIsBoardOpenChanged(bool value)
    {
        if (!value)
            return;
        IsAssistantOpen = false;
        LevelUpEditor = null;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskCommand))]
    private string _question = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnswer), nameof(IsImageAnswer), nameof(IsSummaryAnswer))]
    private string? _answer;

    public bool HasAnswer => !string.IsNullOrWhiteSpace(Answer);

    /// <summary>The rules Claude cites for the last answer, behind a small button; they never go with the answer to the table.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnswerRules))]
    private IReadOnlyList<RuleReference> _answerRules = [];

    public bool HasAnswerRules => AnswerRules.Count > 0;

    /// <summary>Claude answered: the answer box shows (the DM may empty it to write their own).</summary>
    [ObservableProperty]
    private bool _isAnswered;

    /// <summary>What the last answer was for, so "Repartir" titles it right.</summary>
    private AssistantTopic _answered;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AskCommand))]
    private bool _isAsking;

    [ObservableProperty]
    private string? _assistantStatus;

    /// <summary>The picture the last "Imagen" answer is being drawn into.</summary>
    [ObservableProperty]
    private ChatImageViewModel? _image;

    [ObservableProperty]
    private string _handoutTitle = "";

    public const string Everyone = "Todos";

    /// <summary>Who gets the handout: «Todos», or one character.</summary>
    public IReadOnlyList<string> HandoutTargets => [Everyone, .. Party.Select(p => p.Name)];

    [ObservableProperty]
    private string _handoutTarget = Everyone;

    private bool CanAsk() => !IsAsking && (SelectedTopic.Topic == AssistantTopic.Summary || !string.IsNullOrWhiteSpace(Question));

    partial void OnSelectedTopicChanged(AssistantTopicOption value)
    {
        AskCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsImageTopic));
    }

    /// <summary>The DM is asking for a picture: they may mark it as the board's map.</summary>
    public bool IsImageTopic => SelectedTopic.Topic == AssistantTopic.Image;

    /// <summary>
    /// Asks Claude. It reads the open channel and the channel the DM has open (never the hidden rolls), and only answers the
    /// DM: nothing reaches the players unless the DM uses it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAsk))]
    private async Task AskAsync()
    {
        if (_assistant is null)
        {
            AssistantStatus = "Claude no está listo en esta PC: revisá el motor en Configuración.";
            return;
        }
        var topic = SelectedTopic.Topic;
        Notebook.Save();
        var question = topic != AssistantTopic.Image ? Question.Trim()
            : ImageIsMap ? MapQuestion + Question.Trim() : ImageIsRegion ? RegionQuestion + Question.Trim() : Question.Trim();
        var request = DmAssistantRequest(topic, question, SelectedChannel);
        IsAsking = true;
        AssistantStatus = "Claude está pensando...";
        try
        {
            AssistantPrompt.EnsureAllowed(request);
            var answer = await _assistant(request, CancellationToken.None);
            var (text, rules) = topic == AssistantTopic.Image ? (answer, []) : RulesBlock.Extract(answer);
            _answered = topic;
            AnswerRules = rules;
            Answer = text;
            OnPropertyChanged(nameof(IsImageAnswer));
            OnPropertyChanged(nameof(IsSummaryAnswer));
            IsAnswered = true;
            AssistantStatus = null;
            HandoutTitle = topic == AssistantTopic.Summary ? $"Resumen de la sesión del {DateTime.Now:d/M}" : "Del DM";
            if (topic == AssistantTopic.Image)
                Draw(Answer);
        }
        catch (DmModelException ex)
        {
            AssistantStatus = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            AssistantStatus = $"Claude no pudo contestar: {ex.Message}";
        }
        finally
        {
            IsAsking = false;
        }
    }

    /// <summary>What Claude gets for the DM: the open channel and the one the DM has open (never the hidden rolls), and the notebook.</summary>
    private AssistantRequest DmAssistantRequest(AssistantTopic topic, string question, TableChannelViewModel channel)
    {
        var lines = Campaign.Table.Where(m => !m.DmOnly)
            .Where(m => m.Channel is null || (topic != AssistantTopic.Summary && channel.Shows(m)))
            .Select(m => (m.IsNote ? "" : m.Speaker, m.Text));
        return new AssistantRequest(topic, question, Campaign.Settings.Edition,
            AssistantPrompt.Scene(lines, topic == AssistantTopic.Summary ? 300 : 60), ForDm: true,
            Notebook: topic is AssistantTopic.Image ? "" : _notebookStore?.Describe(Campaign.Id) ?? "");
    }

    private void Draw(string prompt)
    {
        if (_remote is not null)
        {
            _ = DrawRemoteAsync(prompt);
            return;
        }
        if (!_images.IsAvailable)
        {
            AssistantStatus = "Para dibujarla activá las imágenes en Configuración. Mientras, este es el pedido para el motor de imágenes.";
            return;
        }
        var title = Question.Trim();
        Image = _images.Create(new ImageRequest(PictureKind,
            prompt.Length > ImageRequest.MaxPromptLength ? prompt[..ImageRequest.MaxPromptLength] : prompt, title.Length > 60 ? title[..60] : title), live: false);
        if (Image.GenerateCommand.CanExecute(null))
            _ = Image.GenerateCommand.ExecuteAsync(null);
    }

    public bool IsImageAnswer => _answered == AssistantTopic.Image && HasAnswer;

    /// <summary>
    /// The picture the DM asks for is the board's map: the place from straight above, with no one in it, drawn in the map
    /// style, to lay under the board.
    /// </summary>
    [ObservableProperty]
    private bool _imageIsMap;

    partial void OnImageIsMapChanged(bool value)
    {
        if (value)
            ImageIsRegion = false;
    }

    /// <summary>The picture is the party's region map: the land from above, like a travel map, with no one and no writing on it.</summary>
    [ObservableProperty]
    private bool _imageIsRegion;

    partial void OnImageIsRegionChanged(bool value)
    {
        if (value)
            ImageIsMap = false;
    }

    /// <summary>The kind of picture the DM asks Claude for.</summary>
    private ImageKind PictureKind => ImageIsMap ? ImageKind.Map : ImageIsRegion ? ImageKind.Region : ImageKind.Scene;

    /// <summary>What the DM's question becomes for Claude when the picture is a map.</summary>
    public const string MapQuestion = "Un mapa de combate visto desde arriba, sin personas ni criaturas, con el piso, las paredes, las puertas y los objetos en su lugar: ";

    /// <summary>The same for a region map.</summary>
    public const string RegionQuestion = "Un mapa de la región visto desde arriba, como un mapa de viaje, sin personas ni letras, con las costas, los ríos, los bosques, las montañas, los caminos y los pueblos en su lugar: ";

    /// <summary>Claude's picture goes under the board's map (one is needed first).</summary>
    [RelayCommand]
    private void UseImageAsBackground()
    {
        if (!IsImageAnswer)
            return;
        if (Image is not { HasImage: true } drawn)
        {
            AssistantStatus = "La imagen todavía no está: esperá a que termine de dibujarse.";
            return;
        }
        if (BoardEditor.State is null)
        {
            AssistantStatus = "Primero armá el mapa en el tablero; después ponele la imagen de fondo.";
            return;
        }
        BoardEditor.UseBackground(System.IO.Path.GetFileName(drawn.Path));
        AssistantStatus = null;
        IsAssistantOpen = false;
        IsBoardOpen = true;
    }

    /// <summary>A session's summary, which the DM may keep in the notebook's session log.</summary>
    public bool IsSummaryAnswer => _answered == AssistantTopic.Summary && HasAnswer;

    /// <summary>The summary (as the DM left it) goes at the end of the notebook's sessions, under the answer's title.</summary>
    [RelayCommand]
    private void SaveSummary()
    {
        if (!IsSummaryAnswer)
            return;
        var title = HandoutTitle.Trim() is { Length: > 0 } t ? t : $"Sesión del {DateTime.Now:d/M}";
        AssistantStatus = Notebook.AppendSession($"## {title}\n{Answer!.Trim()}")
            ? "Listo: quedó en el cuaderno, en Sesiones."
            : "No hay cuaderno en esta PC para guardarlo.";
    }

    /// <summary>Draws the picture again from the prompt as the DM left it (they can change it first).</summary>
    [RelayCommand]
    private void Redraw()
    {
        if (!IsImageAnswer || IsAsking)
            return;
        AssistantStatus = null;
        Draw(Answer!.Trim());
    }

    /// <summary>The answer goes in the DM's message box, to change it and send it where the DM wants.</summary>
    [RelayCommand]
    private void UseAnswer()
    {
        if (!HasAnswer)
            return;
        // A picture goes with the message alone: the prompt (and what the DM asked for) stays with the DM, who writes the words.
        if (_answered == AssistantTopic.Image)
        {
            if (Image is not { HasImage: true } drawn)
            {
                AssistantStatus = "La imagen todavía no está: esperá a que termine de dibujarse.";
                return;
            }
            AttachedImage = drawn;
            IsAssistantOpen = false;
            return;
        }
        Input = string.IsNullOrWhiteSpace(Input) ? Answer! : Input.TrimEnd() + "\n\n" + Answer;
        IsAssistantOpen = false;
    }

    /// <summary>
    /// The answer (a session's summary, a letter...) goes to every character's story tab, in their app too, and the open
    /// channel says so.
    /// </summary>
    [RelayCommand]
    private void HandOut()
    {
        if (!HasAnswer)
            return;
        var title = HandoutTitle.Trim() is { Length: > 0 } t ? t : "Del DM";
        string? image = null;
        var text = Answer!;
        if (_answered == AssistantTopic.Image)
        {
            if (Image is not { ImagePath: { } path })
            {
                AssistantStatus = "La imagen todavía no está: esperá a que termine de dibujarse.";
                return;
            }
            // The picture is what is handed out, with its title: the prompt stays with the DM.
            image = System.IO.Path.GetFileName(path);
            text = "";
        }
        var to = HandoutTarget is { } target && target != Everyone && SheetOf(target) is { } chosen ? chosen : null;
        var handout = new Handout(title.Length > Handout.MaxTitle ? title[..Handout.MaxTitle] : title,
            text.Length > Handout.MaxText ? text[..Handout.MaxText] : text, to?.Name) { Image = image };
        File(handout);
        var where = to is null ? "la pestaña Historia de cada hoja" : $"la pestaña Historia de la hoja de {to.Name}";
        Post(new TableMessage
        {
            Speaker = "", Kind = TableMessageKind.Note, Handout = handout, Image = image, Channel = to is null || to.IsCompanion ? null : to.Name,
            Text = _answered == AssistantTopic.Summary ? $"📜 {handout.Title}:\n{handout.Text}"
                : to is null ? $"📜 El DM reparte «{handout.Title}». Está en {where}." : $"📜 El DM le da a {to.Name} «{handout.Title}». Está en {where}.",
        });
        AssistantStatus = $"Listo: está en {where}.";
        Audio.Sfx.Play(Audio.SoundEffect.Letter);
    }

    // --- Board --------------------------------------------------------------------------------------------------------------

    /// <summary>The combat board: the DM draws it and runs it; the players see it and move their own token.</summary>
    public DmBoardViewModel BoardEditor { get; }

    [ObservableProperty]
    private bool _isBoardOpen;

    [RelayCommand]
    private void ToggleBoard() => IsBoardOpen = !IsBoardOpen;

    private void OnBoardChanged(Combat.BoardState? state, string? line, bool everyone)
    {
        Campaign.Board = Combat.BoardBlock.Write(state);
        Campaign.BoardShown = BoardEditor.IsShown;
        // The host's table keeps it and shows it to the players, before the line about it.
        _remote?.Queue(new LobbyDmCommand("board", Campaign.Board, Hidden: !BoardEditor.IsShown));
        if (line is not null)
        {
            // While the DM sets the board up alone, its lines are only the DM's.
            Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Text = line, DmOnly = !everyone });
            return;
        }
        Publish();
        _ = SaveAsync();
    }

    public SheetZoomViewModel SheetZoom { get; }

    /// <summary>The card a spell on the sheet opens.</summary>
    public SpellCardsViewModel SpellCards { get; }

    /// <summary>The DM's own notes, kept on this PC.</summary>
    public Notes.NotesViewModel Notes { get; }

    [ObservableProperty]
    private bool _isSheetOpen;

    [RelayCommand]
    private void OpenSheet() => ShowSheet(SelectedMember is not null);

    private void ShowSheet(bool show)
    {
        // Again while it is open: the window comes to the front.
        if (show && IsSheetOpen)
            OnPropertyChanged(nameof(IsSheetOpen));
        IsSheetOpen = show;
    }

    /// <summary>Opens the chosen character's sheet ready to change it right on it.</summary>
    [RelayCommand]
    private void EditSheet()
    {
        OpenSheet();
        if (IsSheetOpen)
            SheetEditor.StartEditingCommand.Execute(null);
    }

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    /// <summary>The DM rolls from any sheet, for a character nobody plays or to check something.</summary>
    [RelayCommand]
    private Task RollFromSheetAsync(SheetRoll? roll)
    {
        // The click only sets the tray up; the DM rolls with «Tirar».
        if (roll is not null)
            Dice.Prepare(roll.Label, roll.Expression);
        return Task.CompletedTask;
    }

    // --- The table ----------------------------------------------------------------------------------------------------------

    /// <summary>Adds a line to the table: kept in the campaign, shown in its channel and published to the players.</summary>
    private void Post(TableMessage message)
    {
        Show(message);
        if (_remote is not null)
        {
            SendLine(message);
            return;
        }
        Publish();
        _ = SaveAsync();
    }

    /// <summary>Keeps a line in this copy of the table and shows it in its channel.</summary>
    private void Show(TableMessage message)
    {
        _sessions.Tick(message.Timestamp);
        Campaign.Table.Add(message);
        foreach (var channel in Channels.Where(c => c.Shows(message)))
        {
            if (channel == SelectedChannel)
                Entries.Add(ToEntry(message) with { Appear = true });
            else
                channel.Unread++;
        }
    }

    /// <summary>The DM kept or deleted a creature or a map of their own.</summary>
    private void SaveLibrary()
    {
        if (_remote is not null)
            _remote.Queue(new LobbyDmCommand("library", System.Text.Json.JsonSerializer.Serialize(new RemoteDmLibrary(Campaign.Creatures, Campaign.Maps), LobbyRpc.Json)));
        else
            _ = SaveAsync();
    }

    /// <summary>Saves one at a time, so two lines in a row never write the same file at once.</summary>
    private async Task SaveAsync()
    {
        if (_save is null)
            return;
        await _saving.WaitAsync();
        try
        {
            await _save(Campaign);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"No pude guardar la campaña: {ex.Message}. Se guarda con la próxima línea.";
        }
        finally
        {
            _saving.Release();
        }
    }

    /// <summary>The latest lines and the sheets, as each player may see them; <see cref="LobbyHost.View"/> filters the private ones.</summary>
    private void Publish()
    {
        if (Table is not { } table)
            return;
        var entries = Campaign.Table.Where(m => !m.DmOnly).TakeLast(LobbySnapshot.MaxEntries).Select(m => new LobbyEntry(
            m.FromDm ? "dm" : m.IsNote ? "system" : "player", m.Text,
            m.IsNote ? null : m.Speaker, m.Channel, m.WhisperFrom, m.WhisperTo, m.Image)).ToList();
        var sheets = new Dictionary<string, LobbySheet>(StringComparer.OrdinalIgnoreCase);
        var characters = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in Party.Where(p => !p.IsCompanion))
        {
            sheets[sheet.Name] = LobbySheet.From(sheet);
            characters[sheet.Name] = sheet.Character;
        }
        var board = BoardEditor.IsShown ? BoardEditor.State : null;
        // What the DM covered with fog never leaves this PC.
        table.Publish(new LobbySnapshot(entries, sheets, false, null, characters,
            LobbyBoard.From(board, hideOthers: true, fog: board is null ? null : Combat.FogOfWar.Manual(board), portraits: BoardEditor.Board.FindPortrait),
            Region: RegionForPlayers()));
        PublishDm(table);
    }

    /// <summary>The characters the players can take: all but the DM's own companions.</summary>
    private List<LobbySeat> Seats() => Party.Where(p => !p.IsCompanion).Select(p => new LobbySeat(p.Name, p.Subtitle)).ToList();

    /// <summary>Puts this campaign on the open room: the players sit with the characters they made for it or pick a free one.</summary>
    private void AttachRoom(IReadOnlyDictionary<string, string>? assigned)
    {
        _roomHost = Lobby?.Host is { IsRoom: true, IsOpen: true } host ? host : null;
        if (_roomHost is null)
            return;
        // The pictures the DM shares reach the joined players from this campaign's folder.
        _roomHost.ImageFolder = () => _images.Folder;
        _roomHost.PortraitSaver = (seat, bytes) => _images.SaveOwnPortraitFor(Campaign.Party.Select(c => c.Name).ToList(), seat, bytes);
        // The DM plays no character: there is no seat to pick for the host.
        Lobby!.UseSeats([], null);
        var level = Party.Where(p => !p.IsCompanion).Select(p => p.Character.Level).DefaultIfEmpty(Campaign.Settings.StartingLevel).Max();
        _roomHost.AttachCampaign(this, Campaign.Settings with { StartingLevel = level }, Seats(), null, assigned,
            Campaign.Party.Select(c => c.Name).ToList());
        TakeEvents();
        Publish();
    }

    private void OnRoomChanged()
    {
        if (Lobby?.Host is { IsOpen: true } host && host != _roomHost)
            AttachRoom(null);
        TakeEvents();
        // A player may have brought a portrait for their character.
        if (_images.ShowOwnPortraits(Party))
        {
            BoardEditor.Board.RefreshPictures();
            Publish();
        }
        ShowRolls(Table?.Rolls);
        OnPropertyChanged(nameof(Players));
        OnPropertyChanged(nameof(People));
        OnPropertyChanged(nameof(HasPeople));
        OnPropertyChanged(nameof(HasPlayers));
        SeatNewPlayers();
        FollowRemoteDm();
    }

    private void TakeEvents()
    {
        if (Table is not { } table)
            return;
        var queued = false;
        var events = table.TakeTableEvents();
        // A player wrote, rolled or asked for something while the DM looks elsewhere: the app blinks in the taskbar.
        if (events.Count > 0 && table.RemoteDmId is null)
            Audio.Attention.Request(events.Any(e => e.Kind is TableMessageKind.Sheet or TableMessageKind.LevelUpRequest)
                ? Audio.AttentionReason.PlayerRequest : Audio.AttentionReason.Message);
        foreach (var message in events)
        {
            // While someone else runs the game, the players' requests wait for their app, which approves them.
            if (table.RemoteDmId is not null && message.Kind is TableMessageKind.Sheet or TableMessageKind.Move or TableMessageKind.LevelUpRequest)
            {
                QueueForDm(message);
                queued = true;
                continue;
            }
            HandleEvent(message);
        }
        if (queued)
            PublishDm(table);
    }

    /// <summary>What a player's event does at the table: a request for the DM, a move on the board, or a line.</summary>
    private void HandleEvent(TableMessage message)
    {
        // A request the host's table already announced before handing over the role.
        var announced = message.DmOnly;
        switch (message.Kind)
        {
            case TableMessageKind.Sheet when message.Sheet is { } change:
                AskSheetChange(change, message.Speaker, announce: !announced);
                break;
            case TableMessageKind.Move when message.Channel is { } character:
                var (line, refusal) = BoardEditor.PlayerMove(character, message.Text);
                Post(new TableMessage
                {
                    Speaker = "", Kind = TableMessageKind.Note, Channel = refusal is null ? null : character,
                    Text = refusal is null ? line! : $"No se pudo mover a {character}: {refusal}",
                });
                break;
            case TableMessageKind.LevelUpRequest when message.Channel is { } asker:
                if (!announced)
                    Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Channel = asker, Text = $"{message.Speaker} pide subir de nivel." });
                AskLevelUp(asker, message.Speaker, message.LevelUpChoice);
                break;
            case TableMessageKind.Sheet or TableMessageKind.Move or TableMessageKind.LevelUpRequest or TableMessageKind.LevelUp:
                break;
            default:
                Post(message);
                break;
        }
    }

    /// <summary>Characters made in the room by players who found no free one: they join the party and get their channel.</summary>
    private void SeatNewPlayers()
    {
        if (_seating || Table is not { } room)
            return;
        var submissions = room.Submissions;
        if (submissions.Count == 0)
            return;
        _seating = true;
        try
        {
            foreach (var (participantId, player, character) in submissions)
            {
                if (Campaign.Party.Any(c => string.Equals(c.Name, character.Name, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var sheet = new CharacterSheetViewModel(character);
                if (!room.SeatNewCharacter(participantId, new LobbySeat(character.Name, sheet.Subtitle)))
                    continue;
                Campaign.Party.Add(character);
                Party.Add(sheet);
                Channels.Add(new TableChannelViewModel(character.Name, character.Name));
                Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Text = $"{player} se suma con un personaje nuevo: {character.Name} ({sheet.Subtitle})." });
            }
            OnPropertyChanged(nameof(HasParty));
            OnPropertyChanged(nameof(HandoutTargets));
            SelectedMember ??= Party.FirstOrDefault();
            TakeEvents();
            Publish();
        }
        finally
        {
            _seating = false;
        }
    }

    /// <summary>Leaving the campaign: the notes are saved, and the room waits for the next campaign.</summary>
    public async Task LeaveAsync()
    {
        _typing.Stop();
        await StopHostPlayerAsync();
        if (Table is { } table)
        {
            table.DmHandler = null;
            table.SetRemoteDm(null);
        }
        Notebook.Save();
        Notes.Flush();
        if (Lobby is not null)
        {
            Lobby.Changed -= OnRoomChanged;
            Lobby.TypingChanged -= OnTypingChanged;
            Lobby.DmRoleGiver = null;
            if (Table is { } room)
            {
                Lobby.UseSeats([], null);
                room.DetachCampaign(this);
                room.PortraitSaver = null;
                room.ImageFolder = null;
            }
        }
        await _saving.WaitAsync();
        _saving.Release();
    }
}
