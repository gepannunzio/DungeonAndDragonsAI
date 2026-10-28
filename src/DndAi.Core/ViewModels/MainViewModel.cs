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
    private readonly IImageGenerator? _images;
    private readonly string _imagesRoot;
    private readonly Lobby.LobbyRelayFactory? _lobbyRelays;
    private readonly Lobby.RemoteLobbyConnector _remoteLobbies;
    private readonly Notes.NotesStore _notes;
    private readonly ManualLibrary? _manuals;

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
        ManualLibrary? manuals = null)
    {
        _manuals = manuals;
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
    private object? _currentPage;

    /// <summary>Leaving a campaign closes its lobby, so nobody keeps playing a game the host is no longer in.</summary>
    /// Leaving someone else's table the same way gives the character back to its host.
    partial void OnCurrentPageChanged(object? oldValue, object? newValue)
    {
        if (ReferenceEquals(oldValue, newValue))
            return;
        _ = Leave(oldValue);
    }

    private static Task Leave(object? page) => page switch
    {
        ChatViewModel chat => chat.LeaveAsync(),
        RemoteTableViewModel table => table.LeaveCommand.ExecuteAsync(null),
        JoinGameViewModel join => join.CloseAsync(),
        _ => Task.CompletedTask,
    };

    /// <summary>Called when the window closes.</summary>
    public Task ShutdownAsync() => Leave(CurrentPage);

    /// <summary>"Unirse a una partida": sit at a friend's table with the invite they sent.</summary>
    [RelayCommand]
    private void JoinGame()
    {
        if (CurrentPage is JoinGameViewModel or RemoteTableViewModel)
            return;
        var join = new JoinGameViewModel(_remoteLobbies, _settings, () => new NarratorViewModel(_speaker, _settings.Load), _notes);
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
            ShowSettings();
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
        Campaigns.Clear();
        foreach (var summary in list)
            Campaigns.Add(summary);
    }

    [RelayCommand]
    private void NewCampaign() =>
        CurrentPage = new NewCampaignViewModel(_store, _campaignFactory, _generators, _roller, OpenNewCampaignAsync, GoHome);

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
        if (CurrentPage is ChatViewModel chat && chat.Campaign.Id == summary.Id)
            CurrentPage = null;
        await RefreshAsync();
    }

    [RelayCommand]
    private void ShowSettings() =>
        CurrentPage = new SettingsViewModel(_settings, _keys, () =>
        {
            CheckSetup();
            GoHome();
        }, _findClaude, _applyAppearance, _speaker, _images, manuals: _manuals);

    [RelayCommand]
    private void GoHome() => CurrentPage = null;

    private async Task OpenNewCampaignAsync(Campaign campaign)
    {
        await RefreshAsync();
        await OpenChatAsync(campaign);
    }

    /// <summary>Each campaign keeps its pictures in its own folder.</summary>
    private string ImageFolder(Guid campaignId) => Path.Combine(_imagesRoot, campaignId.ToString("N"));

    private async Task OpenChatAsync(Campaign campaign)
    {
        var chat = new ChatViewModel(campaign, _dmFactory, _roller, narrator: new NarratorViewModel(_speaker, _settings.Load),
            images: new ImageStudio(_images, _settings.Load, ImageFolder(campaign.Id)),
            lobbyRelays: _lobbyRelays, notes: _notes);
        CurrentPage = chat;
        await chat.StartAsync();
        await RefreshAsync();
    }
}
