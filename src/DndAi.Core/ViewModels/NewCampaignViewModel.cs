using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The new campaign form, in two steps: the campaign settings, then one sheet per party member. With the online room open,
/// every participant makes their own character in their app and it joins the party here, after this PC's characters.
/// </summary>
public sealed partial class NewCampaignViewModel : ObservableObject
{
    /// <summary>The fields the room follows: the players' apps build characters for them, and the one who sets the campaign up edits them.</summary>
    private static readonly HashSet<string> RoomSettings =
    [
        nameof(Name), nameof(Premise), nameof(Length), nameof(Tone), nameof(Difficulty), nameof(StartingLevel), nameof(Edition), nameof(Dm),
        nameof(Setting), nameof(Combat), nameof(Exploration), nameof(Social), nameof(Structure), nameof(Magic), nameof(Death), nameof(Replies),
        nameof(Wanted), nameof(Lines), nameof(Veils), nameof(Inspirations), nameof(AboutPlayers),
    ];

    private readonly ICampaignStore _store;
    private readonly CampaignFactory _factory;
    private readonly ICharacterGeneratorFactory _generators;
    private readonly DiceRoller _roller;
    private readonly Func<Campaign, Task> _onCreated;
    private readonly Action _onCancel;

    private LobbyViewModel? _room;
    private LobbyHost? _roomHost;
    private readonly ICampaignPlannerFactory? _planners;
    private readonly Notebook.NotebookStore? _notebooks;

    /// <param name="room">The online room, when it is open: its participants make their characters for this campaign.</param>
    /// <param name="planners">Drafts the campaign's notebook with Claude before it starts.</param>
    /// <param name="notebooks">Where the campaign's notebook is written.</param>
    public NewCampaignViewModel(ICampaignStore store, CampaignFactory factory, ICharacterGeneratorFactory generators, DiceRoller roller,
        Func<Campaign, Task> onCreated, Action onCancel, LobbyViewModel? room = null, ICampaignPlannerFactory? planners = null,
        Notebook.NotebookStore? notebooks = null)
    {
        _planners = planners;
        _notebooks = notebooks;
        _combat = PillarOptions[0];
        _exploration = PillarOptions[0];
        _social = PillarOptions[0];
        _structure = StructureOptions[0];
        _magic = MagicOptions[0];
        _death = DeathOptions[0];
        _replies = ReplyOptions[0];
        _store = store;
        _factory = factory;
        _generators = generators;
        _roller = roller;
        _onCreated = onCreated;
        _onCancel = onCancel;
        _length = LengthOptions[1];
        _tone = ToneOptions[0];
        _difficulty = DifficultyOptions[1];
        _edition = EditionOptions[0];
        _dm = DmOptions[0];
        _ui = SynchronizationContext.Current;
        _creationHandler = HandleCreationAsync;
        _giveRole = GiveRoleFromRoomAsync;
        PropertyChanged += (_, e) =>
        {
            if (_applying || e.PropertyName is not { } name || !RoomSettings.Contains(name))
                return;
            if (IsCreatorApp)
                QueueSend();
            else if (_roomHost is { } host)
                host.UpdateCreation(this, ToSettings());
        };
        if (room is not null)
            AttachRoom(room);
    }

    /// <summary>
    /// The same form in the app of the player who will run the campaign, from the host's room: they fill in the campaign's
    /// fields and make it, and every change goes to the host's form, which keeps the room and makes the campaign on its PC.
    /// </summary>
    public static NewCampaignViewModel ForCreator(LobbyCreationView start, Func<LobbyCreationCommand, Task<LobbyCreationResult>> send)
    {
        var form = new NewCampaignViewModel(send);
        form._applying = true;
        form.Dm = form.DmOptions.First(o => o.Value == DmKind.Human);
        form.PartySize = Math.Clamp(start.Settings.PartySize, 0, CampaignSettings.MaxPartySize);
        form._applying = false;
        form.ApplySettings(start.Settings);
        form.ShowCreation(start);
        return form;
    }

    private NewCampaignViewModel(Func<LobbyCreationCommand, Task<LobbyCreationResult>> send)
        : this(null!, null!, null!, new DiceRoller(), _ => Task.CompletedTask, () => { }) => _send = send;

    private readonly SynchronizationContext? _ui;

    /// <summary>In the app of the player who sets the campaign up: sends their changes and requests to the host's form.</summary>
    private readonly Func<LobbyCreationCommand, Task<LobbyCreationResult>>? _send;

