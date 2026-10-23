using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

public sealed partial class AbilityScoreViewModel : ObservableObject
{
    public AbilityScoreViewModel(Ability ability, string name, string shortName, int score)
    {
        Ability = ability;
        Name = name;
        ShortName = shortName;
        _score = score;
    }

    public Ability Ability { get; }

    public string Name { get; }

    public string ShortName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModifierText))]
    private int _score;

    public string ModifierText => Signed(AbilityScores.Modifier(Score));

    internal static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();
}

public sealed partial class SkillChoiceViewModel : ObservableObject
{
    public SkillChoiceViewModel(Srd5e.SkillInfo skill)
    {
        Skill = skill;
    }

    public Srd5e.SkillInfo Skill { get; }

    public string Label => $"{Skill.Name} ({Srd5e.AbilityNames.First(a => a.Ability == Skill.Ability).Short})";

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>One of the skills the class can choose from at level 1.</summary>
    [ObservableProperty]
    private bool _isClassOption;
}

/// <summary>One party slot in the new campaign form: a character made by hand or by Claude, played by the player or by the DM.</summary>
public sealed partial class CharacterEditorViewModel : ObservableObject
{
    /// <summary>Where each class puts the standard array, best score first.</summary>
    private static readonly Dictionary<string, Ability[]> AbilityPriority = new()
    {
        ["barbarian"] = [Ability.Strength, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Charisma, Ability.Intelligence],
        ["bard"] = [Ability.Charisma, Ability.Dexterity, Ability.Constitution, Ability.Wisdom, Ability.Intelligence, Ability.Strength],
        ["cleric"] = [Ability.Wisdom, Ability.Constitution, Ability.Strength, Ability.Charisma, Ability.Dexterity, Ability.Intelligence],
        ["druid"] = [Ability.Wisdom, Ability.Constitution, Ability.Dexterity, Ability.Intelligence, Ability.Charisma, Ability.Strength],
        ["fighter"] = [Ability.Strength, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Charisma, Ability.Intelligence],
        ["monk"] = [Ability.Dexterity, Ability.Wisdom, Ability.Constitution, Ability.Strength, Ability.Intelligence, Ability.Charisma],
        ["paladin"] = [Ability.Strength, Ability.Charisma, Ability.Constitution, Ability.Wisdom, Ability.Dexterity, Ability.Intelligence],
        ["ranger"] = [Ability.Dexterity, Ability.Wisdom, Ability.Constitution, Ability.Strength, Ability.Intelligence, Ability.Charisma],
        ["rogue"] = [Ability.Dexterity, Ability.Constitution, Ability.Intelligence, Ability.Wisdom, Ability.Charisma, Ability.Strength],
        ["sorcerer"] = [Ability.Charisma, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Intelligence, Ability.Strength],
        ["warlock"] = [Ability.Charisma, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Intelligence, Ability.Strength],
        ["wizard"] = [Ability.Intelligence, Ability.Constitution, Ability.Dexterity, Ability.Wisdom, Ability.Charisma, Ability.Strength],
    };

    private readonly ICharacterGeneratorFactory _generators;
    private readonly DiceRoller _roller;
    private readonly Func<CampaignSettings> _campaign;
    private readonly Func<IReadOnlyList<Character>> _otherMembers;
    private bool _hitPointsEdited;
    private bool _settingHitPoints;

