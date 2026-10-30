using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

/// <summary>One conversation at the table: the open one with the whole party, or the DM's private one with a character.</summary>
public sealed partial class TableChannelViewModel(string? seat, string name) : ObservableObject
{
    /// <summary>The character whose private channel this is; null for the whole party.</summary>
    public string? Seat { get; } = seat;

    public string Name { get; } = name;

    public bool IsPublic => Seat is null;

    /// <summary>Lines that came in while the DM looked at another channel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnread))]
    private int _unread;

    public bool HasUnread => Unread > 0;

    public bool Shows(TableMessage message) => Seat is null
        ? message.Channel is null
        : string.Equals(message.Channel, Seat, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Name;
}

/// <summary>
/// The table of a campaign a person runs (<see cref="DmKind.Human"/>), on the DM's PC: the open channel with the whole party,
/// a private channel with each character, every sheet, and the dice. The players sit at the online room; what they say and
/// roll reaches this page through <see cref="LobbyHost.TakeTableEvents"/> and is kept in <see cref="Campaign.Table"/>.
/// </summary>
public sealed partial class DmTableViewModel : ObservableObject
{
    private readonly Func<Campaign, Task>? _save;
    private readonly SemaphoreSlim _saving = new(1, 1);
    private LobbyHost? _roomHost;
    private bool _seating;

    /// <param name="room">The online room; the players join it. Without it the DM plays at one PC with everyone around it.</param>
    /// <param name="roomSeats">Who in the room plays which character, by participant id, for a campaign just made in it.</param>
    /// <param name="save">Saves the campaign after every line, and when a player joins with a new character.</param>
    public DmTableViewModel(Campaign campaign, DiceRoller? roller = null, Func<TimeSpan, Task>? delay = null, LobbyViewModel? room = null,
        IReadOnlyDictionary<string, string>? roomSeats = null, Func<Campaign, Task>? save = null, Notes.NotesStore? notes = null,
        SheetZoomViewModel? sheetZoom = null)
    {
        Campaign = campaign;
        _save = save;
        SheetZoom = sheetZoom ?? new SheetZoomViewModel();
        Notes = new Notes.NotesViewModel(notes, Core.Notes.NotesStore.CampaignKey(campaign.Id));
        roller ??= new DiceRoller();
        // The DM's rolls go straight to the table, not into the message being written.
        Dice = new DiceTrayViewModel(roller, _ => { }, delay);
        Dice.Rolled += OnDmRolled;
        RollFeed = new RollFeedViewModel(delay, roller, skip: r => r.Roller == LobbyHost.DmSpeaker);
        Party = new(campaign.Party.Select(c => new CharacterSheetViewModel(c)));
        // The sheets as play left them: every change at the table, in order.
        foreach (var change in campaign.Table.Where(m => m.Kind == TableMessageKind.Sheet).Select(m => m.Sheet))
        {
            if (change is not null && Party.FirstOrDefault(p => string.Equals(p.Name, change.Name, StringComparison.OrdinalIgnoreCase)) is { } changed)
                changed.Update(change.ApplyTo(changed.Character));
        }
        SheetEditor = new SheetEditorViewModel(change => Task.FromResult(ApplySheet(change, LobbyHost.DmSpeaker)));
        _selectedMember = Party.FirstOrDefault();
        SheetEditor.Load(_selectedMember?.Character);
        BoardEditor = new DmBoardViewModel(campaign.Settings.Edition, campaign.Board, roller, () => Party.Select(p => p.Character).ToList(),
            OnBoardChanged, change => ApplySheet(change, LobbyHost.DmSpeaker));
        Channels.Add(new TableChannelViewModel(null, "Mesa"));
        foreach (var sheet in Party.Where(p => !p.IsCompanion))
            Channels.Add(new TableChannelViewModel(sheet.Name, sheet.Name));
        _selectedChannel = Channels[0];
        _selectedAsk = RollAsk.All[0];
        ShowChannel();
        Lobby = room;
        if (room is not null)
        {
            room.Changed += OnRoomChanged;
            AttachRoom(roomSeats);
        }
    }

    public Campaign Campaign { get; }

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
    public bool HasPlayers => Table is not null;

    /// <summary>What the header says about who is at the table.</summary>
    public string Players
    {
        get
        {
            if (Table is not { } table)
                return Lobby is null
                    ? "Sin sala online: jugás en esta PC. Para que entren a distancia, abrí la sala online desde la barra lateral antes de abrir la campaña."
                    : "La sala online está cerrada. Abrila desde la barra lateral para que entren los jugadores.";
            var seated = table.Participants.Where(p => p.Seat is not null).Select(p => $"{p.Name} ({p.Seat})").ToList();
            return seated.Count == 0 ? "Sala abierta: todavía no entró ningún jugador." : "En la mesa: " + string.Join(" · ", seated);
        }
    }