    private readonly Func<LobbyCreationCommand, CancellationToken, Task<LobbyCreationResult>> _creationHandler;

    private readonly Func<string, Task> _giveRole;

    /// <summary>Set while fields are filled from someone else's settings, so the change is not sent back.</summary>
    private bool _applying;

    /// <summary>The participant the host's form handed the campaign's fields to, as the room has it.</summary>
    private string? _creator;

    /// <summary>This form is the copy in the app of the player who sets the campaign up.</summary>
    public bool IsCreatorApp => _send is not null;

    /// <summary>On the host's PC: someone in the room fills in the campaign's fields and makes it; the host makes their character.</summary>
    public bool IsRemoteCreating => !IsCreatorApp && _creator is not null;

    public bool CanEditSettings => !IsRemoteCreating;

    /// <summary>Who makes the campaign, on the host's form while a player in the room does.</summary>
    public string? CreatorBanner => IsRemoteCreating
        ? $"{DmRunner} dirige esta campaña: completa los datos desde su app y la crea cuando estén todos los personajes. Vos armá el tuyo."
        : null;

    /// <summary>The party as the host's form has it, for the player who sets the campaign up: who makes which character.</summary>
    public ObservableCollection<string> CreationParty { get; } = [];

    private bool _remoteCanPlan;

    /// <summary>The host's form is making the campaign (Claude drafting its plan), in the app of the player who asked.</summary>
    [ObservableProperty]
    private bool _hostBusy;

    /// <summary>Fills in the campaign's fields from settings made elsewhere: the host's, or the ones the room's player sent.</summary>
    public void ApplySettings(CampaignSettings settings)
    {
        _applying = true;
        try
        {
            Name = settings.Name;
            Premise = settings.Premise;
            Length = Pick(LengthOptions, settings.Length, Length);
            Tone = Pick(ToneOptions, settings.Tone, Tone);
            Difficulty = Pick(DifficultyOptions, settings.Difficulty, Difficulty);
            StartingLevel = Math.Clamp(settings.StartingLevel, 1, 20);
            Edition = Pick(EditionOptions, settings.Edition, Edition);
            var p = settings.Preferences;
            Setting = p.Setting;
            Combat = Pick(PillarOptions, p.Combat, Combat);
            Exploration = Pick(PillarOptions, p.Exploration, Exploration);
            Social = Pick(PillarOptions, p.Social, Social);
            Structure = Pick(StructureOptions, p.Structure, Structure);
            Magic = Pick(MagicOptions, p.Magic, Magic);
            Death = Pick(DeathOptions, p.Death, Death);
            Replies = Pick(ReplyOptions, p.Replies, Replies);
            Wanted = p.Wanted;
            Lines = p.Lines;
            Veils = p.Veils;
            Inspirations = p.Inspirations;
            AboutPlayers = p.AboutPlayers;
        }
        finally
        {
            _applying = false;
        }
        if (!IsCreatorApp && _roomHost is { } host)
            host.UpdateCreation(this, ToSettings());
    }

    private static Option<T> Pick<T>(IReadOnlyList<Option<T>> options, T value, Option<T> current) =>
        options.FirstOrDefault(o => EqualityComparer<T>.Default.Equals(o.Value, value)) ?? current;

    /// <summary>What the host's form says of the party and its PC, in the app of the player who sets the campaign up.</summary>
    public void ShowCreation(LobbyCreationView view)
    {
        if (!CreationParty.SequenceEqual(view.Party))
        {
            CreationParty.Clear();
            foreach (var row in view.Party)
                CreationParty.Add(row);
        }
        if (_remoteCanPlan != view.CanPlan)
        {
            _remoteCanPlan = view.CanPlan;
            OnPropertyChanged(nameof(CanPlan));
        }
        HostBusy = view.Busy;
    }

    private bool _sendPending;

    private Task _sending = Task.CompletedTask;

    /// <summary>The player who sets the campaign up changed a field: the host's form gets the latest settings, one send at a time.</summary>
    private void QueueSend()
    {
        _sendPending = true;
        if (_sending.IsCompleted)
            _sending = SendSettingsAsync();
    }

    private async Task SendSettingsAsync()
    {
        while (_sendPending)
        {
            _sendPending = false;
            try
            {
                await _send!(new LobbyCreationCommand("settings", ToSettings()));
                Errors.Remove(_sendProblem ?? "");
                _sendProblem = null;
            }
            catch (LobbyException ex)
            {
                if (_sendProblem is not null)
                    Errors.Remove(_sendProblem);
                _sendProblem = ex.Message;
                Errors.Add(ex.Message);
            }
        }
    }

