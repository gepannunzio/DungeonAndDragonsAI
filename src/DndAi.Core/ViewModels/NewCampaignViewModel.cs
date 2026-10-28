using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>The new campaign form, in two steps: the campaign settings, then one sheet per party member.</summary>
public sealed partial class NewCampaignViewModel : ObservableObject
{
    private readonly ICampaignStore _store;
    private readonly CampaignFactory _factory;
    private readonly ICharacterGeneratorFactory _generators;
    private readonly DiceRoller _roller;
    private readonly Func<Campaign, Task> _onCreated;
    private readonly Action _onCancel;

    public NewCampaignViewModel(ICampaignStore store, CampaignFactory factory, ICharacterGeneratorFactory generators, DiceRoller roller,
        Func<Campaign, Task> onCreated, Action onCancel)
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

    public IReadOnlyList<int> PartySizeOptions { get; } =
        Enumerable.Range(CampaignSettings.MinPartySize, CampaignSettings.MaxPartySize).ToList();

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

        while (Party.Count > PartySize)
            Party.RemoveAt(Party.Count - 1);
        while (Party.Count < PartySize)
        {
            var number = Party.Count + 1;
            CharacterEditorViewModel? editor = null;
            // The first character is the player's; the rest start as companions the DM plays.
            editor = new CharacterEditorViewModel(number, _generators, _roller, ToSettings,
                () => Party.Where(p => p != editor && !string.IsNullOrWhiteSpace(p.Name)).Select(p => p.ToCharacter()).ToList(),
                number == 1 ? CharacterController.Player : CharacterController.Claude);
            Party.Add(editor);
        }
        if (SelectedMember is null || !Party.Contains(SelectedMember))
            SelectedMember = Party[0];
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
        var characters = Party.Select(p => p.ToCharacter()).ToList();
        var errors = characters.SelectMany(c => c.Validate()).ToList();
        if (characters.Count > 0 && characters.All(c => c.Controller == CharacterController.Claude))
            errors.Add("Al menos un personaje tiene que manejarlo vos.");
        var repeated = characters.Where(c => c.Name.Length > 0).GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key);
        errors.AddRange(repeated.Select(name => $"Hay dos personajes que se llaman {name}."));
        return errors;
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        var settings = ToSettings();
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
