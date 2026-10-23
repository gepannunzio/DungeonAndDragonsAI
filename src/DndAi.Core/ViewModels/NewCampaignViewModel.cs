using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

public sealed partial class NewCampaignViewModel : ObservableObject
{
    private readonly ICampaignStore _store;
    private readonly GameContent _content;
    private readonly Func<Campaign, Task> _onCreated;
    private readonly Action _onCancel;

    public NewCampaignViewModel(ICampaignStore store, GameContent content, Func<Campaign, Task> onCreated, Action onCancel)
    {
        _store = store;
        _content = content;
        _onCreated = onCreated;
        _onCancel = onCancel;
        _length = LengthOptions[1];
        _tone = ToneOptions[0];
        _difficulty = DifficultyOptions[1];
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

    public IReadOnlyList<int> PartySizeOptions { get; } =
        Enumerable.Range(CampaignSettings.MinPartySize, CampaignSettings.MaxPartySize).ToList();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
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
    private int _partySize = 1;

    [ObservableProperty]
    private int _startingLevel = 1;

    public ObservableCollection<string> Errors { get; } = [];

    public CampaignSettings ToSettings() => new()
    {
        Name = Name.Trim(),
        Premise = Premise.Trim(),
        Length = Length.Value,
        Tone = Tone.Value,
        Difficulty = Difficulty.Value,
        PartySize = PartySize,
        StartingLevel = StartingLevel,
    };

    private bool CanCreate() => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        var settings = ToSettings();
        Errors.Clear();
        foreach (var error in settings.Validate())
            Errors.Add(error);
        if (Errors.Count > 0)
            return;

        var campaign = new Campaign
        {
            Settings = settings,
            SystemPrompt = SystemPromptBuilder.Build(settings, _content),
        };
        await _store.SaveAsync(campaign);
        await _onCreated(campaign);
    }

    [RelayCommand]
    private void Cancel() => _onCancel();
}