    private string? _sendProblem;

    /// <summary>The player who sets the campaign up gives it back to the host.</summary>
    [RelayCommand]
    private async Task ReleaseCreationAsync()
    {
        if (!IsCreatorApp)
            return;
        try
        {
            await _send!(new LobbyCreationCommand("release"));
        }
        catch (LobbyException ex)
        {
            Errors.Clear();
            Errors.Add(ex.Message);
        }
    }

    /// <summary>The host fills in the campaign's fields again, and runs it.</summary>
    [RelayCommand]
    private void TakeBackCreation() => DmRunner = HostRuns;

    /// <summary>The room's context menu offers the DM's role while a campaign a person runs is being set up.</summary>
    private Task GiveRoleFromRoomAsync(string participantId)
    {
        if (_roomParticipants.FirstOrDefault(p => p.Id == participantId)?.Name is { } name && DmRunners.Contains(name))
            DmRunner = name;
        return Task.CompletedTask;
    }

    partial void OnDmRunnerChanged(string value) => SyncCreator();

    partial void OnIsPlanningChanged(bool value) => PublishCreation();

    /// <summary>
    /// Hands the campaign's fields to the participant picked in «Dirige desde», or takes them back: the room tells their app,
    /// and the host's form moves on to the host's own character.
    /// </summary>
    private void SyncCreator()
    {
        if (IsCreatorApp)
            return;
        // Once the campaign this form made took the room over, the form leaves its menu and its DM alone.
        if (_roomHost is { } owned && !owned.IsOwnedBy(this))
            return;
        if (_room is { } room)
        {
            if (CanPickDmRunner)
                room.DmRoleGiver = _giveRole;
            else if (room.DmRoleGiver == _giveRole)
                room.DmRoleGiver = null;
        }
        var creator = DmParticipantId;
        if (creator == _creator)
            return;
        if (_roomHost is { } host)
        {
            if (host.SetCreator(this, creator) is not null)
                creator = null;
            host.CreationHandler = creator is null ? (host.CreationHandler == _creationHandler ? null : host.CreationHandler) : _creationHandler;
        }
        else
        {
            creator = null;
        }
        _creator = creator;
        // The DM's slot leaves the party tabs, and comes back when the host takes the role again.
        SyncRemoteMembers();
        if (creator is not null)
        {
            Errors.Clear();
            if (PartySize < 1)
                PartySize = 1;
            ShowParty();
        }
        OnPropertyChanged(nameof(IsRemoteCreating));
        OnPropertyChanged(nameof(CanEditSettings));
        OnPropertyChanged(nameof(CreatorBanner));
        NextCommand.NotifyCanExecuteChanged();
        CreateCommand.NotifyCanExecuteChanged();
        PublishCreation();
    }

    /// <summary>Tells the player who sets the campaign up who makes which character, and whether this PC is making it now.</summary>
    private void PublishCreation()
    {
        if (IsCreatorApp || _roomHost is not { } host || _creator is null)
            return;
        var rows = InParty.Select(p => p.IsRemote
            ? p.IsRemoteReady ? $"{p.RemoteCharacter!.Name} ({p.RemotePlayer}): listo" : $"{p.RemotePlayer}: armando su personaje"
            : $"{(string.IsNullOrWhiteSpace(p.Name) ? $"Personaje {p.Number}" : p.Name.Trim())}: lo arma el anfitrión").ToList();
        host.PublishCreation(this, rows, CanPlan, IsPlanning);
    }

    /// <summary>A command of the player who sets the campaign up arrives on the room server's thread: it is done on the form's.</summary>
    private Task<LobbyCreationResult> HandleCreationAsync(LobbyCreationCommand command, CancellationToken cancellationToken)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
            return RunCreationAsync(command);
        var done = new TaskCompletionSource<LobbyCreationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(async _ =>
        {
            try
            {
                done.SetResult(await RunCreationAsync(command));
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }, null);
        return done.Task;
    }

    /// <summary>Does what the player who sets the campaign up asked, on the host's form.</summary>
    public async Task<LobbyCreationResult> RunCreationAsync(LobbyCreationCommand command)
    {
        if (IsCreatorApp || _creator is null || _roomHost is null)
            return new("El anfitrión ya no te deja armar la campaña.");
        switch (command.Action)
        {
            case "release":
                DmRunner = HostRuns;
                return new();
            case "settings" when command.Settings is { } settings:
                ApplySettings(settings);
                return new();
            case "create" when command.Settings is { } settings:
                if (IsPlanning)
                    return new("El anfitrión ya está creando la campaña.");
                ApplySettings(settings);
                PlanWithClaude = command.Plan;
                await CreateHereAsync();
                return Errors.Count > 0 ? new(null, Errors.ToList()) : new();
            default:
                return new("La app de este jugador es de otra versión. Actualicen los dos a la misma.");
        }
    }

