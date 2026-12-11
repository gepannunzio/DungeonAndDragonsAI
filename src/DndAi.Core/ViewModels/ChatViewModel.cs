using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Ambience;
using DndAi.Core.Audio;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Images;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

public enum ChatAuthor
{
    Player,
    DungeonMaster,
    System,
}

public sealed record ChatEntry(ChatAuthor Author, string Text)
{
    /// <summary>A picture the DM asked for with this reply.</summary>
    public ChatImageViewModel? Image { get; init; }

    public bool HasText => Text.Length > 0;

    /// <summary>The rules Claude says it applied in this reply, behind a small button.</summary>
    public IReadOnlyList<RuleReference> Rules { get; init; } = [];

    public bool HasRules => Rules.Count > 0;

    /// <summary>
    /// A new entry that fades in when it shows up (with the visual effects on). Replayed entries don't, and neither does a
    /// reply that was already on screen while the DM wrote it.
    /// </summary>
    public bool Appear { get; init; }

    /// <summary>Who wrote it, at a table a person runs ("DM", "Lira (Ana)"); null shows the usual label.</summary>
    public string? Speaker { get; init; }

    /// <summary>A mark next to the author, such as "privado" for a private channel or "oculta" for the DM's hidden roll.</summary>
    public string? Tag { get; init; }

    public bool HasTag => Tag is not null;

    public bool HasSpeaker => Speaker is { Length: > 0 };

    public string AuthorLabel => Speaker is { Length: > 0 } speaker ? speaker : Author switch
    {
        ChatAuthor.Player => "Vos",
        ChatAuthor.DungeonMaster => "DM",
        _ => "Aviso",
    };
}

public sealed partial class ChatViewModel : ObservableObject, ISheetHost, IImmersivePage, ISpellCardsHost
{
    private readonly IDungeonMasterFactory _dmFactory;
    private readonly Func<Settings.AppSettings> _settings;
    private string? _pendingInput;
    private readonly bool _inRoom;
    private LobbyHost? _roomHost;
    private readonly Func<Campaign, Task>? _save;
    private bool _seating;

    /// <summary>What the DM has to read about characters that joined during play, until a turn gets through.</summary>
    private readonly List<string> _introductions = [];

