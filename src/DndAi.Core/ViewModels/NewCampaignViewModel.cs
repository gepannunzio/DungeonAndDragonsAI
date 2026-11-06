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
    private static readonly HashSet<string> RoomSettings =
        [nameof(Name), nameof(Premise), nameof(Length), nameof(Tone), nameof(Difficulty), nameof(StartingLevel), nameof(Edition), nameof(Dm)];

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
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is { } name && RoomSettings.Contains(name) && _roomHost is { } host)
                host.UpdateCreation(this, ToSettings());
        };
        if (room is not null)
            AttachRoom(room);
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
        _roomHost?.DetachCampaign(this);
        _room = null;
        _roomHost = null;
    }

    /// <summary>The portraits picked on this PC while making the characters, by character name, to keep with the new campaign.</summary>
    public IReadOnlyDictionary<string, byte[]> OwnPortraits =>
        Party.Where(p => !p.IsRemote && p.PortraitBytes is not null && !string.IsNullOrWhiteSpace(p.Name))
            .GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().PortraitBytes!, StringComparer.OrdinalIgnoreCase);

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
        : $"{DmRunner} dirige desde su app, con la misma mesa que tendrías vos; la campaña, la sala y Claude quedan en esta PC y vos jugás como uno más. Su personaje no entra al grupo.";

    /// <summary>The participant who will run the new campaign from their app, or null for the host.</summary>
    public string? DmParticipantId =>
        CanPickDmRunner && DmRunner != HostRuns ? Party.FirstOrDefault(p => p.IsRemote && p.RemotePlayer == DmRunner)?.RemoteId : null;

    /// <summary>The characters that go in the party: all but the slot of whoever runs the game from the room.</summary>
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
            var players = Party.Where(p => p.IsRemote).Select(p => p.RemotePlayer!).ToList();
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
            // A room opened (or opened again) while the form is up starts with this campaign.
            host?.StartCreating(this, ToSettings());
        }
        SyncRemoteMembers();
    }

    /// <summary>One slot per participant, showing the character they sent once they send it.</summary>
    private void SyncRemoteMembers()
    {
        var participants = _roomHost?.IsOwnedBy(this) == true ? _roomHost.Participants : [];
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
        var runners = Party.Where(p => p.IsRemote).Select(p => p.RemotePlayer!).Prepend(HostRuns).ToList();
        if (!runners.SequenceEqual(DmRunners))
        {
            DmRunners.Clear();
            foreach (var runner in runners)
                DmRunners.Add(runner);
        }
        if (!DmRunners.Contains(DmRunner))
            DmRunner = HostRuns;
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

    public bool CanPlan => _planners is not null && _notebooks is not null;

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

    private bool CanGoNext() => !string.IsNullOrWhiteSpace(Name);

    /// <summary>Checks the settings and shows one sheet per party member, keeping sheets already filled in.</summary>
    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next()
    {
        Errors.Clear();
        foreach (var error in ToSettings().Validate())
            Errors.Add(error);
        if (Errors.Count > 0)
            return;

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
            Party.Insert(local.Count, editor);
            local.Add(editor);
        }
        Renumber();
        if (SelectedMember is null || !Party.Contains(SelectedMember))
            SelectedMember = Party.FirstOrDefault();
        OnPropertyChanged(nameof(HasNextMember));
        IsPartyStep = true;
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

    private bool CanCreate() => !IsPlanning;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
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
        if (Errors.Count > 0 || Party.Any(p => p.IsBusy))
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
