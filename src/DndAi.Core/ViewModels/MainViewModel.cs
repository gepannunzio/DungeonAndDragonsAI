using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>The window: a campaign list on the side and one page (home, new campaign, chat or settings) in the main area.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ICampaignStore _store;
    private readonly CampaignFactory _campaignFactory;
    private readonly ISettingsStore _settings;
    private readonly ApiKeyProvider _keys;
    private readonly IDungeonMasterFactory _dmFactory;
    private readonly ICharacterGeneratorFactory _generators;
    private readonly DiceRoller _roller = new();
    private readonly Func<string?, string?> _findClaude;
    private readonly Action<Appearance> _applyAppearance;
    private readonly ISpeaker? _speaker;
    private readonly Ambience.IAmbienceSource? _ambienceSource;
    private readonly Ambience.IMusicPlayer? _music;
    private readonly IImageGenerator? _images;
    private readonly string _imagesRoot;
    private readonly Lobby.LobbyRelayFactory? _lobbyRelays;
    private readonly Lobby.RemoteLobbyConnector _remoteLobbies;
    private readonly Notes.NotesStore _notes;
    private readonly Lobby.IRelayDeployer? _relayDeployer;
    private readonly ManualLibrary? _manuals;
    private readonly ITableAssistantFactory? _assistants;
    private readonly Combat.CreatureTranslationStore _creatureTranslations;
    private readonly Characters.SpellTranslator _spellTranslator;
    private readonly Notebook.NotebookStore? _notebooks;

    public MainViewModel(
        ICampaignStore store,
        CampaignFactory campaignFactory,
        ISettingsStore settings,
        ApiKeyProvider keys,
        IDungeonMasterFactory dmFactory,
        ICharacterGeneratorFactory generators,
        Func<string?, string?>? findClaude = null,
        Action<Appearance>? applyAppearance = null,
        ISpeaker? speaker = null,
        IImageGenerator? images = null,
        string? imagesRoot = null,
        Lobby.LobbyRelayFactory? lobbyRelays = null,
        Lobby.RemoteLobbyConnector? remoteLobbies = null,
        string? notesRoot = null,
        ManualLibrary? manuals = null,
        Ambience.IAmbienceSource? ambienceSource = null,
        Ambience.IMusicPlayer? music = null,
        Lobby.IRelayDeployer? relayDeployer = null,
        ITableAssistantFactory? assistants = null,
        Combat.CreatureTranslationStore? creatureTranslations = null,
        Notebook.NotebookStore? notebooks = null,
        Characters.SpellTranslationStore? spellTranslations = null)
    {
        _notebooks = notebooks;
        _creatureTranslations = creatureTranslations ?? new Combat.CreatureTranslationStore(Combat.CreatureTranslationStore.DefaultFolder);
        _relayDeployer = relayDeployer;
        _assistants = assistants ?? generators as ITableAssistantFactory;
        // One translator for every screen: a spell is asked once on this PC, whoever opens it.
        _spellTranslator = new Characters.SpellTranslator(AskClaudeAsync,
            spellTranslations ?? new Characters.SpellTranslationStore(Characters.SpellTranslationStore.DefaultFolder));
        _manuals = manuals;
        _ambienceSource = ambienceSource;
        _music = music;
        _notes = new Notes.NotesStore(notesRoot ?? Notes.NotesStore.DefaultRoot);
        _store = store;
        _campaignFactory = campaignFactory;
        _settings = settings;
        _keys = keys;
        _dmFactory = dmFactory;
        _generators = generators;
        _findClaude = findClaude ?? (path => ClaudeCliLocator.Find(path));
        _applyAppearance = applyAppearance ?? (_ => { });
        _speaker = speaker;
        _images = images;
        _imagesRoot = imagesRoot ?? ImageStudio.DefaultRoot;
        _lobbyRelays = lobbyRelays;
        _remoteLobbies = remoteLobbies ?? ((relay, code, ct) => Lobby.RelayRemoteLobby.ConnectAsync(relay, code, cancellationToken: ct));
        _isSidebarHidden = settings.Load().SidebarHidden;
        Room = LobbyViewModel.Room(lobbyRelays, () =>
        {
            var room = Lobby.LobbyHost.Room(roller: _roller);
            room.Generator = GenerateForRoomAsync;
            room.GearSuggester = SuggestGearForRoomAsync;
            room.Assistant = AskClaudeAsync;
            return room;
        });
        Room.Changed += OnRoomChanged;
    }

    /// <summary>
    /// The online room, opened from the side bar before picking a campaign: friends join it from their app, make their
    /// characters for a new campaign or take one of a saved campaign's, and it follows whatever campaign is open.
    /// </summary>
    public LobbyViewModel Room { get; }

    /// <summary>
    /// A room opened while the new campaign form is up starts with it. A campaign that is open without others at its own
    /// lobby moves to the room, keeping what the player was typing.
    /// </summary>
    private void OnRoomChanged()
    {
        if (!Room.IsOpen || Room.Host is not { Stage: Lobby.LobbyStage.Waiting })
            return;
        if (CurrentPage is NewCampaignViewModel form)
            form.AttachRoom(Room);
        else if (CurrentPage is ChatViewModel { CanMoveToRoom: true } chat)
            _ = OpenChatAsync(chat.Campaign, input: chat.Input);
    }

    /// <summary>Claude makes a character on this PC for a player in the room, with the engine chosen in settings.</summary>
    private Task<Characters.Character> GenerateForRoomAsync(Characters.CharacterRequest request, CancellationToken cancellationToken)
    {
        var (generator, problem) = _generators.CreateGenerator();
        return generator is null
            ? throw new DmModelException(problem ?? "No hay un motor listo para crear personajes.")
            : generator.GenerateAsync(request, cancellationToken);
    }

    /// <summary>Claude helps at a table a person runs, on this PC, with the engine chosen in settings: the DM and the room's players.</summary>
    private Task<string> AskClaudeAsync(AssistantRequest request, CancellationToken cancellationToken)
    {
        var (assistant, problem) = _assistants?.CreateAssistant() ?? new AssistantAvailability(null, "Claude no está disponible en esta PC.");
        return assistant is null
            ? throw new DmModelException(problem ?? "No hay un motor listo para Claude.")
            : assistant.AskAsync(request, cancellationToken);
    }

    /// <summary>Claude suggests equipment and spells on this PC for a character a player in the room is making.</summary>
    private Task<Characters.GearSuggestion> SuggestGearForRoomAsync(Characters.GearRequest request, CancellationToken cancellationToken)
    {
        var (generator, problem) = _generators.CreateGenerator();
        return generator is null
            ? throw new DmModelException(problem ?? "No hay un motor listo para crear personajes.")
            : generator.SuggestGearAsync(request, cancellationToken);
    }


    /// <summary>Whether the campaign list slides away to leave the whole window to the game. Remembered between sessions.</summary>
    [ObservableProperty]
    private bool _isSidebarHidden;

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarHidden = !IsSidebarHidden;
        _settings.Save(_settings.Load() with { SidebarHidden = IsSidebarHidden });
    }

    public ObservableCollection<CampaignSummary> Campaigns { get; } = [];

    /// <summary>The page shown in the main area. Null shows the welcome page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanBeImmersive))]
    [NotifyCanExecuteChangedFor(nameof(ToggleImmersiveCommand))]
    private object? _currentPage;

    /// <summary>Leaving a campaign closes its lobby, so nobody keeps playing a game the host is no longer in.</summary>
    /// Leaving someone else's table the same way gives the character back to its host. Any page change leaves the immersive mode.
    partial void OnCurrentPageChanged(object? oldValue, object? newValue)
    {
        if (ReferenceEquals(oldValue, newValue))
            return;
        if (oldValue is IImmersivePage old)
            old.Immersive.IsOn = false;
        if (newValue is ISpellCardsHost cards)
            cards.SpellCards.Translator ??= _spellTranslator;
        IsImmersive = false;
        _ = Leave(oldValue);
    }

    /// <summary>
    /// The immersive mode (F11): the window fills the screen, the campaign list hides and the page keeps only its story.
    /// Only a page that tells a story has it (the chat with Claude, a table joined from afar); never remembered between sessions.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExitImmersiveCommand))]
    private bool _isImmersive;

    public bool CanBeImmersive => CurrentPage is IImmersivePage;

    partial void OnIsImmersiveChanged(bool value)
    {
        if (CurrentPage is IImmersivePage page)
            page.Immersive.IsOn = value;
    }

    [RelayCommand(CanExecute = nameof(CanBeImmersive))]
    private void ToggleImmersive() => IsImmersive = !IsImmersive && CanBeImmersive;

    /// <summary>Esc: back to the window as it was. Only while immersive, so Esc keeps its other uses.</summary>
    [RelayCommand(CanExecute = nameof(IsImmersive))]
    private void ExitImmersive() => IsImmersive = false;

    private static Task Leave(object? page) => page switch
    {
        ChatViewModel chat => chat.LeaveAsync(),
        DmTableViewModel table => table.LeaveAsync(),
        NewCampaignViewModel form => Leave(form),
        RemoteTableViewModel table => table.LeaveCommand.ExecuteAsync(null),
        JoinGameViewModel join => join.CloseAsync(),
        _ => Task.CompletedTask,
    };

    private static Task Leave(NewCampaignViewModel form)
    {
        form.Leave();
        return Task.CompletedTask;
    }

    /// <summary>Called when the window closes: the open page lets go of its table, and the room closes for everyone.</summary>
    public async Task ShutdownAsync()
    {
        await Leave(CurrentPage);
        await Room.CloseAsync();
    }

    /// <summary>"Unirse a una partida": sit at a friend's table with the invite they sent.</summary>
    [RelayCommand]
    private void JoinGame()
    {
        if (CurrentPage is JoinGameViewModel or RemoteTableViewModel)
            return;
        var join = new JoinGameViewModel(_remoteLobbies, _settings, () => new NarratorViewModel(_speaker, _settings.Load), _notes,
            () => new AmbienceViewModel(_ambienceSource, _music, _settings));
        join.Joined += table =>
        {
            table.Left += () =>
            {
                if (CurrentPage == table)
                    CurrentPage = null;
            };
            CurrentPage = table;
            table.Start();
        };
        CurrentPage = join;
    }

    /// <summary>What is missing to play with the engine chosen in settings, or null when it is ready.</summary>
    [ObservableProperty]
    private string? _setupProblem;

    public async Task InitializeAsync()
    {
        CheckSetup();
        await RefreshAsync();
        if (SetupProblem is not null)
        {
            ShowSettings();
            (CurrentPage as SettingsViewModel)?.Show(SettingsPage.DungeonMaster);
        }
        else if (_relayDeployer is not null && _settings.Load() is { RelayUrl.Length: 0, RelaySetupOffered: false })
        {
            // The first start: online play is set up now, once, so opening a room later just works.
            ShowRelaySetup();
        }
    }

    /// <summary>Publishing the room server to the host's Cloudflare account, from the first start or from Configuración.</summary>
    [RelayCommand]
    private void ShowRelaySetup()
    {
        if (_relayDeployer is not null)
            CurrentPage = new RelaySetupViewModel(_relayDeployer, _settings, GoHome);
    }

    private void CheckSetup()
    {
        var settings = _settings.Load();
        SetupProblem = settings.Engine switch
        {
            DmEngine.ClaudeCode when _findClaude(settings.ClaudeExecutablePath) is null => "No encontré Claude Code.",
            DmEngine.Api when _keys.GetApiKey() is null => "Falta configurar la API key.",
            _ => null,
        };
    }

    public async Task RefreshAsync()
    {
        var list = await _store.ListAsync();
        var now = DateTimeOffset.Now;
        Campaigns.Clear();
        foreach (var summary in list)
            Campaigns.Add(Dressed(summary, now));
        HasCampaigns = Campaigns.Count > 0;
    }

    /// <summary>Whether there is any campaign: the home page shows their cards, else a welcome with the ways to start.</summary>
    [ObservableProperty]
    private bool _hasCampaigns;

    /// <summary>A campaign's card: its cover and portraits from its pictures folder, its last session from the notebook.</summary>
    private CampaignSummary Dressed(CampaignSummary summary, DateTimeOffset now) =>
        summary.Pictured(ImageFolder(summary.Id)) with
        {
            LastSession = _notebooks is null ? null : CampaignSummary.SessionTitle(_notebooks.Read(summary.Id, Notebook.NotebookSection.Sessions)),
            LastPlayed = CampaignSummary.Since(summary.UpdatedAt, now),
        };

    [RelayCommand]
    private void NewCampaign()
    {
        NewCampaignViewModel? form = null;
        form = new NewCampaignViewModel(_store, _campaignFactory, _generators, _roller,
            campaign => OpenNewCampaignAsync(campaign, form!.RoomSeats, form.OwnPortraits, form.DmParticipantId, form.HostCharacter), GoHome, Room,
            planners: _generators as ICampaignPlannerFactory, notebooks: _notebooks);
        CurrentPage = form;
    }

    /// <summary>«Partida rápida»: a one-shot with a ready-made hero, saved and opened at once.</summary>
    [RelayCommand]
    private void OpenQuickGame() => CurrentPage = new QuickGameViewModel(_campaignFactory, async campaign =>
    {
        // The list tells two games with the same hook apart (the name is not in the DM's prompt).
        campaign.Settings = campaign.Settings with { Name = QuickGame.FreeName(campaign.Settings.Name, (await _store.ListAsync()).Select(c => c.Name)) };
        await _store.SaveAsync(campaign);
        await RefreshAsync();
        await OpenChatAsync(campaign);
    }, GoHome);

    [RelayCommand]
    private async Task OpenCampaignAsync(CampaignSummary? summary)
    {
        if (summary is null)
            return;
        var campaign = await _store.LoadAsync(summary.Id);
        if (campaign is null)
        {
            await RefreshAsync();
            return;
        }
        await OpenChatAsync(campaign);
    }

    [RelayCommand]
    private async Task DeleteCampaignAsync(CampaignSummary? summary)
    {
        if (summary is null)
            return;
        await _store.DeleteAsync(summary.Id);
        ImageStudio.DeleteFolder(ImageFolder(summary.Id));
        if ((CurrentPage as ChatViewModel)?.Campaign.Id == summary.Id || (CurrentPage as DmTableViewModel)?.Campaign.Id == summary.Id)
            CurrentPage = null;
        await RefreshAsync();
    }

    /// <summary>
    /// Packs a campaign in one file to share (<see cref="CampaignArchive"/>): the campaign, its pictures and the DM's notebook,
    /// never the player's own notes. Returns what went wrong, or null once the file is written.
    /// </summary>
    public async Task<string?> ExportCampaignAsync(CampaignSummary? summary, string path)
    {
        if (summary is null)
            return null;
        try
        {
            var campaign = OpenCampaign(summary.Id) ?? await _store.LoadAsync(summary.Id);
            if (campaign is null)
                return "No encontré la campaña.";
            var notebook = _notebooks is null
                ? null
                : Notebook.NotebookSections.All.ToDictionary(s => s, s => _notebooks.Read(campaign.Id, s));
            var temp = path + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await CampaignArchive.WriteAsync(campaign, ImageFolder(campaign.Id), notebook, stream);
            }
            File.Move(temp, path, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"No pude guardar el archivo: {ex.Message}";
        }
    }

    /// <summary>
    /// Writes the campaign as a book (<see cref="CampaignBook"/>): one HTML page with its chapters, pictures and the
    /// given fonts inside, for the browser to print or save as PDF. Made on this PC, without Claude. Returns what went
    /// wrong, or null once the file is written.
    /// </summary>
    public async Task<string?> WriteCampaignBookAsync(CampaignSummary? summary, string path, IReadOnlyList<BookFont>? fonts = null)
    {
        if (summary is null)
            return null;
        try
        {
            var campaign = OpenCampaign(summary.Id) ?? await _store.LoadAsync(summary.Id);
            if (campaign is null)
                return "No encontré la campaña.";
            var folder = ImageFolder(campaign.Id);
            var book = CampaignBook.Read(campaign, folder);
            // The pictures are read (and made smaller) away from the screen's thread: a long campaign has many.
            var html = await Task.Run(() => CampaignBook.Html(book, BookPicture, fonts));
            var temp = path + ".tmp";
            await File.WriteAllTextAsync(temp, html, new System.Text.UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"No pude guardar el libro: {ex.Message}";
        }
    }

    /// <summary>A picture for the book, made smaller when it is big; null leaves it out.</summary>
    private static byte[]? BookPicture(string path)
    {
        try
        {
            return ImageFiles.Read(path);
        }
        catch (Exception ex) when (ex is ImageImportException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Adds a campaign someone shared (a file made by <see cref="ExportCampaignAsync"/>) to the list, as a new campaign, and opens it.
    /// With <paramref name="fromTheStart"/> it comes unplayed: same world, party and plan, to play from the beginning.
    /// Returns what went wrong, or null.
    /// </summary>
    public async Task<string?> ImportCampaignAsync(string path, bool fromTheStart = false)
    {
        CampaignPackage package;
        try
        {
            await using var stream = File.OpenRead(path);
            package = await CampaignArchive.ReadAsync(stream, fromTheStart);
        }
        catch (CampaignArchiveException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"No pude abrir el archivo: {ex.Message}";
        }

        var campaign = package.Campaign;
        var name = string.Join(' ', campaign.Settings.Name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > MaxCampaignName)
            name = name[..MaxCampaignName].TrimEnd();
        campaign.Settings = campaign.Settings with { Name = CampaignArchive.FreeName(name, (await _store.ListAsync()).Select(c => c.Name)) };
        try
        {
            if (package.Images.Count > 0)
            {
                var folder = ImageFolder(campaign.Id);
                Directory.CreateDirectory(folder);
                foreach (var (file, bytes) in package.Images)
                    await File.WriteAllBytesAsync(Path.Combine(folder, file), bytes);
            }
            foreach (var (section, text) in package.Notebook)
                _notebooks?.Write(campaign.Id, section, text);
            await _store.SaveAsync(campaign);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ImageStudio.DeleteFolder(ImageFolder(campaign.Id));
            return $"No pude guardar la campaña importada: {ex.Message}";
        }
        await RefreshAsync();
        await OpenChatAsync(campaign);
        return null;
    }

    /// <summary>The campaign open on screen, if it is that one: its object is newer than the saved file.</summary>
    private Campaign? OpenCampaign(Guid id) => CurrentPage switch
    {
        ChatViewModel chat when chat.Campaign.Id == id => chat.Campaign,
        DmTableViewModel table when table.Campaign.Id == id => table.Campaign,
        _ => null,
    };

    public const int MaxCampaignName = 80;

    /// <summary>
    /// Gives a campaign a new name, the one open in the chat included. Only the name in the list and the chat's title change;
    /// the DM's conversation is never rebuilt. Returns what is wrong with the name, or null once it is saved.
    /// </summary>
    public async Task<string?> RenameCampaignAsync(CampaignSummary? summary, string? name)
    {
        if (summary is null)
            return null;
        var clean = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0)
            return "La campaña necesita un nombre.";
        if (clean.Length > MaxCampaignName)
            return $"El nombre puede tener hasta {MaxCampaignName} letras.";
        if (clean == summary.Name)
            return null;
        try
        {
            if (CurrentPage is ChatViewModel chat && chat.Campaign.Id == summary.Id)
            {
                chat.Rename(clean);
                await _store.SaveAsync(chat.Campaign);
            }
            else if (CurrentPage is DmTableViewModel table && table.Campaign.Id == summary.Id)
            {
                table.Rename(clean);
                await _store.SaveAsync(table.Campaign);
            }
            else if (await _store.LoadAsync(summary.Id) is { } campaign)
            {
                campaign.Settings = campaign.Settings with { Name = clean };
                await _store.SaveAsync(campaign);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"No pude guardar el nombre nuevo: {ex.Message}";
        }
        await RefreshAsync();
        return null;
    }

    [RelayCommand]
    private void ShowSettings() =>
        CurrentPage = new SettingsViewModel(_settings, _keys, () =>
        {
            CheckSetup();
            GoHome();
        }, _findClaude, _applyAppearance, _speaker, _images, manuals: _manuals, setupRelay: _relayDeployer is null ? null : ShowRelaySetup);

    [RelayCommand]
    private void GoHome() => CurrentPage = null;

    private async Task OpenNewCampaignAsync(Campaign campaign, IReadOnlyDictionary<string, string> roomSeats,
        IReadOnlyDictionary<string, byte[]>? portraits = null, string? dmParticipant = null, string? hostCharacter = null)
    {
        // The portraits picked while making the characters go in the campaign's pictures, where the sheets find them.
        foreach (var (name, bytes) in portraits ?? new Dictionary<string, byte[]>())
        {
            try
            {
                ImageFiles.SaveOwnPortrait(ImageFolder(campaign.Id), name, bytes);
            }
            catch (ImageImportException)
            {
                // The sheet can still take one later from «📷 Imagen propia».
            }
        }
        await RefreshAsync();
        await OpenChatAsync(campaign, roomSeats);
        // The host left it to a player in the room from the start: they run it from their app, and the host plays.
        if (dmParticipant is not null && CurrentPage is DmTableViewModel table && await table.GiveDmRoleToAsync(dmParticipant, hostCharacter) is { } refused)
            table.Status = refused;
    }

    /// <summary>Each campaign keeps its pictures in its own folder.</summary>
    private string ImageFolder(Guid campaignId) => Path.Combine(_imagesRoot, campaignId.ToString("N"));

    private async Task OpenChatAsync(Campaign campaign, IReadOnlyDictionary<string, string>? roomSeats = null, string input = "")
    {
        if (campaign.IsHumanDm)
        {
            // A person runs it: their table follows the online room, open now or later.
            CurrentPage = new DmTableViewModel(campaign, _roller, room: Room, roomSeats: roomSeats, save: c => _store.SaveAsync(c), notes: _notes,
                sheetZoom: new SheetZoomViewModel(_settings), assistant: AskClaudeAsync,
                images: new ImageStudio(_images, _settings.Load, ImageFolder(campaign.Id)), creatureTranslations: _creatureTranslations, notebook: _notebooks,
                // While a player in the room runs it, the host plays from the same app a joined player has.
                hostPlayer: (lobby, token, first, reconnect) => new RemoteTableViewModel(lobby, token, first, reconnect,
                    new NarratorViewModel(_speaker, _settings.Load), notes: _notes, ambience: new AmbienceViewModel(_ambienceSource, _music, _settings),
                    sheetZoom: new SheetZoomViewModel(_settings))) { Input = input };
            await RefreshAsync();
            return;
        }
        // With the room open, the campaign plays in it; otherwise it can open a lobby of its own.
        var chat = new ChatViewModel(campaign, _dmFactory, _roller, narrator: new NarratorViewModel(_speaker, _settings.Load),
            images: new ImageStudio(_images, _settings.Load, ImageFolder(campaign.Id)),
            lobbyRelays: _lobbyRelays, notes: _notes,
            room: Room.IsOpen ? Room : null, roomSeats: roomSeats, save: c => _store.SaveAsync(c),
            ambience: new AmbienceViewModel(_ambienceSource, _music, _settings), sheetZoom: new SheetZoomViewModel(_settings), notebook: _notebooks,
            settings: _settings.Load, saveSettings: _settings.Save) { Input = input };
        CurrentPage = chat;
        await chat.StartAsync();
        await RefreshAsync();
    }
}