    /// <param name="narrator">Reads new DM replies aloud; none keeps the chat silent.</param>
    /// <param name="images">Draws the pictures the DM asks for; none shows only their captions.</param>
    /// <param name="ambience">Plays the music for the mood the DM sets; none only remembers the mood.</param>
    /// <param name="room">The online room opened before the campaign; the campaign uses it instead of a lobby of its own.</param>
    /// <param name="roomSeats">Who in the room plays which character, by participant id, for a campaign just made in it.</param>
    /// <param name="save">Saves the campaign when a player of the room joins with a new character.</param>
    public ChatViewModel(Campaign campaign, IDungeonMasterFactory dmFactory, DiceRoller? roller = null, Func<TimeSpan, Task>? delay = null,
        NarratorViewModel? narrator = null, ImageStudio? images = null,
        LobbyServerFactory? lobbyServers = null, LobbyRelayFactory? lobbyRelays = null, Notes.NotesStore? notes = null,
        LobbyViewModel? room = null, IReadOnlyDictionary<string, string>? roomSeats = null, Func<Campaign, Task>? save = null,
        AmbienceViewModel? ambience = null, SheetZoomViewModel? sheetZoom = null, Notebook.NotebookStore? notebook = null,
        Func<Settings.AppSettings>? settings = null, Action<Settings.AppSettings>? saveSettings = null)
    {
        _settings = settings ?? (() => new Settings.AppSettings());
        _saveSettings = saveSettings;
        _suggestActions = _settings().SuggestActions;
        _notebookStore = notebook;
        Notebook = new NotebookViewModel(notebook, campaign);
        SheetZoom = sheetZoom ?? new SheetZoomViewModel();
        SpellCards = new SpellCardsViewModel { Edition = campaign.Settings.Edition };
        _save = save;
        Notes = new Notes.NotesViewModel(notes, Core.Notes.NotesStore.CampaignKey(campaign.Id));
        Campaign = campaign;
        Narrator = narrator ?? new NarratorViewModel(null, () => new Settings.AppSettings());
        // Each character who speaks gets a voice of their own.
        Narrator.Cast = Cast;
        Images = images ?? ImageStudio.None;
        Ambience = ambience ?? new AmbienceViewModel(null, null, null);
        // The music plays softer while the DM speaks.
        Ambience.Follow(Narrator);
        _dmFactory = dmFactory;
        _roller = roller ??= new DiceRoller();
        Dice = new DiceTrayViewModel(roller, AppendToInput, delay);
        Immersive = new ImmersiveViewModel(Dice);
        // The sheets start as the party was made; replaying the DM's replies below brings them to where the game is.
        Party = new(campaign.Party.Select(c => new CharacterSheetViewModel(c)));
        _selectedMember = Party.FirstOrDefault(p => !p.IsCompanion) ?? Party.FirstOrDefault();
        // Fog of war: the party sees what its characters see on the board Claude runs (a setting turns it off).
        Board = new CombatBoardViewModel(IsPlayers, SetMoveLine)
        {
            FindPicture = Images.PathOf, FogMode = _settings().BoardFog ? Combat.BoardFogMode.Sight : Combat.BoardFogMode.None,
            // A token wears the portrait with its name: the character's own, or one the DM drew (an enemy's too).
            FindPortrait = Images.TokenPortrait,
        };
        Region.FindPicture = Images.PathOf;
        // The sessions are counted on the way, for the sheets' history: a long pause, or the players ending one.
        var ending = false;
        for (var i = 0; i < campaign.Transcript.Count; i++)
        {
            // Level ups made in the app go back in where they were made.
            ReplayLevelUps(i);
            var message = campaign.Transcript[i];
            _sessions.Tick(message.Timestamp);
            if (message.Hidden)
                continue;
            if (message.Role == MessageRole.User)
            {
                Suggestions = [];
                if (message.DisplayText.Length > 0)
                    Entries.Add(new ChatEntry(ChatAuthor.Player, message.DisplayText));
                ending = message.ModelText.Contains(EndSessionNote, StringComparison.Ordinal);
            }
            else
            {
                AddNarration(message.DisplayText);
                if (ending && message.DisplayText.Length > 0)
                {
                    _sessions.Close();
                    ending = false;
                }
            }
        }
        ReplayLevelUps(campaign.Transcript.Count);
        // The music of the mood the game was left in.
        _ = Ambience.SetMoodAsync(_mood);
        foreach (var sheet in Party)
            HookOwnPortrait(sheet);

        // The host keeps one of the characters the player controls and the others can take the rest; the DM's companions stay with the DM.
        var seats = Seats();
        _inRoom = room is not null;
        Lobby = room ?? new LobbyViewModel(
            hostSeat => new LobbyHost(Title, seats, roller: roller, hostSeat: hostSeat),
            lobbyServers, relays: lobbyRelays, seats: seats.Select(s => s.Name).ToList());
        Lobby.Changed += OnLobbyChanged;
        Lobby.TypingChanged += OnTypingChanged;
        _typing = new TypingSignal((on, channel) =>
        {
            Table?.HostTyping(on, channel);
            return Task.CompletedTask;
        });
        Entries.CollectionChanged += (_, _) => PublishToLobby();
        Board.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CombatBoardViewModel.State))
                PublishToLobby();
        };
        // The host's own rolls show in their dice tray; the others see them in their roll feed.
        RollFeed = new RollFeedViewModel(delay, roller, skip: r => r.Roller == HostRollerName());
        Dice.Rolled += (roll, label) =>
        {
            History.AddOwn(roll, label);
            Table?.RecordHostRoll(roll, label);
        };
        if (room is not null)
        {
            room.UseSeats(seats.Select(s => s.Name).ToList(), null);
            AttachRoom(roomSeats);
        }
        UpdateVisibleParty();
        RefreshLevelUps();
        ShowRecap();
        ShowCover(delay ?? (t => Task.Delay(t)));
    }

    /// <summary>The characters the players can take: the ones the player controls; the DM's companions stay with the DM.</summary>
    private List<LobbySeat> Seats() => Party.Where(p => !p.IsCompanion).Select(p => new LobbySeat(p.Name, p.Subtitle)).ToList();

    /// <summary>
    /// Puts this campaign on the open room: the participants sit with the characters they made for it (<paramref name="assigned"/>)
    /// or pick one of the free ones, and make a new one when none is left.
    /// </summary>
    private void AttachRoom(IReadOnlyDictionary<string, string>? assigned)
    {
        _roomHost = Lobby.Host is { IsRoom: true, IsOpen: true } host ? host : null;
        if (_roomHost is null)
            return;
        var seats = Seats();
        // The host picks their own character among the ones nobody made for themselves; with only one, it is theirs.
        var candidates = seats.Where(s => assigned?.Values.Contains(s.Name, StringComparer.OrdinalIgnoreCase) != true).ToList();
        var hostSeat = _hostSeatChosen ? candidates.FirstOrDefault(s => s.Name == Lobby.HostSeat) : null;
        hostSeat ??= candidates.Count == 1 ? candidates[0] : null;
        NeedsHostSeat = hostSeat is null && candidates.Count > 1;
        Lobby.UseSeats(seats.Select(s => s.Name).ToList(), hostSeat?.Name);
        // A character made to join a saved campaign starts at the party's level, not the campaign's first one.
        var level = Party.Where(p => !p.IsCompanion).Select(p => p.Character.Level).DefaultIfEmpty(Campaign.Settings.StartingLevel).Max();
        _roomHost.AttachCampaign(this, Campaign.Settings with { StartingLevel = level }, seats, hostSeat?.Name, assigned,
            Campaign.Party.Select(c => c.Name).ToList());
    }

    private bool _hostSeatChosen;

    /// <summary>
    /// A campaign opened in the room with more than one character the host could play: the host picks theirs first, like any
    /// other player, from the ones no one else took. Until then the others can take any of them.
    /// </summary>
    [ObservableProperty]
    private bool _needsHostSeat;

    /// <summary>The characters the host can still pick: the players' ones that no participant took.</summary>
    public IReadOnlyList<LobbySeat> HostSeatOptions
    {
        get
        {
            var taken = Table?.TakenSeats ?? [];
            return Seats().Where(s => !taken.Contains(s.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        }
    }

    [RelayCommand]
    private void ChooseHostSeat(LobbySeat? seat)
    {
        if (seat is null || Table is not { IsRoom: true } room)
            return;
        if (!room.SetHostSeat(seat.Name))
        {
            Status = $"A {seat.Name} lo acaba de elegir otro jugador. Elegí otro.";
            OnPropertyChanged(nameof(HostSeatOptions));
            return;
        }
        _hostSeatChosen = true;
        NeedsHostSeat = false;
        Status = null;
        Lobby.UseSeats(Seats().Select(s => s.Name).ToList(), seat.Name);
        OnLobbyChanged();
    }

    /// <summary>Every character was taken while the host was choosing: the host goes on without one.</summary>
    [RelayCommand]
    private void PlayWithoutSeat() => NeedsHostSeat = false;

    /// <summary>Nobody is at this campaign's own lobby and nothing would be lost by opening the campaign again in the room.</summary>
    public bool CanMoveToRoom => !_inRoom && !Lobby.IsOpen && !IsBusy && !CanRetry;

    /// <summary>The table the participants sit at: this campaign's lobby, or the room while this campaign has it.</summary>
    private LobbyHost? Table => Lobby?.Host is { } host && (!host.IsRoom || host.IsOwnedBy(this)) ? host : null;

    /// <summary>The player's own notes on the back of the sheet, kept on this PC.</summary>
    public Notes.NotesViewModel Notes { get; }

    /// <summary>Leaving the campaign: the notes are saved and the lobby closes. The room stays open and waits for the next campaign.</summary>
    public Task LeaveAsync()
    {
        Notes.Flush();
        Ambience.Stop();
        _typing.Stop();
        Lobby.TypingChanged -= OnTypingChanged;
        if (!_inRoom)
            return Lobby.CloseAsync();
        Lobby.Changed -= OnLobbyChanged;
        if (Table is { } room)
        {
            Lobby.UseSeats([], null);
            room.DetachCampaign(this);
            room.PortraitSaver = null;
            room.ImageFolder = null;
        }
        return Task.CompletedTask;
    }

    /// <summary>The rolls the other players make, shown as they happen.</summary>
    public RollFeedViewModel RollFeed { get; }

    /// <summary>The rolls of this session: the player's own and the table's.</summary>
    public RollHistoryViewModel History { get; } = new();

    private string HostRollerName() => Table?.HostSeat is { } seat ? $"{seat} (anfitrión)" : "Anfitrión";

    /// <summary>The table other players join from their browsers.</summary>
    public LobbyViewModel Lobby { get; }

    /// <summary>The turn last started for the lobby's messages, so tests can wait for it.</summary>
    internal Task LobbyTurn { get; private set; } = Task.CompletedTask;

    private void OnLobbyChanged()
    {
        // The room opened again while this campaign is open: it follows this campaign.
        if (_inRoom && Lobby.Host != _roomHost && Lobby.Host is { IsOpen: true })
            AttachRoom(null);
        OnPropertyChanged(nameof(InputPrompt));
        OnPropertyChanged(nameof(HostSeatOptions));
        OnPropertyChanged(nameof(CanSuggest));
        OnPropertyChanged(nameof(TypingLine));
        if (Table?.HostSeat is not null)
        {
            _hostSeatChosen = true;
            NeedsHostSeat = false;
        }
        UpdateVisibleParty();
        Board.RecheckControl();
        // A joined player may have brought a portrait for their character.
        if (Images.ShowOwnPortraits(Party))
            Board.RefreshPictures();
        if (Table is { } table)
        {
            if (!ReferenceEquals(Images, ImageStudio.None))
            {
                table.ImageFolder = () => Images.Folder;
                table.PortraitSaver = (seat, bytes) => Images.SaveOwnPortraitFor(Campaign.Party.Select(c => c.Name).ToList(), seat, bytes);
            }
            RollFeed.Show(table.Rolls);
            // The host's own rolls are already in the history, from the tray.
            var host = HostRollerName();
            History.AddTable(table.Rolls.Where(r => r.Roller != host).ToList(), _ => false);
        }
        else
            RollFeed.Reset();
        if (Table is { } open)
            TakeTableLevelUps(open);
        RefreshLevelUps();
        PublishToLobby();
        _ = SeatNewPlayersThenSendAsync();
    }

    private async Task SeatNewPlayersThenSendAsync()
    {
        await SeatNewPlayersAsync();
        SendLobbyMessages();
    }

    /// <summary>
    /// Characters made in the room by players who found no free character in this saved campaign: they join the party (the
    /// campaign keeps them), their player takes them, and the DM reads their sheet with the next message.
    /// </summary>
    private async Task SeatNewPlayersAsync()
    {
        if (_seating || IsBusy || !_inRoom || Table is not { } room)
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
                HookOwnPortrait(sheet);
                if (!room.SeatNewCharacter(participantId, new LobbySeat(character.Name, sheet.Subtitle)))
                    continue;
                Campaign.Party.Add(character);
                Party.Add(sheet);
                _introductions.Add(
                    $"[App note, not written by the player: a new player character joins the party now, played by {player}. " +
                    "Bring them into the story soon, in a way that fits the scene, and treat them as one of the player characters from now on. Their sheet:]\n" +
                    SystemPromptBuilder.DescribeCharacter(character));
                Entries.Add(new ChatEntry(ChatAuthor.System, $"{player} se suma con un personaje nuevo: {character.Name} ({sheet.Subtitle}). El DM lo conoce con el próximo mensaje."));
            }
            Lobby.UseSeats(Seats().Select(s => s.Name).ToList(), room.HostSeat);
            UpdateVisibleParty();
            OnPropertyChanged(nameof(HasParty));
            OnPropertyChanged(nameof(InputPrompt));
            PublishToLobby();
            if (_save is not null)
                await _save(Campaign);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"No pude guardar la campaña con el personaje nuevo: {ex.Message}. Se guarda con el próximo turno.";
        }
        finally
        {
            _seating = false;
        }
    }

    /// <summary>
    /// Sends what the participants queued once the DM is free. A failed turn waits for the host's retry instead,
    /// so the failed message is not dropped by the next one.
    /// </summary>
    private void SendLobbyMessages()
    {
        if (IsBusy || CanRetry || _seating || !Campaign.HasStarted || Table is not { HasQueued: true } host)
            return;
        if (host.TakeBatch() is { } batch)
            LobbyTurn = RunAsync((dm, live) => Send(dm, batch, live), echo: batch);
    }

    private void PublishToLobby() => Table?.Publish(LobbySnapshot.From(this));

    partial void OnStatusChanged(string? value) => PublishToLobby();

    /// <summary>The DM tracks hit points on the board, so a party token's hit points update its sheet.</summary>
    private void SyncHitPoints()
    {
        if (Board.State is not { } state)
            return;
        foreach (var sheet in Party)
        {
            var token = state.Tokens.FirstOrDefault(t => t.Side == TokenSide.Party
                && (string.Equals(t.Name, sheet.Name, StringComparison.OrdinalIgnoreCase) || t.Id == BoardBlock.Slug(sheet.Name)));
            if (token?.HitPoints is { } hp && token.MaxHitPoints == sheet.MaxHitPoints)
                sheet.SetHitPoints(hp);
        }
    }

    private readonly Notebook.NotebookStore? _notebookStore;

    /// <summary>The campaign's notebook and the DM's skills, shown over the chat.</summary>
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
    private void CloseNotebook() => IsNotebookOpen = false;

    /// <summary>How big the full sheet is drawn.</summary>
    public SheetZoomViewModel SheetZoom { get; }

    /// <summary>The card a spell on the sheet opens.</summary>
    public SpellCardsViewModel SpellCards { get; }

    /// <summary>The full paper sheet, shown over the chat.</summary>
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

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    public CombatBoardViewModel Board { get; }

    /// <summary>
    /// Shows a DM reply without its board, sheet, image and ambience blocks, updates the board, the sheets and the music from
    /// them, and puts the picture it asks for under it. <paramref name="live"/> is a reply that just came in, whose picture may be drawn now.
    /// </summary>
    private string AddNarration(string text, bool live = false)
    {
        // A live reply is said now; a replayed one at its message's time, which the replay already counted.
        if (live)
            _sessions.Tick(DateTimeOffset.UtcNow);
        // The sheets as they were, for their history.
        var before = Party.Select(p => (Sheet: p, p.Character)).ToList();
        // Who of the player's characters was standing before this reply, to mark the ones it leaves at 0 hit points.
        var standing = live ? MyCharacters().Where(c => c.MaxHitPoints > 0 && c.HitPoints > 0).ToList() : [];
        var (withoutBoard, update) = BoardBlock.Extract(text, Board.State);
        if (update is not null)
        {
            var wasFighting = Board.State is not null;
            Board.Apply(update, live: live);
            // The fight's map picture goes with it; a fight that starts takes the one drawn just before it.
            if (update.Ended)
                _boardMap = null;
            else if (!wasFighting)
                ShowBoardMap();
            SyncHitPoints();
            // Hit points the board changed went in the fight.
            foreach (var (sheet, was) in before)
                sheet.Remember(was, FightReason, _sessions.Number, _sessions.Last);
            OnPropertyChanged(nameof(InputPrompt));
            // A fight just started: drums (replayed replies stay quiet).
            if (live && !wasFighting && Board.State is not null)
                Sfx.Play(SoundEffect.CombatStart);
        }
        var (withoutSheets, changes) = SheetBlock.Extract(withoutBoard);
        var (withoutPictures, pictures) = ImageBlock.Extract(withoutSheets);
        var (withoutMusic, mood) = AmbienceBlock.Extract(withoutPictures);
        var (withoutHandouts, handouts) = HandoutBlock.Extract(withoutMusic);
        var withoutStory = TakeStoryBlocks(withoutHandouts, live);
        var (withoutNotes, notes) = Core.Notebook.NotebookBlock.Extract(withoutStory);
        var (narration, rules) = RulesBlock.Extract(withoutNotes);
        // Replayed replies only hide their notebook blocks: the files already hold them.
        if (live && notes.Count > 0 && _notebookStore is { } store)
        {
            try
            {
                foreach (var note in notes)
                    store.Apply(Campaign.Id, note);
                Notebook.Refresh();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Entries.Add(new ChatEntry(ChatAuthor.System, $"No pude guardar el cuaderno de la campaña: {e.Message}"));
            }
        }
        if (mood is not null)
        {
            _mood = mood;
            // Replayed replies only remember it; the constructor plays the last one.
            if (live)
                _ = Ambience.SetMoodAsync(mood);
        }
        foreach (var change in changes)
        {
            if (Party.FirstOrDefault(p => SheetBlock.IsFor(change, p.Character)) is { } sheet)
            {
                var was = sheet.Character;
                sheet.Update(change.ApplyTo(was));
                sheet.Remember(was, change.WhyText, _sessions.Number, _sessions.Last);
                if (change.LevelUp)
                    GrantMilestone(sheet);
            }
        }
        if (changes.Count > 0)
            RefreshLevelUps();
        // Older campaigns' DMs never send awaiting_roll, so a reply that asks for a roll counts too.
        if (Board.State is not null && !(update?.State?.AwaitingRoll ?? false))
            Board.SetAwaitingRoll(RollRequest.IsAsking(narration));
        var images = pictures.Select(p => Images.Create(p, live)).ToList();
        foreach (var portrait in images.Where(i => i.Request.Name is not null))
        {
            // A picture the player brought stays the character's portrait.
            if (Party.FirstOrDefault(p => SheetBlock.IsFor(new SheetChange(portrait.Request.Name!), p.Character)) is { } sheet
                && Images.OwnPortraitOf(sheet.Character.Name) is null)
                sheet.Portrait = portrait;
        }
        foreach (var image in images)
        {
            WatchScene(image);
            WatchPortrait(image);
        }
        if (images.LastOrDefault(i => i.Request.Kind == ImageKind.Map) is { } map)
            UseBoardMap(map);
        TakeRegion(images, live);
        if (narration.Length > 0 || images.Count > 0)
            Entries.Add(new ChatEntry(ChatAuthor.DungeonMaster, narration) { Image = images.FirstOrDefault(), Rules = rules, Appear = live && !_liveShown });
        // More pictures in the same reply (the party's portraits, say) get their own entries, with no text.
        foreach (var extra in images.Skip(1))
            Entries.Add(new ChatEntry(ChatAuthor.DungeonMaster, "") { Image = extra, Appear = live });
        foreach (var handout in handouts)
        {
            var holders = GiveHandout(handout);
            // A live one for this player's own character comes sealed over the chat (another player's goes to their app).
            if (live && holders.Count > 0 && (handout.IsForEveryone || holders.Intersect(MyCharacters()).Any()))
                Letters.Arrive(handout);
        }
        if (live && handouts.Count > 0)
            Sfx.Play(SoundEffect.Letter);
        if (live)
        {
            if (standing.Where(c => c.HitPoints <= 0).Select(c => c.Name).ToList() is { Count: > 0 } fallen)
                Drama.Show(DramaMoment.Fall(fallen));
            if (mood?.Id == "victory")
                Drama.Show(DramaMoment.Victory);
        }
        UpdateDying();
        return narration;
    }

    /// <summary>The dramatic moments over the chat: a fall to 0 hit points, a level up, the victory music.</summary>
    public DramaViewModel Drama { get; } = new();

    /// <summary>The faint red at the screen's edges while one of the player's characters is at 0 hit points.</summary>
    private void UpdateDying() =>
        Drama.SetDying(MyCharacters().Where(c => c.MaxHitPoints > 0 && c.HitPoints <= 0).Select(c => c.Name));

    /// <summary>Something written the DM just gave this player's character, sealed over the chat until it is read.</summary>
    public LetterTrayViewModel Letters { get; } = new();

    /// <summary>
    /// Files something written the DM gave in the story of who got it, and says so in the chat. Campaigns without sheets,
    /// or a name the party does not have, get the text in the chat instead, so nothing the DM wrote is lost.
    /// </summary>
    private List<CharacterSheetViewModel> GiveHandout(Handout handout)
    {
        var holders = Party.Where(p => handout.IsFor(p.Character)).ToList();
        foreach (var sheet in holders)
            sheet.AddHandout(handout);
        Entries.Add(holders.Count == 0
            ? new ChatEntry(ChatAuthor.System, $"📜 {handout.Title}\n{handout.Text}")
            : new ChatEntry(ChatAuthor.System, handout.IsForEveryone
                ? $"📜 El grupo recibe «{handout.Title}». Está en la Historia de cada hoja."
                : $"📜 {holders[0].Name} recibe «{handout.Title}». Está en la Historia de su hoja."));
        return holders;
    }

    /// <summary>The DM's pictures.</summary>
    public ImageStudio Images { get; }

    /// <summary>The DM's voice.</summary>
    public NarratorViewModel Narrator { get; }

    /// <summary>The scene's music.</summary>
    public AmbienceViewModel Ambience { get; }

    /// <summary>The mood the DM set last, which the players at the table hear too.</summary>
    public AmbienceMood? Mood => _mood;

    private AmbienceMood? _mood;

    /// <summary>
    /// The player moves the characters they control; campaigns without sheets let them move the whole party. With the table
    /// open the host is one more player and moves only their own character.
    /// </summary>
    private bool IsPlayers(BoardToken token)
    {
        if (Campaign.Party.Count == 0)
            return token.Side == TokenSide.Party;
        return MyCharacters().Any(c => BoardBlock.IsFor(token, c.Name));
    }

    /// <summary>
    /// The sheet shows the picture the player brought, if any, and lets the host bring one for the characters they play
    /// (only their own while the table is open). Claude draws that character in scenes from it.
    /// </summary>
    private void HookOwnPortrait(CharacterSheetViewModel sheet)
    {
        Images.ShowOwnPortraits([sheet]);
        if (ReferenceEquals(Images, ImageStudio.None))
            return;
        sheet.OwnPortraitChooser = path =>
        {
            if (sheet.IsCompanion || (Table is not null && !MyCharacters().Contains(sheet)))
                return Task.FromResult<string?>("Solo podés cambiar el retrato de tu personaje.");
            sheet.Portrait = Images.SetOwnPortrait(sheet.Character.Name, Core.Images.ImageFiles.Read(path));
            Board.RefreshPictures();
            PublishToLobby();
            return Task.FromResult<string?>(null);
        };
    }

    /// <summary>
    /// The characters this player plays: the ones they control, or only their own character while the table is open to
    /// other players (the DM runs the ones nobody took, and the others play theirs).
    /// </summary>
    private List<CharacterSheetViewModel> MyCharacters() => Table is { } table
        ? Party.Where(p => !p.IsCompanion && string.Equals(p.Name, table.HostSeat, StringComparison.OrdinalIgnoreCase)).ToList()
        : Party.Where(p => !p.IsCompanion).ToList();

    /// <summary>
    /// The sheets this player can look at: the whole party, or only their own character while the table is open, as any
    /// other player at it.
    /// </summary>
    public ObservableCollection<CharacterSheetViewModel> VisibleParty { get; } = [];

    /// <summary>Whether the host plays only their own character because the table is open.</summary>
    public bool IsAtOpenTable => Table is not null;

    private void UpdateVisibleParty()
    {
        var visible = Table is null ? Party.ToList() : MyCharacters();
        if (!visible.SequenceEqual(VisibleParty))
        {
            VisibleParty.Clear();
            foreach (var sheet in visible)
                VisibleParty.Add(sheet);
        }
        if (SelectedMember is null || !VisibleParty.Contains(SelectedMember))
            SelectedMember = VisibleParty.FirstOrDefault(p => !p.IsCompanion) ?? VisibleParty.FirstOrDefault();
        if (SelectedMember is null)
            IsSheetOpen = false;
        OnPropertyChanged(nameof(IsAtOpenTable));
    }

    /// <summary>Writes a token's move into the message, replacing the line of an earlier drag of the same token.</summary>
    private void SetMoveLine(string line, string? previous) => Input = CombatBoardViewModel.WithMoveLine(Input, line, previous);

    public Campaign Campaign { get; }

    public string Title => Campaign.Settings.Name;

    /// <summary>
    /// A new name from the campaign list, while the campaign is open, so its next save keeps it. Only the name shown in the
    /// app changes: the DM's conversation stays as it is.
    /// </summary>
    public void Rename(string name)
    {
        Campaign.Settings = Campaign.Settings with { Name = name };
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(RecapTitle));
    }

    /// <summary>The line under the title: "Oscura · Corta · Nivel 1".</summary>
    public string Details
    {
        get
        {
            var s = Campaign.Settings;
            var tone = s.Tone switch { CampaignTone.Dark => "Oscura", CampaignTone.Heroic => "Heroica", _ => "Liviana" };
            var length = s.Length switch { CampaignLength.OneShot => "One-shot", CampaignLength.Short => "Corta", CampaignLength.Medium => "Media", _ => "Larga" };
            return $"{tone} · {length} · Nivel {s.StartingLevel}";
        }
    }

    public ObservableCollection<ChatEntry> Entries { get; } = [];

    private TranscriptWindow? _transcript;

    /// <summary>The end of the transcript, which is what the screen draws; older messages come in with «Ver anteriores».</summary>
    public TranscriptWindow Transcript => _transcript ??= new TranscriptWindow(Entries);

    private ChatSearchViewModel? _search;

    /// <summary>Searching the transcript (Ctrl+F).</summary>
    public ChatSearchViewModel Search => _search ??= new ChatSearchViewModel(Entries, Transcript);

    public DiceTrayViewModel Dice { get; }

    /// <summary>F11: only the story, the board and the input box, with the sheet and the dice in a corner.</summary>
    public ImmersiveViewModel Immersive { get; }

    /// <summary>The party's sheets. A player of the online room can add a character during play; none is ever taken out.</summary>
    public ObservableCollection<CharacterSheetViewModel> Party { get; }

    public bool HasParty => Party.Count > 0;

    [ObservableProperty]
    private CharacterSheetViewModel? _selectedMember;

    /// <summary>
    /// The caption over the message box. In combat it names whose turn it is; otherwise it asks about every character
    /// the player controls, since the DM waits for all of them: "¿Qué hacen Bram y Lira?".
    /// </summary>
    public string InputPrompt
    {
        get
        {
            // At an open table the host answers only for their own character.
            var mine = MyCharacters();
            if (Board.State?.Turn is { } turn && mine.FirstOrDefault(p => BoardBlock.Slug(p.Name) == turn
                || Board.State.Tokens.Any(t => t.Id == turn && string.Equals(t.Name, p.Name, StringComparison.OrdinalIgnoreCase))) is { } current)
                return $"Turno de {current.Name}: ¿qué hace?";
            return mine.Count switch
            {
                0 => "¿Qué hacés?",
                1 => $"¿Qué hace {mine[0].Name}?",
                _ => $"¿Qué hacen {string.Join(", ", mine.SkipLast(1).Select(p => p.Name))} y {mine[^1].Name}?",
            };
        }
    }

    /// <summary>Rolls a check or save from the selected character's sheet. A character another player took is theirs to roll for.</summary>
    [RelayCommand]
    private Task RollFromSheetAsync(SheetRoll? roll)
    {
        if (roll is null || Dice.IsRolling)
            return Task.CompletedTask;
        if (SelectedMember is { } member && PlayedByOther(member.Name) is { } other)
        {
            Status = $"A {member.Name} lo juega {other}: las tiradas de su hoja las hace desde su lugar en la mesa.";
            return Task.CompletedTask;
        }
        if (SelectedMember is { } own && Table is not null && !MyCharacters().Contains(own))
        {
            Status = $"Con la mesa abierta sos un jugador más: tirás solo desde la hoja de tu personaje. A {own.Name} lo lleva el DM.";
            return Task.CompletedTask;
        }
        // The click only sets the tray up; the player rolls with «Tirar».
        Dice.Prepare(roll.Label, roll.Expression);
        return Task.CompletedTask;
    }

    /// <summary>Who plays a character in the lobby, when it is not the host.</summary>
    private string? PlayedByOther(string character) =>
        Table?.Participants.FirstOrDefault(p => string.Equals(p.Seat, character, StringComparison.OrdinalIgnoreCase))?.Name;

    /// <summary>Adds a dice result to the message being written, on its own line.</summary>
    private void AppendToInput(string line) =>
        Input = string.IsNullOrWhiteSpace(Input) ? line : Input.TrimEnd() + "\n" + line;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    /// <summary>Tells the others at an open table that the host is writing.</summary>
    private readonly TypingSignal _typing;

    partial void OnInputChanged(string value)
    {
        if (Table is not null)
            _typing.Typed(value);
        else
            _typing.Stop();
    }

    /// <summary>«Lira (Ana) está escribiendo…» while someone else at the open table writes; null otherwise.</summary>
    public string? TypingLine => Table is { } table ? TypingText.In(table.TypingForHost(), null) : null;

    private void OnTypingChanged() => OnPropertyChanged(nameof(TypingLine));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    [NotifyCanExecuteChangedFor(nameof(EndSessionCommand))]
    private bool _isBusy;

    partial void OnIsBusyChanged(bool value)
    {
        Board.IsLocked = value;
        PublishToLobby();
    }

    /// <summary>Shown under the chat: errors, or what the DM is doing.</summary>
    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private bool _canRetry;

    /// <summary>Called when the chat opens. Asks for the opening scene if the campaign is new.</summary>
    public async Task StartAsync()
    {
        if (!Campaign.HasStarted)
            await RunAsync(Start, echo: null);
    }

    private bool CanSend() => !IsBusy && !string.IsNullOrWhiteSpace(Input);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private Task SendAsync()
    {
        // A plain message does not end the session, even after a «Terminar sesión» that did not get through.
        _endingSession = false;
        return SendInputAsync();
    }

    private async Task SendInputAsync()
    {
        // With others at the table, the host's line says who speaks and carries the messages they queued.
        var text = Table?.TakeBatch(Input) ?? Input.Trim();
        Input = "";
        Suggestions = [];
        Recap = null;
        Cover = null;
        await RunAsync((dm, live) => Send(dm, text, live), echo: text);
    }

    /// <summary>
    /// The sheets as they stand, so the DM can see and fix what it forgot to write down. With other players at the table, also
    /// who plays whom, so the DM resolves each character only with what its own player said and rolled.
    /// </summary>
    private string? SheetsNote()
    {
        var sheets = SheetBlock.StatusNote(Party.Select(p => p.Character).ToList(),
            Images.IsAvailable ? c => Party.FirstOrDefault(p => p.Character == c)?.HasPortrait ?? false : null);
        var table = Table is { } host ? LobbyHost.TableNote(host) : null;
        var notes = new[] { sheets, table }.Concat(_introductions).Concat(_levelNotes).Append(SuggestionsNote())
            .Append(_endingSession ? EndSessionNote : null).Where(n => n is not null).ToList();
        return notes.Count == 0 ? null : string.Join("\n\n", notes);
    }

    private bool CanRetryNow() => !IsBusy && CanRetry;

    [RelayCommand(CanExecute = nameof(CanRetryNow))]
    private async Task RetryAsync()
    {
        if (!Campaign.HasStarted)
        {
            await StartAsync();
        }
        else if (_pendingInput is { } text)
        {
            // The failed message is already on screen, so do not echo it twice.
            await RunAsync((dm, live) => Send(dm, text, live), echo: null, retryText: text);
        }
    }

    /// <param name="turn">Runs the turn; the reply is reported to the progress, as it is written, when it is not null.</param>
    private async Task RunAsync(Func<IDungeonMaster, IProgress<string>?, Task<DmTurnResult>> turn, string? echo, string? retryText = null)
    {
        var (dm, problem) = _dmFactory.Create(Campaign);
        if (dm is null)
        {
            Status = problem;
            CanRetry = true;
            _pendingInput = echo ?? retryText;
            if (echo is not null)
                Entries.Add(new ChatEntry(ChatAuthor.Player, echo) { Appear = true });
            return;
        }

        if (echo is not null)
            Entries.Add(new ChatEntry(ChatAuthor.Player, echo) { Appear = true });
        IsBusy = true;
        CanRetry = false;
        var succeeded = false;
        Status = Thinking;
        var live = BeginLive();
        try
        {
            var result = await turn(dm, live);
            EndLive();
            var shown = Entries.Count;
            var narration = AddNarration(result.Narration, live: true);
            var entry = Entries.Skip(shown).FirstOrDefault(e => e.Author == ChatAuthor.DungeonMaster && e.HasText);
            // Not awaited: the player can type while the DM talks. A reply read while it was written goes on where it was.
            _ = Narrator.EndLiveAsync(narration, entry);
            if (result.StopReason != DmStopReason.Refusal)
                Attention.Request(AttentionReason.DmReplied);
            if (result.StopReason == DmStopReason.Refusal)
            {
                Entries.Add(new ChatEntry(ChatAuthor.System, result.Notice ?? "El DM no pudo responder."));
            }
            Status = result.StopReason == DmStopReason.Refusal ? null : result.Notice;
            _pendingInput = null;
            succeeded = true;
            // A refused message was never stored, so the new characters still wait for a turn that gets through.
            if (result.StopReason != DmStopReason.Refusal)
            {
                _introductions.Clear();
                _levelNotes.Clear();
                // The session ends with the DM's reply to «Terminar sesión»: the next line starts another.
                if (_endingSession)
                    _sessions.Close();
                _endingSession = false;
            }
        }
        catch (DmModelException ex)
        {
            Status = ex.Message;
            _pendingInput = echo ?? retryText;
            CanRetry = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = $"Algo falló: {ex.Message}";
            _pendingInput = echo ?? retryText;
            CanRetry = true;
        }
        finally
        {
            if (!succeeded)
            {
                // What was shown and read of a failed reply is not part of the story.
                EndLive();
                Narrator.CancelLive();
            }
            IsBusy = false;
        }
        // Characters made and messages sent while the DM was thinking go out in the next turn, and level ups apply now.
        await SeatNewPlayersAsync();
        if (Table is { } open)
            TakeTableLevelUps(open);
        if (succeeded)
            SendLobbyMessages();
    }
}