    /// <summary>Follows the online room: its participants get a party slot each and make their characters in their apps.</summary>
    public void AttachRoom(LobbyViewModel room)
    {
        if (_room is not null)
            return;
        _room = room;
        room.Changed += OnRoomChanged;
        OnRoomChanged();
    }

    /// <summary>The page is gone: the room goes back to waiting, unless the campaign this page created took it over.</summary>
    public void Leave()
    {
        if (_room is null)
            return;
        _room.Changed -= OnRoomChanged;
        if (_room.DmRoleGiver == _giveRole)
            _room.DmRoleGiver = null;
        if (_roomHost is { } host && host.CreationHandler == _creationHandler)
            host.CreationHandler = null;
        _roomHost?.DetachCampaign(this);
        _room = null;
        _roomHost = null;
    }

    /// <summary>The portraits picked on this PC while making the characters, by character name, to keep with the new campaign.</summary>
    public IReadOnlyDictionary<string, byte[]> OwnPortraits =>
        Party.Where(p => !p.IsRemote && p.PortraitBytes is not null && !string.IsNullOrWhiteSpace(p.Name))
            .GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().PortraitBytes!, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The character the host made for themselves while a player in the room sets the campaign up to run it: the host sits
    /// with it at once when the campaign opens. Null when the host runs the game.
    /// </summary>
    public string? HostCharacter =>
        DmParticipantId is null ? null : Party.FirstOrDefault(p => !p.IsRemote && !string.IsNullOrWhiteSpace(p.Name))?.Name.Trim();

    /// <summary>Who in the room plays which new character, by participant id, for the table the campaign opens.</summary>
    public IReadOnlyDictionary<string, string> RoomSeats =>
        InParty.Where(p => p.IsRemote && p.IsRemoteReady).ToDictionary(p => p.RemoteId!, p => p.RemoteCharacter!.Name);

    public const string HostRuns = "Yo, desde esta PC";

