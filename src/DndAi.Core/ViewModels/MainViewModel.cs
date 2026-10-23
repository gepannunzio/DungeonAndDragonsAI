using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Rules;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

/// <summary>The window: a campaign list on the side and one page (home, new campaign, chat or settings) in the main area.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly ICampaignStore _store;
    private readonly GameContent _content;
    private readonly ISettingsStore _settings;
    private readonly ApiKeyProvider _keys;
    private readonly IDungeonMasterFactory _dmFactory;

    public MainViewModel(ICampaignStore store, GameContent content, ISettingsStore settings, ApiKeyProvider keys, IDungeonMasterFactory dmFactory)
    {
        _store = store;
        _content = content;
        _settings = settings;
        _keys = keys;
        _dmFactory = dmFactory;
    }

    public ObservableCollection<CampaignSummary> Campaigns { get; } = [];

    /// <summary>The page shown in the main area. Null shows the welcome page.</summary>
    [ObservableProperty]
    private object? _currentPage;

    [ObservableProperty]
    private bool _needsApiKey;

    public async Task InitializeAsync()
    {
        NeedsApiKey = _keys.GetApiKey() is null;
        await RefreshAsync();
        if (NeedsApiKey)
            ShowSettings();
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
        CurrentPage = new NewCampaignViewModel(_store, _content, OpenNewCampaignAsync, GoHome);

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
        if (CurrentPage is ChatViewModel chat && chat.Campaign.Id == summary.Id)
            CurrentPage = null;
        await RefreshAsync();
    }

    [RelayCommand]
    private void ShowSettings() =>
        CurrentPage = new SettingsViewModel(_settings, _keys, () =>
        {
            NeedsApiKey = _keys.GetApiKey() is null;
            GoHome();
        });

    [RelayCommand]
    private void GoHome() => CurrentPage = null;

    private async Task OpenNewCampaignAsync(Campaign campaign)
    {
        await RefreshAsync();
        await OpenChatAsync(campaign);
    }

    private async Task OpenChatAsync(Campaign campaign)
    {
        var chat = new ChatViewModel(campaign, _dmFactory);
        CurrentPage = chat;
        await chat.StartAsync();
        await RefreshAsync();
    }
}