    public ObservableCollection<TableChannelViewModel> Channels { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputPrompt), nameof(DiceHint))]
    private TableChannelViewModel _selectedChannel;

    partial void OnSelectedChannelChanged(TableChannelViewModel value)
    {
        value ??= Channels[0];
        ShowChannel();
    }

    /// <summary>The lines of the channel the DM is looking at.</summary>
    public ObservableCollection<ChatEntry> Entries { get; } = [];

    private void ShowChannel()
    {
        Entries.Clear();
        SelectedChannel.Unread = 0;
        // The open channel also shows the DM's hidden rolls, to the DM only.
        foreach (var message in Campaign.Table.Where(SelectedChannel.Shows))
            Entries.Add(ToEntry(message));
    }

    public static ChatEntry ToEntry(TableMessage message) =>
        new(message.FromDm ? ChatAuthor.DungeonMaster : message.IsNote ? ChatAuthor.System : ChatAuthor.Player, message.Text)
        {
            Speaker = message.IsNote ? null : message.Speaker,
            Tag = message.DmOnly ? "oculta" : message.Channel is not null ? "privado" : null,
        };

    public string InputPrompt => SelectedChannel.IsPublic ? "A toda la mesa" : $"Solo a {SelectedChannel.Name}";

    public string DiceHint => HiddenRoll
        ? "Tirada oculta: solo la ves vos."
        : SelectedChannel.IsPublic ? "Tus tiradas las ve toda la mesa." : $"Tus tiradas las ve solo {SelectedChannel.Name}.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    /// <summary>The DM's next rolls stay behind the screen: only the DM sees them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiceHint))]
    private bool _hiddenRoll;

    [ObservableProperty]
    private string? _status;

    private bool CanSend() => !string.IsNullOrWhiteSpace(Input);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var text = Input.Replace("\r\n", "\n").Trim();
        Input = "";
        Post(new TableMessage { Speaker = LobbyHost.DmSpeaker, Text = text, FromDm = true, Channel = SelectedChannel.Seat });
    }

    private void OnDmRolled(DiceRoll roll, string? label)
    {
        var line = "🎲 " + roll.Describe(label);
        Post(new TableMessage
        {
            Speaker = LobbyHost.DmSpeaker, Text = line, Kind = TableMessageKind.Roll, FromDm = true,
            Channel = HiddenRoll ? null : SelectedChannel.Seat, DmOnly = HiddenRoll,
        });
        // Open rolls also fly across everyone's screens, as the players' do.
        if (!HiddenRoll && SelectedChannel.IsPublic)
            Table?.RecordHostRoll(roll, label);
    }

    /// <summary>Everyone's rolls at the table as they happen, the private ones too: the DM sees them all.</summary>
    public RollFeedViewModel RollFeed { get; }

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
    private void RequestRoll()
    {
        if (Table is not { } table || SelectedAsk is not { } ask)
        {
            Status = "Los jugadores tienen que estar en la sala online para pedirles tiradas.";
            return;
        }
        var made = table.RequestRoll(SelectedChannel.Seat, ask.Kind, ask.Name, AskPrivately);
        if (made.Count == 0)
        {
            Status = SelectedChannel.IsPublic ? "Nadie juega un personaje todavía." : $"Nadie juega a {SelectedChannel.Name} ahora.";
            return;
        }
        Status = null;
        var who = SelectedChannel.IsPublic ? "a todos" : $"a {SelectedChannel.Name}";
        Post(new TableMessage
        {
            Speaker = "", Kind = TableMessageKind.Note, Channel = SelectedChannel.Seat,
            Text = $"El DM pide {who}: {ask.Text}" + (AskPrivately ? " (la ve solo el DM)." : "."),
        });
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
    private string? ApplySheet(SheetChange change, string by)
    {
        if (Party.FirstOrDefault(p => string.Equals(p.Name, change.Name, StringComparison.OrdinalIgnoreCase)) is not { } sheet)
            return $"{change.Name} no está en el grupo.";
        var before = sheet.Character;
        var after = change.ApplyTo(before);
        var description = SheetChange.Describe(before, after);
        if (description.Length == 0)
            return "No cambiaste nada.";
        sheet.Update(after);
        var who = by == LobbyHost.DmSpeaker ? "El DM" : by;
        Post(new TableMessage
        {
            Speaker = by, Kind = TableMessageKind.Sheet, Channel = sheet.IsCompanion ? null : sheet.Name, Sheet = change with { Name = sheet.Name },
            Text = $"📝 {who} cambia la hoja de {sheet.Name}: {description}",
        });
        if (SelectedMember == sheet)
            SheetEditor.Load(after);
        BoardEditor.SyncCharacter(after);
        return null;
    }

    // --- Board --------------------------------------------------------------------------------------------------------------

    /// <summary>The combat board: the DM draws it and runs it; the players see it and move their own token.</summary>
    public DmBoardViewModel BoardEditor { get; }

    [ObservableProperty]
    private bool _isBoardOpen;

    [RelayCommand]
    private void ToggleBoard() => IsBoardOpen = !IsBoardOpen;

    private void OnBoardChanged(Combat.BoardState? state, string? line)
    {
        Campaign.Board = Combat.BoardBlock.Write(state);
        if (line is not null)
        {
            Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Text = line });
            return;
        }
        Publish();
        _ = SaveAsync();
    }

    public SheetZoomViewModel SheetZoom { get; }

    /// <summary>The DM's own notes, kept on this PC.</summary>
    public Notes.NotesViewModel Notes { get; }

    [ObservableProperty]
    private bool _isSheetOpen;

    [RelayCommand]
    private void OpenSheet() => IsSheetOpen = SelectedMember is not null;

    [RelayCommand]
    private void CloseSheet() => IsSheetOpen = false;

    /// <summary>The DM rolls from any sheet, for a character nobody plays or to check something.</summary>
    [RelayCommand]
    private Task RollFromSheetAsync(SheetRoll? roll) =>
        roll is null || Dice.IsRolling ? Task.CompletedTask : Dice.RollForAsync(roll.Label, roll.Expression);

    // --- The table ----------------------------------------------------------------------------------------------------------

    /// <summary>Adds a line to the table: kept in the campaign, shown in its channel and published to the players.</summary>
    private void Post(TableMessage message)
    {
        Campaign.Table.Add(message);
        foreach (var channel in Channels.Where(c => c.Shows(message)))
        {
            if (channel == SelectedChannel)
                Entries.Add(ToEntry(message));
            else
                channel.Unread++;
        }
        Publish();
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
            m.IsNote ? null : m.Speaker, m.Channel)).ToList();
        var sheets = new Dictionary<string, LobbySheet>(StringComparer.OrdinalIgnoreCase);
        var characters = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in Party.Where(p => !p.IsCompanion))
        {
            sheets[sheet.Name] = LobbySheet.From(sheet);
            characters[sheet.Name] = sheet.Character;
        }
        table.Publish(new LobbySnapshot(entries, sheets, false, null, characters, LobbyBoard.From(BoardEditor.State)));
    }

    /// <summary>The characters the players can take: all but the DM's own companions.</summary>
    private List<LobbySeat> Seats() => Party.Where(p => !p.IsCompanion).Select(p => new LobbySeat(p.Name, p.Subtitle)).ToList();

    /// <summary>Puts this campaign on the open room: the players sit with the characters they made for it or pick a free one.</summary>
    private void AttachRoom(IReadOnlyDictionary<string, string>? assigned)
    {
        _roomHost = Lobby?.Host is { IsRoom: true, IsOpen: true } host ? host : null;
        if (_roomHost is null)
            return;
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
        RollFeed.Show(Table?.Rolls);
        OnPropertyChanged(nameof(Players));
        OnPropertyChanged(nameof(HasPlayers));
        SeatNewPlayers();
    }

    private void TakeEvents()
    {
        if (Table is not { } table)
            return;
        foreach (var message in table.TakeTableEvents())
        {
            switch (message.Kind)
            {
                case TableMessageKind.Sheet when message.Sheet is { } change:
                    if (ApplySheet(change, message.Speaker) is { } refused && refused != "No cambiaste nada.")
                        Post(new TableMessage { Speaker = "", Kind = TableMessageKind.Note, Channel = message.Channel, Text = $"No se pudo cambiar la hoja: {refused}" });
                    break;
                case TableMessageKind.Move when message.Channel is { } character:
                    var (line, refusal) = BoardEditor.PlayerMove(character, message.Text);
                    Post(new TableMessage
                    {
                        Speaker = "", Kind = TableMessageKind.Note, Channel = refusal is null ? null : character,
                        Text = refusal is null ? line! : $"No se pudo mover a {character}: {refusal}",
                    });
                    break;
                case TableMessageKind.Sheet or TableMessageKind.Move:
                    break;
                default:
                    Post(message);
                    break;
            }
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
        Notes.Flush();
        if (Lobby is not null)
        {
            Lobby.Changed -= OnRoomChanged;
            if (Table is { } room)
            {
                Lobby.UseSeats([], null);
                room.DetachCampaign(this);
            }
        }
        await _saving.WaitAsync();
        _saving.Release();
    }
}