    /// <summary>Who runs a campaign a person runs: the host, or someone in the room from their own app.</summary>
    public ObservableCollection<string> DmRunners { get; } = [HostRuns];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DmRunnerHint))]
    private string _dmRunner = HostRuns;

    /// <summary>The room is open and a person runs the campaign: the host can leave it to a player from the start.</summary>
    public bool CanPickDmRunner => IsHumanDm && IsInRoom;

    public string DmRunnerHint => DmParticipantId is null
        ? "Dirigís vos desde esta PC."
        : $"{DmRunner} dirige desde su app: completa los datos de la campaña y la crea, y después tiene la misma mesa que tendrías vos. La campaña, la sala y Claude quedan en esta PC y vos armás tu personaje y jugás como uno más.";

    /// <summary>The participant who will run the new campaign from their app, or null for the host.</summary>
    public string? DmParticipantId =>
        CanPickDmRunner && DmRunner != HostRuns ? _roomParticipants.FirstOrDefault(p => p.Name == DmRunner)?.Id : null;

    /// <summary>The room's participants while this form owns the room.</summary>
    private IReadOnlyList<LobbyParticipantInfo> _roomParticipants = [];

    /// <summary>The characters that go in the party: the DM's participant has no slot, so it is all of them.</summary>
    private IEnumerable<CharacterEditorViewModel> InParty => Party.Where(p => DmParticipantId is not { } dm || p.RemoteId != dm);

    /// <summary>The room is open and its participants make characters for this campaign.</summary>
    public bool IsInRoom => _roomHost is not null;

    /// <summary>With the room open, the number picked is this PC's characters; the room's players come on top.</summary>
    public string PartySizeLabel => IsInRoom ? "Personajes de esta PC" : IsHumanDm ? "Personajes de los jugadores" : "Personajes en el grupo";

    /// <summary>What the room adds to the party, for the settings step: "Ana y Leo arman su personaje en su app".</summary>
    public string? RoomHint
    {
        get
        {
            if (_roomHost is null)
                return null;
            var players = InParty.Where(p => p.IsRemote).Select(p => p.RemotePlayer!).ToList();
            return players.Count switch
            {
                0 => "Sala online abierta: los que entren arman su personaje en su app y se suman al grupo.",
                1 => $"Sala online: {players[0]} arma su personaje en su app y se suma a los de esta PC.",
                _ => $"Sala online: {string.Join(", ", players.SkipLast(1))} y {players[^1]} arman su personaje en su app y se suman a los de esta PC.",
            };
        }
    }

    private void OnRoomChanged()
    {
        if (_room is null)
            return;
        var host = _room.Host is { IsRoom: true, IsOpen: true } open ? open : null;
        if (host != _roomHost)
        {
            _roomHost = host;
            _creator = null;
            // A room opened (or opened again) while the form is up starts with this campaign.
            host?.StartCreating(this, ToSettings());
        }
        SyncRemoteMembers();
    }

    /// <summary>
    /// One slot per participant, showing the character they sent once they send it. The one who will run the game has none:
    /// the DM plays no character.
    /// </summary>
    private void SyncRemoteMembers()
    {
        // The app runs this on its one UI thread; a context that runs posted work on several threads (as the tests' does)
        // must not add the same participant twice.
        lock (_syncingMembers)
            SyncRemoteMembersNow();
    }

    private readonly object _syncingMembers = new();

    private void SyncRemoteMembersNow()
    {
        _roomParticipants = _roomHost?.IsOwnedBy(this) == true ? _roomHost.Participants : [];
        var dm = DmParticipantId;
        var participants = _roomParticipants.Where(x => x.Id != dm).ToList();
        var sent = _roomHost?.Submissions.ToDictionary(s => s.ParticipantId, s => s.Character) ?? [];
        foreach (var gone in Party.Where(p => p.IsRemote && participants.All(x => x.Id != p.RemoteId)).ToList())
            Party.Remove(gone);
        foreach (var participant in participants.Where(x => Party.All(p => p.RemoteId != x.Id)))
            Party.Add(CharacterEditorViewModel.ForRemote(Party.Count + 1, participant.Id, participant.Name, _generators, _roller, ToSettings));
        foreach (var remote in Party.Where(p => p.IsRemote))
            remote.ShowRemote(sent.GetValueOrDefault(remote.RemoteId!));
        Renumber();
        if (SelectedMember is not null && !Party.Contains(SelectedMember))
            SelectedMember = Party.FirstOrDefault();
        // Only the ones that left go, so the combo keeps whoever was picked.
        var runners = _roomParticipants.Select(p => p.Name).Prepend(HostRuns).ToList();
        for (var i = DmRunners.Count - 1; i >= 0; i--)
        {
            if (!runners.Contains(DmRunners[i]))
                DmRunners.RemoveAt(i);
        }
        foreach (var runner in runners.Where(r => !DmRunners.Contains(r)))
            DmRunners.Add(runner);
        if (DmRunner is null || !DmRunners.Contains(DmRunner))
            DmRunner = HostRuns;
        SyncCreator();
        PublishCreation();
        OnPropertyChanged(nameof(IsInRoom));
        OnPropertyChanged(nameof(CanPickDmRunner));
        OnPropertyChanged(nameof(DmRunnerHint));
        OnPropertyChanged(nameof(RoomHint));
        OnPropertyChanged(nameof(PartySizeLabel));
        OnPropertyChanged(nameof(HasNextMember));
    }

    private void Renumber()
    {
        for (var i = 0; i < Party.Count; i++)
            Party[i].Number = i + 1;
    }

    public IReadOnlyList<Option<CampaignLength>> LengthOptions { get; } =
    [
        new(CampaignLength.OneShot, "One-shot (una sesión)"),
        new(CampaignLength.Short, "Corta (3 a 5 sesiones)"),
        new(CampaignLength.Medium, "Media (6 a 12 sesiones)"),
        new(CampaignLength.Long, "Larga (abierta)"),
    ];

    public IReadOnlyList<Option<CampaignTone>> ToneOptions { get; } =
    [
        new(CampaignTone.Dark, "Oscura"),
        new(CampaignTone.Heroic, "Heroica"),
        new(CampaignTone.Lighthearted, "Liviana"),
    ];

    public IReadOnlyList<Option<CampaignDifficulty>> DifficultyOptions { get; } =
    [
        new(CampaignDifficulty.Easy, "Fácil"),
        new(CampaignDifficulty.Normal, "Normal"),
        new(CampaignDifficulty.Hard, "Difícil"),
        new(CampaignDifficulty.Deadly, "Mortal"),
    ];

    /// <summary>New campaigns play by 2024 unless the player picks 2014.</summary>
    public IReadOnlyList<Option<RulesEdition>> EditionOptions { get; } =
    [
        new(RulesEdition.Revised2024, "D&D 5.5e (2024)"),
        new(RulesEdition.Classic2014, "D&D 5e (2014)"),
    ];

    /// <summary>Claude runs the game unless the player picks to run it themselves.</summary>
    public IReadOnlyList<Option<DmKind>> DmOptions { get; } =
    [
        new(DmKind.Claude, "Claude es el DM"),
        new(DmKind.Human, "Yo soy el DM (Claude me asiste)"),
    ];

    /// <summary>Who runs the game. A person running it plays no character; the room's players bring theirs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PartySizeOptions), nameof(IsHumanDm), nameof(PartySizeLabel), nameof(CanPickDmRunner), nameof(DmRunnerHint))]
    private Option<DmKind> _dm;

    public bool IsHumanDm => Dm.Value == DmKind.Human;

    partial void OnDmChanged(Option<DmKind> value)
    {
        if (!IsHumanDm && PartySize < CampaignSettings.MinPartySize)
            PartySize = CampaignSettings.MinPartySize;
        SyncCreator();
    }

    /// <summary>A person who runs the game may make no character here and wait for the room's players to bring theirs.</summary>
    public IReadOnlyList<int> PartySizeOptions =>
        Enumerable.Range(IsHumanDm ? 0 : CampaignSettings.MinPartySize, CampaignSettings.MaxPartySize + (IsHumanDm ? 1 : 0)).ToList();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private string _name = "";

    [ObservableProperty]
    private string _premise = "";

    [ObservableProperty]
    private Option<CampaignLength> _length;

    [ObservableProperty]
    private Option<CampaignTone> _tone;

    [ObservableProperty]
    private Option<CampaignDifficulty> _difficulty;

    [ObservableProperty]
    private Option<RulesEdition> _edition;

    [ObservableProperty]
    private int _partySize = 1;

    [ObservableProperty]
    private int _startingLevel = 1;

    /// <summary>False on the settings step, true on the party step.</summary>
    [ObservableProperty]
    private bool _isPartyStep;

    public ObservableCollection<string> Errors { get; } = [];

    public ObservableCollection<CharacterEditorViewModel> Party { get; } = [];

    /// <summary>The zoom of the full sheet a player sent from their app, shown whole while the campaign is made.</summary>
    public SheetZoomViewModel SheetZoom { get; } = new();

    /// <summary>The character being edited; the others wait in the tabs above.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextMember))]
    private CharacterEditorViewModel? _selectedMember;

    public bool HasNextMember => SelectedMember is not null && Party.IndexOf(SelectedMember) < Party.Count - 1;

    [RelayCommand]
    private void SelectMember(CharacterEditorViewModel? member)
    {
        if (member is not null)
            SelectedMember = member;
    }

    [RelayCommand]
    private void NextMember()
    {
        if (HasNextMember)
            SelectedMember = Party[Party.IndexOf(SelectedMember!) + 1];
    }

    partial void OnStartingLevelChanged(int value)
    {
        foreach (var member in Party)
            member.OnLevelChanged();
    }

    partial void OnEditionChanged(Option<RulesEdition> value)
    {
        foreach (var member in Party)
            member.OnEditionChanged();
    }

    public IReadOnlyList<Option<PillarWeight>> PillarOptions { get; } =
    [
        new(PillarWeight.Normal, "Normal"),
        new(PillarWeight.Low, "Poco"),
        new(PillarWeight.High, "Mucho"),
    ];

    public IReadOnlyList<Option<CampaignStructure>> StructureOptions { get; } =
    [
        new(CampaignStructure.Any, "La que pida la historia"),
        new(CampaignStructure.Linear, "Lineal (capítulo tras capítulo)"),
        new(CampaignStructure.Sandbox, "Mundo abierto (sandbox)"),
        new(CampaignStructure.Episodic, "Episodios sueltos"),
        new(CampaignStructure.Intrigue, "Intriga de facciones"),
    ];

    public IReadOnlyList<Option<MagicLevel>> MagicOptions { get; } =
    [
        new(MagicLevel.Normal, "Normal"),
        new(MagicLevel.Low, "Baja (rara y temida)"),
        new(MagicLevel.High, "Alta (común y maravillosa)"),
    ];

    public IReadOnlyList<Option<CharacterDeath>> DeathOptions { get; } =
    [
        new(CharacterDeath.ByDifficulty, "Según la dificultad"),
        new(CharacterDeath.Never, "Nunca"),
        new(CharacterDeath.Rare, "Rara"),
        new(CharacterDeath.Possible, "Posible"),
        new(CharacterDeath.Frequent, "Frecuente"),
    ];

    public IReadOnlyList<Option<ReplyLength>> ReplyOptions { get; } =
    [
        new(ReplyLength.Normal, "Normales"),
        new(ReplyLength.Short, "Breves"),
        new(ReplyLength.Long, "Descriptivas"),
    ];

    [ObservableProperty]
    private string _setting = "";

    [ObservableProperty]
    private Option<PillarWeight> _combat;

    [ObservableProperty]
    private Option<PillarWeight> _exploration;

    [ObservableProperty]
    private Option<PillarWeight> _social;

    [ObservableProperty]
    private Option<CampaignStructure> _structure;

    [ObservableProperty]
    private Option<MagicLevel> _magic;

    [ObservableProperty]
    private Option<CharacterDeath> _death;

    [ObservableProperty]
    private Option<ReplyLength> _replies;

    [ObservableProperty]
    private string _wanted = "";

    [ObservableProperty]
    private string _lines = "";

    [ObservableProperty]
    private string _veils = "";

    [ObservableProperty]
    private string _inspirations = "";

    [ObservableProperty]
    private string _aboutPlayers = "";

    /// <summary>The preferences panel is open on the settings step.</summary>
    [ObservableProperty]
    private bool _showPreferences;

    /// <summary>Claude drafts the campaign's notebook (plan, world, NPCs) before it starts, with ideas from the player's books.</summary>
    [ObservableProperty]
    private bool _planWithClaude = true;

    public bool CanPlan => IsCreatorApp ? _remoteCanPlan : _planners is not null && _notebooks is not null;

    /// <summary>Claude is drafting the plan.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    private bool _isPlanning;

    public CampaignPreferences ToPreferences() => new()
    {
        Setting = Setting.Trim(),
        Combat = Combat.Value,
        Exploration = Exploration.Value,
        Social = Social.Value,
        Structure = Structure.Value,
        Magic = Magic.Value,
        Death = Death.Value,
        Replies = Replies.Value,
        Wanted = Wanted.Trim(),
        Lines = Lines.Trim(),
        Veils = Veils.Trim(),
        Inspirations = Inspirations.Trim(),
        AboutPlayers = AboutPlayers.Trim(),
    };

    public CampaignSettings ToSettings() => new()
    {
        Preferences = ToPreferences(),
        Name = Name.Trim(),
        Premise = Premise.Trim(),
        Length = Length.Value,
        Tone = Tone.Value,
        Difficulty = Difficulty.Value,
        PartySize = PartySize,
        StartingLevel = StartingLevel,
        Edition = Edition.Value,
        Dm = Dm.Value,
    };

    private bool CanGoNext() => !IsCreatorApp && (IsRemoteCreating || !string.IsNullOrWhiteSpace(Name));

    /// <summary>
    /// Checks the settings and shows one sheet per party member, keeping sheets already filled in. While a player in the room
    /// sets the campaign up, the host goes on to their character with whatever the fields say now.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next()
    {
        Errors.Clear();
        if (!IsRemoteCreating)
        {
            foreach (var error in ToSettings().Validate())
                Errors.Add(error);
            if (Errors.Count > 0)
                return;
        }
        ShowParty();
    }

    /// <summary>One sheet per party member, keeping sheets already filled in.</summary>
    private void ShowParty()
    {
        // This PC's characters come first; the room's participants keep their slots after them.
        var local = Party.Where(p => !p.IsRemote).ToList();
        while (local.Count > PartySize)
        {
            Party.Remove(local[^1]);
            local.RemoveAt(local.Count - 1);
        }
        while (local.Count < PartySize)
        {
            var number = local.Count + 1;
            CharacterEditorViewModel? editor = null;
            // The first character is the player's; the rest start as companions the DM plays.
            editor = new CharacterEditorViewModel(number, _generators, _roller, ToSettings,
                () => Party.Where(p => p != editor && !string.IsNullOrWhiteSpace(p.Name) && (!p.IsRemote || p.IsRemoteReady))
                    .Select(p => p.ToCharacter()).ToList(),
                number == 1 || IsHumanDm ? CharacterController.Player : CharacterController.Claude);
            editor.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CharacterEditorViewModel.Name))
                    PublishCreation();
            };
            Party.Insert(local.Count, editor);
            local.Add(editor);
        }
        Renumber();
        if (SelectedMember is null || !Party.Contains(SelectedMember))
            SelectedMember = Party.FirstOrDefault();
        OnPropertyChanged(nameof(HasNextMember));
        IsPartyStep = true;
        PublishCreation();
    }

    [RelayCommand]
    private void Back()
    {
        Errors.Clear();
        IsPartyStep = false;
    }

    public IReadOnlyList<string> ValidateParty()
    {
        var errors = InParty.Where(p => p.IsRemote && !p.IsRemoteReady).Select(p => $"Falta que {p.RemotePlayer} termine su personaje y lo mande.").ToList();
        var characters = InParty.Where(p => !p.IsRemote || p.IsRemoteReady).Select(p => p.ToCharacter()).ToList();
        errors.AddRange(characters.SelectMany(c => c.Validate()));
        if (IsHumanDm && characters.Count == 0)
            errors.Add("El grupo no tiene personajes. Armá alguno acá o esperá a que los jugadores de la sala manden el suyo.");
        else if (!IsHumanDm && characters.Count > 0 && characters.All(c => c.Controller == CharacterController.Claude))
            errors.Add("Al menos un personaje tiene que manejarlo vos.");
        var repeated = characters.Where(c => c.Name.Length > 0).GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
        errors.AddRange(repeated.Select(name => $"Hay dos personajes que se llaman {name}."));
        return errors;
    }

    private bool CanCreate() => !IsPlanning && !IsRemoteCreating;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private Task CreateAsync() => IsCreatorApp ? CreateOnHostAsync() : CreateHereAsync();

    /// <summary>In the app of the player who sets the campaign up: the host's form checks it and makes it on the host's PC.</summary>
    private async Task CreateOnHostAsync()
    {
        Errors.Clear();
        _sendProblem = null;
        var settings = ToSettings();
        foreach (var error in settings.Validate())
            Errors.Add(error);
        if (LobbyHost.CheckCampaignTexts(settings) is { } refused)
            Errors.Add(refused);
        if (Errors.Count > 0)
            return;
        IsPlanning = true;
        try
        {
            await _sending;
            var result = await _send!(new LobbyCreationCommand("create", settings, PlanWithClaude));
            foreach (var problem in result.Problems ?? [])
                Errors.Add(problem);
        }
        catch (LobbyException ex)
        {
            Errors.Add(ex.Message);
        }
        finally
        {
            IsPlanning = false;
        }
    }

    /// <summary>Makes the campaign on this PC.</summary>
    private async Task CreateHereAsync()
    {
        // The room's characters count too.
        var settings = ToSettings() with { PartySize = InParty.Count() };
        Errors.Clear();
        foreach (var error in settings.Validate().Concat(ValidateParty()))
            Errors.Add(error);
        try
        {
            PlannerPrompt.EnsureAllowed(settings);
        }
        catch (DmModelException e)
        {
            Errors.Add("Las preferencias: " + e.Message);
        }
        if (Errors.Count == 0 && Party.Any(p => p.IsBusy))
            Errors.Add("Esperá a que Claude termine de armar el personaje.");
        if (Errors.Count > 0)
            return;

        var party = InParty.Select(p => p.ToCharacter()).ToList();
        IReadOnlyDictionary<Notebook.NotebookSection, string>? plan = null;
        if (PlanWithClaude && CanPlan)
        {
            var availability = _planners!.CreatePlanner();
            if (availability.Planner is null)
            {
                Errors.Add($"No puedo armar el plan: {availability.Problem} Destildá «Que Claude arme el plan» para crear la campaña sin él.");
                return;
            }
            IsPlanning = true;
            try
            {
                plan = await availability.Planner.PlanAsync(settings, party);
            }
            catch (DmModelException e)
            {
                Errors.Add($"No pude armar el plan: {e.Message} Reintentá, o destildá «Que Claude arme el plan» para crear la campaña sin él.");
                return;
            }
            finally
            {
                IsPlanning = false;
            }
        }

        var campaign = _factory.Create(settings, party);
        await _store.SaveAsync(campaign);
        if (_notebooks is not null)
        {
            try
            {
                _notebooks.Write(campaign.Id, Notebook.NotebookSection.Preferences, settings.Preferences.DescribeForNotebook(settings));
                if (plan is not null)
                    _notebooks.WriteDraft(campaign.Id, plan);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The DM writes the notebook from its first reply on; losing the draft only costs the plan.
            }
        }
        await _onCreated(campaign);
    }

    [RelayCommand]
    private void Cancel() => _onCancel();
}
