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

    /// <param name="room">The online room, when it is open: its participants make their characters for this campaign.</param>
    public NewCampaignViewModel(ICampaignStore store, CampaignFactory factory, ICharacterGeneratorFactory generators, DiceRoller roller,
        Func<Campaign, Task> onCreated, Action onCancel, LobbyViewModel? room = null)
    {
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

    /// <summary>Who in the room plays which new character, by participant id, for the table the campaign opens.</summary>
    public IReadOnlyDictionary<string, string> RoomSeats =>
        Party.Where(p => p.IsRemote && p.IsRemoteReady).ToDictionary(p => p.RemoteId!, p => p.RemoteCharacter!.Name);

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
        OnPropertyChanged(nameof(IsInRoom));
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
    [NotifyPropertyChangedFor(nameof(PartySizeOptions), nameof(IsHumanDm), nameof(PartySizeLabel))]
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

    public CampaignSettings ToSettings() => new()
    {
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
        var errors = Party.Where(p => p.IsRemote && !p.IsRemoteReady).Select(p => $"Falta que {p.RemotePlayer} termine su personaje y lo mande.").ToList();
        var characters = Party.Where(p => !p.IsRemote || p.IsRemoteReady).Select(p => p.ToCharacter()).ToList();
        errors.AddRange(characters.SelectMany(c => c.Validate()));
        if (IsHumanDm && characters.Count == 0)
            errors.Add("El grupo no tiene personajes. Armá alguno acá o esperá a que los jugadores de la sala manden el suyo.");
        else if (!IsHumanDm && characters.Count > 0 && characters.All(c => c.Controller == CharacterController.Claude))
            errors.Add("Al menos un personaje tiene que manejarlo vos.");
        var repeated = characters.Where(c => c.Name.Length > 0).GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
        errors.AddRange(repeated.Select(name => $"Hay dos personajes que se llaman {name}."));
        return errors;
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        // The room's characters count too.
        var settings = ToSettings() with { PartySize = Party.Count };
        Errors.Clear();
        foreach (var error in settings.Validate().Concat(ValidateParty()))
            Errors.Add(error);
        if (Errors.Count > 0 || Party.Any(p => p.IsBusy))
            return;

        var campaign = _factory.Create(settings, Party.Select(p => p.ToCharacter()).ToList());
        await _store.SaveAsync(campaign);
        await _onCreated(campaign);
    }

    [RelayCommand]
    private void Cancel() => _onCancel();
}
