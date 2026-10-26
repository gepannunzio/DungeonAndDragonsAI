using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Images;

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

    public string AuthorLabel => Author switch
    {
        ChatAuthor.Player => "Vos",
        ChatAuthor.DungeonMaster => "DM",
        _ => "Aviso",
    };
}

public sealed partial class ChatViewModel : ObservableObject
{
    private readonly IDungeonMasterFactory _dmFactory;
    private string? _pendingInput;

    /// <param name="narrator">Reads new DM replies aloud; none keeps the chat silent.</param>
    /// <param name="images">Draws the pictures the DM asks for; none shows only their captions.</param>
    public ChatViewModel(Campaign campaign, IDungeonMasterFactory dmFactory, DiceRoller? roller = null, Func<TimeSpan, Task>? delay = null,
        NarratorViewModel? narrator = null, ImageStudio? images = null,
        LobbyServerFactory? lobbyServers = null, LobbyRelayFactory? lobbyRelays = null, Notes.NotesStore? notes = null)
    {
        Notes = new Notes.NotesViewModel(notes, Core.Notes.NotesStore.CampaignKey(campaign.Id));
        Campaign = campaign;
        Narrator = narrator ?? new NarratorViewModel(null, () => new Settings.AppSettings());
        Images = images ?? ImageStudio.None;
        _dmFactory = dmFactory;
        roller ??= new DiceRoller();
        Dice = new DiceTrayViewModel(roller, AppendToInput, delay);
        // The sheets start as the party was made; replaying the DM's replies below brings them to where the game is.
        Party = campaign.Party.Select(c => new CharacterSheetViewModel(c)).ToList();
        _selectedMember = Party.FirstOrDefault(p => !p.IsCompanion) ?? Party.FirstOrDefault();
        Board = new CombatBoardViewModel(IsPlayers, SetMoveLine);
        foreach (var message in campaign.Transcript.Where(m => !m.Hidden))
        {
            if (message.Role == MessageRole.User)
            {
                if (message.DisplayText.Length > 0)
                    Entries.Add(new ChatEntry(ChatAuthor.Player, message.DisplayText));
            }
            else
            {
                AddNarration(message.DisplayText);
            }
        }

        // The host keeps one of the characters the player controls and the others can take the rest; the DM's companions stay with the DM.
        var seats = Party.Where(p => !p.IsCompanion).Select(p => new LobbySeat(p.Name, p.Subtitle)).ToList();
        Lobby = new LobbyViewModel(
            hostSeat => new LobbyHost(Title, seats, roller: roller, hostSeat: hostSeat),
            lobbyServers, relays: lobbyRelays, seats: seats.Select(s => s.Name).ToList());
        Lobby.Changed += OnLobbyChanged;
        Entries.CollectionChanged += (_, _) => PublishToLobby();
        Board.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CombatBoardViewModel.State))
                PublishToLobby();
        };
        // The host's own rolls show in their dice tray; the others see them in their roll feed.
        RollFeed = new RollFeedViewModel(delay, roller, skip: r => r.Roller == HostRollerName());
        Dice.Rolled += (roll, label) => Lobby.Host?.RecordHostRoll(roll, label);
    }

    /// <summary>The player's own notes on the back of the sheet, kept on this PC.</summary>
    public Notes.NotesViewModel Notes { get; }

    /// <summary>Leaving the campaign: the notes are saved and the lobby closes.</summary>
    public Task LeaveAsync()
    {
        Notes.Flush();
        return Lobby.CloseAsync();
    }

    /// <summary>The rolls the other players make, shown as they happen.</summary>
    public RollFeedViewModel RollFeed { get; }

    private string HostRollerName() => Lobby.Host?.HostSeat is { } seat ? $"{seat} (anfitrión)" : "Anfitrión";

    /// <summary>The table other players join from their browsers.</summary>
    public LobbyViewModel Lobby { get; }

    /// <summary>The turn last started for the lobby's messages, so tests can wait for it.</summary>
    internal Task LobbyTurn { get; private set; } = Task.CompletedTask;

    private void OnLobbyChanged()
    {
        OnPropertyChanged(nameof(InputPrompt));
        Board.RecheckControl();
        if (Lobby.Host is { } table)
            RollFeed.Show(table.Rolls);
        else
            RollFeed.Reset();
        PublishToLobby();
        SendLobbyMessages();
    }

    /// <summary>
    /// Sends what the participants queued once the DM is free. A failed turn waits for the host's retry instead,
    /// so the failed message is not dropped by the next one.
    /// </summary>
    private void SendLobbyMessages()
    {
        if (IsBusy || CanRetry || !Campaign.HasStarted || Lobby.Host is not { HasQueued: true } host)
            return;
        if (host.TakeBatch() is { } batch)
            LobbyTurn = RunAsync(dm => dm.SendPlayerMessageAsync(Campaign, batch, SheetsNote()), echo: batch);
    }

    private void PublishToLobby() => Lobby?.Host?.Publish(LobbySnapshot.From(this));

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

    /// <summary>The full paper sheet, shown over the chat.</summary>
    [ObservableProperty]
    private bool _isSheetOpen;

    [RelayCommand]
    private void OpenSheet() => IsSheetOpen = SelectedMember is not null;

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    public CombatBoardViewModel Board { get; }

    /// <summary>
    /// Shows a DM reply without its board, sheet and image blocks, updates the board and the sheets from them, and puts the
    /// picture it asks for under it. <paramref name="live"/> is a reply that just came in, whose picture may be drawn now.
    /// </summary>
    private string AddNarration(string text, bool live = false)
    {
        var (withoutBoard, update) = BoardBlock.Extract(text, Board.State);
        if (update is not null)
        {
            Board.Apply(update);
            SyncHitPoints();
            OnPropertyChanged(nameof(InputPrompt));
        }
        var (withoutSheets, changes) = SheetBlock.Extract(withoutBoard);
        var (narration, pictures) = ImageBlock.Extract(withoutSheets);
        foreach (var change in changes)
        {
            if (Party.FirstOrDefault(p => SheetBlock.IsFor(change, p.Character)) is { } sheet)
                sheet.Update(change.ApplyTo(sheet.Character));
        }
        // Older campaigns' DMs never send awaiting_roll, so a reply that asks for a roll counts too.
        if (Board.State is not null && !(update?.State?.AwaitingRoll ?? false))
            Board.SetAwaitingRoll(RollRequest.IsAsking(narration));
        var images = pictures.Select(p => Images.Create(p, live)).ToList();
        foreach (var portrait in images.Where(i => i.Request.Name is not null))
        {
            if (Party.FirstOrDefault(p => SheetBlock.IsFor(new SheetChange(portrait.Request.Name!), p.Character)) is { } sheet)
                sheet.Portrait = portrait;
        }
        if (narration.Length > 0 || images.Count > 0)
            Entries.Add(new ChatEntry(ChatAuthor.DungeonMaster, narration) { Image = images.FirstOrDefault() });
        // More pictures in the same reply (the party's portraits, say) get their own entries, with no text.
        foreach (var extra in images.Skip(1))
            Entries.Add(new ChatEntry(ChatAuthor.DungeonMaster, "") { Image = extra });
        return narration;
    }

    /// <summary>The DM's pictures.</summary>
    public ImageStudio Images { get; }

    /// <summary>The DM's voice.</summary>
    public NarratorViewModel Narrator { get; }

    /// <summary>
    /// The player moves the characters they control, except the ones another player took in the lobby; campaigns without
    /// sheets let them move the whole party.
    /// </summary>
    private bool IsPlayers(BoardToken token)
    {
        if (Campaign.Party.Count == 0)
            return token.Side == TokenSide.Party;
        return Campaign.Party.Any(c => c.Controller == CharacterController.Player && BoardBlock.IsFor(token, c.Name) && PlayedByOther(c.Name) is null);
    }

    /// <summary>Writes a token's move into the message, replacing the line of an earlier drag of the same token.</summary>
    private void SetMoveLine(string line, string? previous) => Input = CombatBoardViewModel.WithMoveLine(Input, line, previous);

    public Campaign Campaign { get; }

    public string Title => Campaign.Settings.Name;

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

    public DiceTrayViewModel Dice { get; }

    public IReadOnlyList<CharacterSheetViewModel> Party { get; }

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
            // Characters other players took in the lobby are theirs to answer for.
            var taken = Lobby?.Host?.TakenSeats ?? [];
            var mine = Party.Where(p => !p.IsCompanion && !taken.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).ToList();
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
        return Dice.RollForAsync(roll.Label, roll.Expression);
    }

    /// <summary>Who plays a character in the lobby, when it is not the host.</summary>
    private string? PlayedByOther(string character) =>
        Lobby?.Host?.Participants.FirstOrDefault(p => string.Equals(p.Seat, character, StringComparison.OrdinalIgnoreCase))?.Name;

    /// <summary>Adds a dice result to the message being written, on its own line.</summary>
    private void AppendToInput(string line) =>
        Input = string.IsNullOrWhiteSpace(Input) ? line : Input.TrimEnd() + "\n" + line;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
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
            await RunAsync(dm => dm.StartCampaignAsync(Campaign), echo: null);
    }

    private bool CanSend() => !IsBusy && !string.IsNullOrWhiteSpace(Input);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        // With others at the table, the host's line says who speaks and carries the messages they queued.
        var text = Lobby.Host?.TakeBatch(Input) ?? Input.Trim();
        Input = "";
        await RunAsync(dm => dm.SendPlayerMessageAsync(Campaign, text, SheetsNote()), echo: text);
    }

    /// <summary>
    /// The sheets as they stand, so the DM can see and fix what it forgot to write down. With other players at the table, also
    /// who plays whom, so the DM resolves each character only with what its own player said and rolled.
    /// </summary>
    private string? SheetsNote()
    {
        var sheets = SheetBlock.StatusNote(Party.Select(p => p.Character).ToList(),
            Images.IsAvailable ? c => Party.FirstOrDefault(p => p.Character == c)?.HasPortrait ?? false : null);
        var table = Lobby.Host is { } host && host.Participants.Count > 0 ? LobbyHost.TableNote(host) : null;
        return (sheets, table) switch
        {
            (null, null) => null,
            (_, null) => sheets,
            (null, _) => table,
            _ => sheets + "\n\n" + table,
        };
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
            await RunAsync(dm => dm.SendPlayerMessageAsync(Campaign, text, SheetsNote()), echo: null, retryText: text);
        }
    }

    private async Task RunAsync(Func<IDungeonMaster, Task<DmTurnResult>> turn, string? echo, string? retryText = null)
    {
        var (dm, problem) = _dmFactory.Create(Campaign);
        if (dm is null)
        {
            Status = problem;
            CanRetry = true;
            _pendingInput = echo ?? retryText;
            if (echo is not null)
                Entries.Add(new ChatEntry(ChatAuthor.Player, echo));
            return;
        }

        if (echo is not null)
            Entries.Add(new ChatEntry(ChatAuthor.Player, echo));
        IsBusy = true;
        CanRetry = false;
        var succeeded = false;
        Status = "El DM está pensando...";
        try
        {
            var result = await turn(dm);
            var narration = AddNarration(result.Narration, live: true);
            // Not awaited: the player can type while the DM talks.
            _ = Narrator.ReadNewAsync(narration);
            if (result.StopReason == DmStopReason.Refusal)
            {
                Entries.Add(new ChatEntry(ChatAuthor.System, result.Notice ?? "El DM no pudo responder."));
            }
            Status = result.StopReason == DmStopReason.Refusal ? null : result.Notice;
            _pendingInput = null;
            succeeded = true;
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
            IsBusy = false;
        }
        // Messages the participants sent while the DM was thinking go out in the next turn.
        if (succeeded)
            SendLobbyMessages();
    }
}