    /// <param name="campaign">The campaign settings as currently filled in.</param>
    /// <param name="otherMembers">The rest of the party, so Claude can complement it.</param>
    public CharacterEditorViewModel(int number, ICharacterGeneratorFactory generators, DiceRoller roller,
        Func<CampaignSettings> campaign, Func<IReadOnlyList<Character>> otherMembers, CharacterController controller)
    {
        Number = number;
        _generators = generators;
        _roller = roller;
        _campaign = campaign;
        _otherMembers = otherMembers;

        RaceOptions = Srd5e.Races.Select(r => new Option<string>(r.Id, r.Name)).ToList();
        ClassOptions = Srd5e.Classes.Select(c => new Option<string>(c.Id, c.Name)).ToList();
        Abilities = new(Srd5e.AbilityNames.Select(a => new AbilityScoreViewModel(a.Ability, a.Name, a.Short, 10)));
        Skills = new(Srd5e.Skills.Select(s => new SkillChoiceViewModel(s)));
        foreach (var ability in Abilities)
            ability.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AbilityScoreViewModel.Score) && ability.Ability == Ability.Constitution)
                    UpdateSuggestedHitPoints();
            };

        _race = RaceOptions[3];
        _class = ClassOptions[4];
        _controller = ControllerOptions.First(o => o.Value == controller);
        UseStandardArray();
        UpdateClassOptions();
        UpdateSuggestedHitPoints();
    }

    public int Number { get; }

    public string Heading => $"Personaje {Number}";

    public IReadOnlyList<Option<string>> RaceOptions { get; }

    public IReadOnlyList<Option<string>> ClassOptions { get; }

    public IReadOnlyList<Option<CharacterController>> ControllerOptions { get; } =
    [
        new(CharacterController.Player, "Lo manejo yo"),
        new(CharacterController.Claude, "Lo maneja el DM (compañero)"),
    ];

    public ObservableCollection<AbilityScoreViewModel> Abilities { get; }

    public ObservableCollection<SkillChoiceViewModel> Skills { get; }

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private Option<string> _race;

    [ObservableProperty]
    private Option<string> _class;

    [ObservableProperty]
    private Option<CharacterController> _controller;

    [ObservableProperty]
    private string _background = "";

    [ObservableProperty]
    private int _maxHitPoints;

    [ObservableProperty]
    private int _armorClass = 10;

    [ObservableProperty]
    private string _equipment = "";

    [ObservableProperty]
    private string _backstory = "";

    /// <summary>The idea passed to Claude when it creates the character.</summary>
    [ObservableProperty]
    private string _concept = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand), nameof(RollAbilitiesCommand), nameof(UseStandardArrayCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _status;

    /// <summary>The last ability rolls, shown so the player sees the dice.</summary>
    [ObservableProperty]
    private string? _abilityRolls;

    public string SkillHint
    {
        get
        {
            var cls = Srd5e.ClassById(Class.Value);
            return cls is null ? "" : $"{cls.Name}: elegí {cls.SkillChoices} de las marcadas, más 2 de tu trasfondo.";
        }
    }

    partial void OnClassChanged(Option<string> value)
    {
        UpdateClassOptions();
        UpdateSuggestedHitPoints();
        OnPropertyChanged(nameof(SkillHint));
    }

    partial void OnMaxHitPointsChanged(int value)
    {
        if (!_settingHitPoints)
            _hitPointsEdited = true;
    }

    private void UpdateClassOptions()
    {
        var options = Srd5e.ClassById(Class.Value)?.SkillOptions ?? [];
        foreach (var skill in Skills)
            skill.IsClassOption = options.Contains(skill.Skill.Id);
    }

    /// <summary>Follows the class, level and Constitution until the player types their own number.</summary>
    private void UpdateSuggestedHitPoints()
    {
        if (_hitPointsEdited)
            return;
        _settingHitPoints = true;
        MaxHitPoints = Srd5e.SuggestedHitPoints(Class.Value, Level, Score(Ability.Constitution));
        _settingHitPoints = false;
    }

    /// <summary>Recomputes hit points from the class, level and Constitution.</summary>
    [RelayCommand]
    private void SuggestHitPoints()
    {
        _hitPointsEdited = false;
        UpdateSuggestedHitPoints();
    }

    private int Level => Math.Clamp(_campaign().StartingLevel, 1, 20);

    private int Score(Ability ability) => Abilities.First(a => a.Ability == ability).Score;

    private bool CanChangeScores() => !IsBusy;

    /// <summary>Places 15, 14, 13, 12, 10 and 8 where the class needs them most.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeScores))]
    private void UseStandardArray()
    {
        var order = AbilityPriority.GetValueOrDefault(Class.Value) ?? Enum.GetValues<Ability>();
        for (var i = 0; i < order.Length; i++)
            Abilities.First(a => a.Ability == order[i]).Score = Srd5e.StandardArray[i];
        AbilityRolls = null;
    }

    /// <summary>Rolls 4d6 and keeps the highest three for each ability, in order.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeScores))]
    private void RollAbilities()
    {
        var rolls = new List<string>();
        foreach (var ability in Abilities)
        {
            var roll = _roller.Roll(DiceExpression.Parse("4d6kh3"));
            ability.Score = roll.Total;
            rolls.Add($"{ability.ShortName} {roll.Total} [{string.Join(", ", roll.Rolls)}]");
        }
        AbilityRolls = string.Join(" · ", rolls);
    }

    private bool CanGenerate() => !IsBusy;

    /// <summary>Asks Claude to fill in the whole sheet from the concept.</summary>
    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private async Task GenerateAsync()
    {
        var (generator, problem) = _generators.CreateGenerator();
        if (generator is null)
        {
            Status = problem;
            return;
        }

        IsBusy = true;
        Status = "Claude está creando el personaje...";
        try
        {
            var character = await generator.GenerateAsync(new CharacterRequest(_campaign(), Concept, Controller.Value, _otherMembers()));
            Load(character);
            Status = "Listo. Podés cambiar lo que quieras.";
        }
        catch (DmModelException ex)
        {
            Status = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = $"Algo falló: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void Load(Character character)
    {
        Name = character.Name;
        Race = RaceOptions.FirstOrDefault(o => o.Value == character.Race) ?? Race;
        Class = ClassOptions.FirstOrDefault(o => o.Value == character.Class) ?? Class;
        Controller = ControllerOptions.First(o => o.Value == character.Controller);
        Background = character.Background;
        foreach (var ability in Abilities)
            ability.Score = character.Abilities[ability.Ability];
        foreach (var skill in Skills)
            skill.IsSelected = character.SkillProficiencies.Contains(skill.Skill.Id);
        _settingHitPoints = true;
        MaxHitPoints = character.MaxHitPoints;
        _settingHitPoints = false;
        _hitPointsEdited = true;
        ArmorClass = character.ArmorClass;
        Equipment = character.Equipment;
        Backstory = character.Backstory;
        AbilityRolls = null;
    }

    public Character ToCharacter()
    {
        var abilities = AbilityScores.Average;
        foreach (var ability in Abilities)
            abilities = abilities.With(ability.Ability, ability.Score);
        return new Character
        {
            Name = Name.Trim(),
            Race = Race.Value,
            Class = Class.Value,
            Level = Level,
            Background = Background.Trim(),
            Abilities = abilities,
            MaxHitPoints = MaxHitPoints,
            ArmorClass = ArmorClass,
            Speed = Srd5e.RaceById(Race.Value)?.Speed ?? 30,
            SkillProficiencies = Skills.Where(s => s.IsSelected).Select(s => s.Skill.Id).ToList(),
            Equipment = Equipment.Trim(),
            Backstory = Backstory.Trim(),
            Controller = Controller.Value,
        };
    }

    /// <summary>Called when the starting level changes in the campaign form.</summary>
    public void OnLevelChanged() => UpdateSuggestedHitPoints();
}
