using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>An ability on the creation sheet: the score the player assigns plus what the race adds.</summary>
public sealed partial class AbilityScoreViewModel : ObservableObject
{
    public AbilityScoreViewModel(Ability ability, string name, string shortName, int baseScore)
    {
        Ability = ability;
        Name = name;
        ShortName = shortName;
        _baseScore = baseScore;
    }

    public Ability Ability { get; }

    public string Name { get; }

    public string ShortName { get; }

    /// <summary>The number from the array, the dice or the player's own choice.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Score), nameof(ModifierText))]
    private int _baseScore;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Score), nameof(ModifierText), nameof(BonusText))]
    private int _racialBonus;

    /// <summary>What the ability score improvements of the starting level add.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Score), nameof(ModifierText), nameof(BonusText), nameof(LevelBonusText))]
    private int _levelBonus;

    /// <summary>Where the bonus comes from: the race (2014) or the background (2024).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BonusText))]
    private string _bonusSource = "raza";

    /// <summary>One the class leans on, marked with a star.</summary>
    [ObservableProperty]
    private bool _isKey;

    /// <summary>Picked as the first half of a swap.</summary>
    [ObservableProperty]
    private bool _isSwapSource;

    public int Score => BaseScore + RacialBonus + LevelBonus;

    public string ModifierText => Signed(AbilityScores.Modifier(Score));

    public string BonusText
    {
        get
        {
            var parts = new List<string>();
            if (RacialBonus != 0)
                parts.Add($"{Signed(RacialBonus)} {BonusSource}");
            if (LevelBonus != 0)
                parts.Add($"{Signed(LevelBonus)} nivel");
            return parts.Count == 0 ? "" : $"{string.Join(" ", parts)} = {Score}";
        }
    }

    public string LevelBonusText => $"nivel {Signed(LevelBonus)}";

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

    /// <summary>Picked for expertise: the proficiency bonus counts double.</summary>
    [ObservableProperty]
    private bool _isExpert;

    /// <summary>The class has expertise at this level and this skill, already picked, may take it.</summary>
    [ObservableProperty]
    private bool _canBeExpert;
}

/// <summary>One of the Player's Handbook's subclasses on the class step; picking it writes its name as the subclass.</summary>
public sealed class SubclassChoiceViewModel : ObservableObject
{
    private readonly CharacterEditorViewModel _editor;

    internal SubclassChoiceViewModel(CharacterEditorViewModel editor, ClassProgression.SubclassInfo info)
    {
        _editor = editor;
        Info = info;
    }

    public ClassProgression.SubclassInfo Info { get; }

    public bool IsSelected
    {
        get => _editor.IsPicked(Info);
        set
        {
            if (value)
                _editor.PickSubclass(Info);
        }
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

/// <summary>A spell on the spells step.</summary>
public sealed partial class SpellChoiceViewModel : ObservableObject
{
    public SpellChoiceViewModel(SrdSpells.SpellInfo spell)
    {
        Spell = spell;
    }

    public SrdSpells.SpellInfo Spell { get; }

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>The class's spells of one level on the spells step, such as "TRUCOS" or "1.º NIVEL".</summary>
public sealed record SpellLevelGroup(string Heading, IReadOnlyList<SpellChoiceViewModel> Spells);

/// <summary>One option of a starting equipment choice, with the weapon picked when the option says "any weapon".</summary>
public sealed partial class GearOptionViewModel : ObservableObject
{
    public GearOptionViewModel(GearOption option, IReadOnlyList<Weapons.WeaponInfo> weapons)
    {
        Option = option;
        Weapons = weapons;
        _weapon = weapons.FirstOrDefault();
    }

    public GearOption Option { get; }

    public IReadOnlyList<Weapons.WeaponInfo> Weapons { get; }

    public bool HasWeapons => Weapons.Count > 0;

    [ObservableProperty]
    private Weapons.WeaponInfo? _weapon;
}

/// <summary>One choice of the class's starting equipment, such as "gran hacha o un arma marcial cuerpo a cuerpo".</summary>
public sealed partial class GearChoiceViewModel : ObservableObject
{
    public GearChoiceViewModel(IReadOnlyList<GearOption> options, string classId)
    {
        Options = options.Select(o => new GearOptionViewModel(o, StartingGear.WeaponsFor(o.Pick, classId))).ToList();
        _selected = Options[0];
    }

    public IReadOnlyList<GearOptionViewModel> Options { get; }

    [ObservableProperty]
    private GearOptionViewModel _selected;
}

/// <summary>A race card on the race step.</summary>
public sealed record RaceChoice(string Value, string Label, int Speed, string Bonuses, IReadOnlyList<string> Traits);

/// <summary>A class card on the class step.</summary>
public sealed record ClassChoice(string Value, string Label, string HitDie, string KeyAbility, string Summary, string SavingThrows, IReadOnlyList<string> Features);

/// <summary>One set of 4d6, best three kept.</summary>
public sealed record AbilityRollResult(int Total, IReadOnlyList<int> Kept, int Dropped, string AssignedTo)
{
    public string KeptText => string.Join(" ", Kept);
}

public enum CreationStepKind
{
    Idea,
    Race,
    Class,
    Abilities,
    Background,
    Skills,
    Equipment,
    Spells,
    Personality,
    Review,
}

/// <summary>A step in the creation rail, with what was chosen so far.</summary>
public sealed partial class CreationStepViewModel : ObservableObject
{
    public CreationStepViewModel(CreationStepKind kind, int number, string title, string heading, string intro)
    {
        Kind = kind;
        Number = number;
        _title = title;
        _heading = heading;
        _intro = intro;
    }

    /// <summary>The page title, such as "Elegí tu clase".</summary>
    [ObservableProperty]
    private string _heading;

    /// <summary>One or two sentences that explain the step to someone new to the game.</summary>
    [ObservableProperty]
    private string _intro;

    public string NumberText => $"PASO {Number} DE 10";

    public CreationStepKind Kind { get; }

    public int Number { get; }

    [ObservableProperty]
    private string _title;

    /// <summary>Changes the words of the step, for the other rules edition.</summary>
    internal void Rename(string title, string heading, string intro)
    {
        Title = title;
        Heading = heading;
        Intro = intro;
    }

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    private bool _isDone;

    [ObservableProperty]
    private string _summary = "";
}

/// <summary>One party slot in the new campaign form, filled in step by step like a paper sheet, by hand or by Claude.</summary>
public sealed partial class CharacterEditorViewModel : ObservableObject
{
    private static readonly IReadOnlyList<string> BackgroundIdeas2014 =
        ["Acólito", "Soldado", "Criminal", "Sabio", "Noble", "Forastero", "Artesano", "Artista", "Ermitaño", "Héroe del pueblo", "Huérfano", "Marinero"];

    private static readonly IReadOnlyList<string> BackgroundIdeas2024 = Rules2024.Backgrounds.Select(b => b.Name).ToList();

    /// <summary>Common backgrounds, offered as quick picks; any text works. In 2024, the backgrounds of the rules.</summary>
    public IReadOnlyList<string> BackgroundIdeas => IsRevised ? BackgroundIdeas2024 : BackgroundIdeas2014;

    private readonly ICharacterGeneratorFactory _generators;
    private readonly DiceRoller _roller;
    private readonly Func<CampaignSettings> _campaign;
    private readonly Func<IReadOnlyList<Character>> _otherMembers;
    private bool _hitPointsEdited;
    private bool _armorClassEdited;
    private bool _featuresEdited;
    private bool _proficienciesEdited;
    private bool _settingDerived;
    private bool _loading;
    private bool _keepImprovements;

    /// <param name="campaign">The campaign settings as currently filled in.</param>
    /// <param name="otherMembers">The rest of the party, so Claude can complement it.</param>
    public CharacterEditorViewModel(int number, ICharacterGeneratorFactory generators, DiceRoller roller,
        Func<CampaignSettings> campaign, Func<IReadOnlyList<Character>> otherMembers, CharacterController controller)
    {
        _number = number;
        _generators = generators;
        _roller = roller;
        _campaign = campaign;
        _otherMembers = otherMembers;

        _builtEdition = Edition;
        _raceOptions = RaceChoices(_builtEdition);
        _classOptions = ClassChoices(_builtEdition);
        Abilities = new(Srd5e.AbilityNames.Select(a => new AbilityScoreViewModel(a.Ability, a.Name, a.Short, 10)));
        Skills = new(Srd5e.Skills.Select(s => new SkillChoiceViewModel(s)));
        _allSpells = SpellChoices(_builtEdition);
        Steps =
        [
            new(CreationStepKind.Idea, 1, "Idea", "¿Quién es?",
                "Ponele nombre y contá la idea en una frase. Podés dejar que Claude arme todo con eso, o seguir paso a paso."),
            new(CreationStepKind.Race, 2, "Raza", "Elegí tu raza",
                "La raza suma puntos a tus atributos, marca tu velocidad y te da algunos rasgos."),
            new(CreationStepKind.Class, 3, "Clase", "Elegí tu clase",
                "La clase define cómo peleás, cuánta vida tenés y qué sabés hacer."),
            new(CreationStepKind.Abilities, 4, "Atributos", "Tus atributos",
                "Seis números que dicen qué tan fuerte, ágil o sabio sos. Tirá los dados como en la mesa o usá el arreglo estándar."),
            new(CreationStepKind.Background, 5, "Trasfondo", "De dónde venís",
                "Qué hacías antes de la aventura y cómo ves el mundo."),
            new(CreationStepKind.Skills, 6, "Habilidades", "Tus habilidades",
                "En lo que sos competente: sumás tu bonificador de competencia a esas tiradas."),
            new(CreationStepKind.Equipment, 7, "Equipo", "Tu equipo",
                "Lo que llevás encima. Elegí el equipo inicial de tu clase o pedile a Claude uno a tu medida. Las armas aparecen solas en la tabla de ataques y la armadura arma tu CA."),
            new(CreationStepKind.Spells, 8, "Conjuros", "Tus conjuros",
                "Los trucos se lanzan cuando quieras; los conjuros gastan espacios. Elegí de la lista de tu clase, hasta el nivel que alcanzás."),
            new(CreationStepKind.Personality, 9, "Personalidad", "Tu personalidad",
                "Rasgos, ideales, vínculos y defectos: lo que el DM usa para meterte en problemas."),
            new(CreationStepKind.Review, 10, "Revisar", "Revisá la hoja",
                "Así queda tu personaje. Corregí lo que quieras antes de empezar."),
        ];
        _currentStep = Steps[0];
        RenameSteps();

        foreach (var ability in Abilities)
            ability.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AbilityScoreViewModel.BaseScore))
                    UpdateRacialBonuses();
                else if (e.PropertyName == nameof(AbilityScoreViewModel.Score))
                    OnSheetChanged();
            };
        foreach (var skill in Skills)
            skill.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SkillChoiceViewModel.IsSelected))
                {
                    // A skill the player takes off or puts on by hand is theirs: a later race or background no longer touches it.
                    if (!_markingSkills)
                        _autoMarked.Remove(skill.Skill.Id);
                    UpdateExpertise();
                    OnPropertyChanged(nameof(SkillCountText));
                    OnSheetChanged();
                }
                else if (e.PropertyName == nameof(SkillChoiceViewModel.IsExpert))
                {
                    OnPropertyChanged(nameof(ExpertiseHint));
                    OnSheetChanged();
                }
            };

        _race = RaceOptions.First(r => r.Value == "human");
        _class = ClassOptions.First(c => c.Value == "fighter");
        _originOptions = Rules2024.OriginOptions(Rules2024.OriginAbilities(null, _class.Value), _class.Value);
        _origin = _originOptions[0];
        _controller = ControllerOptions.First(o => o.Value == controller);
        _preview = new CharacterSheetViewModel(ToCharacter());
        UseStandardArray();
        UpdateClassOptions();
        ApplyGrantedSkills();
        UpdateExpertise();
        UpdateDerived();
        UpdateSteps();
        PropertyChanged += OnOwnPropertyChanged;
    }

    /// <summary>The place in the party; it moves when the host changes how many characters this PC makes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading), nameof(TabLabel), nameof(RemoteHeading))]
    private int _number;

    public string Heading => $"Personaje {Number}";

    /// <summary>The tab label in the party bar: "1 · Bram", or "3 · Lira (Ana)" for a player in the online room.</summary>
    public string TabLabel =>
        IsRemote ? (IsRemoteReady ? $"{Number} · {Name.Trim()} ({RemotePlayer})" : $"{Number} · {RemotePlayer} (armando)")
        : string.IsNullOrWhiteSpace(Name) ? $"{Number} · Sin nombre" : $"{Number} · {Name.Trim()}";

    /// <summary>The participant in the online room who makes this character in their own app; null for one made on this PC.</summary>
    public string? RemoteId { get; private init; }

    /// <summary>The name the participant joined the room with.</summary>
    public string? RemotePlayer { get; private init; }

    public bool IsRemote => RemoteId is not null;

    /// <summary>The character the participant sent, exactly as the host accepted it.</summary>
    public Character? RemoteCharacter { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabLabel), nameof(RemoteTitle), nameof(RemoteDetail))]
    private bool _isRemoteReady;

    public string RemoteHeading => $"Personaje {Number} · lo juega {RemotePlayer}";

    public string RemoteTitle => IsRemoteReady ? Name : $"{RemotePlayer} está armando su personaje";

    public string RemoteDetail => IsRemoteReady
        ? $"{RemotePlayer} lo armó en su app. Así queda su hoja; si quiere cambiar algo, lo corrige y lo manda de nuevo."
        : $"Lo arma en su app, al nivel {Level}. Cuando lo mande, aparece acá.";

    /// <summary>A party slot for a participant of the online room, who fills in their own sheet in their app.</summary>
    public static CharacterEditorViewModel ForRemote(int number, string participantId, string player, ICharacterGeneratorFactory generators,
        DiceRoller roller, Func<CampaignSettings> campaign) =>
        new(number, generators, roller, campaign, () => [], CharacterController.Player) { RemoteId = participantId, RemotePlayer = player };

    /// <summary>Shows the character the participant sent, or none while they are still making it.</summary>
    public void ShowRemote(Character? character)
    {
        if (ReferenceEquals(character, RemoteCharacter))
            return;
        RemoteCharacter = character;
        if (character is not null)
            Load(character);
        IsRemoteReady = character is not null;
        OnPropertyChanged(nameof(RemoteDetail));
    }

    /// <summary>The races of 2014 or the species of 2024, as the campaign's rules have them.</summary>
    [ObservableProperty]
    private IReadOnlyList<RaceChoice> _raceOptions;

    [ObservableProperty]
    private IReadOnlyList<ClassChoice> _classOptions;

    /// <summary>The rules edition the options were built for, to rebuild them when the campaign changes it.</summary>
    private RulesEdition _builtEdition;

    private RulesEdition Edition => _campaign().Edition;

    /// <summary>The campaign plays the 2024 rules: species, backgrounds with ability increases and an origin feat.</summary>
    public bool IsRevised => _builtEdition == RulesEdition.Revised2024;

    private static IReadOnlyList<RaceChoice> RaceChoices(RulesEdition edition) => edition == RulesEdition.Revised2024
        ? Rules2024.Species.Select(r => new RaceChoice(r.Id, r.Name, r.Speed, r.Handbook ? "Manual del Jugador" : r.Size, r.Traits)).ToList()
        : Srd5e.Races.Select(r => new RaceChoice(r.Id, r.Name, r.Speed, Srd5e.RacialBonusText(r.Id), Srd5e.RaceTraits.GetValueOrDefault(r.Id) ?? [])).ToList();

    private static IReadOnlyList<ClassChoice> ClassChoices(RulesEdition edition) => Srd5e.Classes
        .Select(c => new ClassChoice(c.Id, c.Name, $"d{c.HitDie}",
            Srd5e.AbilityNames.First(a => a.Ability == Srd5e.ClassBlurbs[c.Id].KeyAbility).Short,
            Srd5e.ClassBlurbs[c.Id].Summary,
            string.Join(" y ", c.SavingThrows.Select(Srd5e.AbilityName)),
            ClassProgression.Features(c.Id, 1, null, edition).Take(edition == RulesEdition.Revised2024 ? 3 : 2).ToList()))
        .ToList();

    private IReadOnlyList<SpellChoiceViewModel> SpellChoices(RulesEdition edition)
    {
        var spells = SrdSpells.For(edition).Select(s => new SpellChoiceViewModel(s)).ToList();
        foreach (var spell in spells)
            spell.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SpellChoiceViewModel.IsSelected))
                    OnSpellsChanged();
            };
        return spells;
    }

    /// <summary>The race and background steps say what they give under the campaign's rules.</summary>
    private void RenameSteps()
    {
        var race = Steps.First(s => s.Kind == CreationStepKind.Race);
        var background = Steps.First(s => s.Kind == CreationStepKind.Background);
        if (IsRevised)
        {
            race.Rename("Especie", "Elegí tu especie",
                "La especie marca tu tamaño y tu velocidad y te da rasgos. En las reglas de 2024 no suma atributos: eso lo da el trasfondo.");
            background.Rename("Trasfondo", "De dónde venís",
                "Qué hacías antes de la aventura. El trasfondo suma a tres atributos (+2 y +1, o +1 a cada uno), te da una dote de origen y dos habilidades.");
        }
        else
        {
            race.Rename("Raza", "Elegí tu raza", "La raza suma puntos a tus atributos, marca tu velocidad y te da algunos rasgos.");
            background.Rename("Trasfondo", "De dónde venís", "Qué hacías antes de la aventura y cómo ves el mundo.");
        }
        foreach (var ability in Abilities)
            ability.BonusSource = IsRevised ? "trasfondo" : "raza";
    }

    /// <summary>The ways to spread the background's increases (2024).</summary>
    [ObservableProperty]
    private IReadOnlyList<Rules2024.OriginBonus> _originOptions;

    /// <summary>The spread the player picked for the background's increases (2024).</summary>
    [ObservableProperty]
    private Rules2024.OriginBonus? _origin;

    private Rules2024.BackgroundInfo? KnownBackground => IsRevised ? Rules2024.FindBackground(Background) : null;

    /// <summary>What the background gives in 2024: its abilities, origin feat and skills, or how a background of your own works.</summary>
    public string BackgroundDetail
    {
        get
        {
            if (!IsRevised)
            {
                if (ProficiencyRules.FindBackground2014(Background) is not { } classic)
                    return string.IsNullOrWhiteSpace(Background) ? ""
                        : "Un trasfondo propio: elegí dos habilidades para él y acordá con el DM sus herramientas e idiomas.";
                var skillNames = string.Join(" y ", classic.Skills.Select(k => Srd5e.SkillById(k)!.Name));
                var extras = new List<string>();
                if (classic.Tools.Length > 0)
                    extras.Add($"Herramientas: {classic.Tools}.");
                if (classic.Languages > 0)
                    extras.Add($"Idiomas: {classic.Languages} a elección.");
                return $"{classic.Name}: {skillNames} (ya marcadas). {string.Join(" ", extras)}".Trim();
            }
            if (KnownBackground is not { } known)
                return "Un trasfondo propio suma a los tres atributos que más usa tu clase; la dote de origen y las dos habilidades las acordás con el DM.";
            var abilities = string.Join(", ", known.Abilities.Select(a => Srd5e.AbilityNames.First(n => n.Ability == a).Short));
            var skills = string.Join(" y ", known.Skills.Select(k => Srd5e.SkillById(k)!.Name));
            return $"{known.Name}: suma a {abilities}. Dote de origen: {known.Feat.Name}. Habilidades: {skills} (ya marcadas)."
                + (known.IsSrd ? "" : " Es del Manual del Jugador: los detalles los aplica el DM con tus manuales.");
        }
    }

    /// <summary>Recomputes the spreads for the background (or the class, for a background of the player's own), keeping the pick when it still fits.</summary>
    private void UpdateOriginOptions()
    {
        var options = Rules2024.OriginOptions(Rules2024.OriginAbilities(Background, Class.Value), Class.Value);
        if (options.Select(o => o.Label).SequenceEqual(OriginOptions.Select(o => o.Label)))
            return;
        var keep = options.FirstOrDefault(o => o.Bonus == Origin?.Bonus);
        OriginOptions = options;
        Origin = keep ?? options[0];
    }

    partial void OnOriginChanged(Rules2024.OriginBonus? value)
    {
        if (!_loading && IsRevised)
            UpdateRacialBonuses();
        OnPropertyChanged(nameof(RaceBonusHint));
    }

    /// <summary>The skills the race and background marked by themselves last time.</summary>
    private IReadOnlyList<string> _granted = [];

    /// <summary>Of those, the ones the app turned on (the player had not picked them): only these come off when the grant goes.</summary>
    private readonly HashSet<string> _autoMarked = [];

    private bool _markingSkills;

    /// <summary>
    /// The race's and a known background's own skills mark themselves, and the ones the previous race or background marked come
    /// off, unless the player had picked them too.
    /// </summary>
    private void ApplyGrantedSkills()
    {
        if (_loading)
            return;
        var granted = ProficiencyRules.GrantedSkills(Race.Value, Background, _builtEdition);
        _markingSkills = true;
        foreach (var skill in Skills)
        {
            var id = skill.Skill.Id;
            if (_granted.Contains(id) && !granted.Contains(id) && _autoMarked.Remove(id))
                skill.IsSelected = false;
            if (granted.Contains(id) && !skill.IsSelected)
            {
                skill.IsSelected = true;
                _autoMarked.Add(id);
            }
        }
        _markingSkills = false;
        _granted = granted;
    }

    partial void OnBackgroundChanged(string value)
    {
        OnPropertyChanged(nameof(BackgroundDetail));
        OnPropertyChanged(nameof(SkillHint));
        OnPropertyChanged(nameof(SkillCountText));
        if (IsRevised)
        {
            UpdateOriginOptions();
            OnPropertyChanged(nameof(GearChoices));
            OnPropertyChanged(nameof(GearFixed));
        }
        ApplyGrantedSkills();
        if (!_loading)
            UpdateDerived();
    }

    /// <summary>The 2024 rules came in or out: rebuilds the races, classes, spells and steps for them, keeping what still fits.</summary>
    public void OnEditionChanged()
    {
        if (_builtEdition == Edition)
            return;
        var old = _builtEdition;
        _builtEdition = Edition;
        var spells = SelectedSpells().Select(s => s.Spell.Name).ToList();
        if (UsesOtherSubclass && ClassProgression.FindHandbookSubclass(Class.Value, OtherSubclass, old) is not null
            && ClassProgression.FindHandbookSubclass(Class.Value, OtherSubclass, _builtEdition) is null)
        {
            OtherSubclass = "";
            UsesOtherSubclass = false;
        }
        _loading = true;
        RaceOptions = RaceChoices(_builtEdition);
        ClassOptions = ClassChoices(_builtEdition);
        Race = RaceOptions.FirstOrDefault(r => r.Value == Race.Value) ?? RaceOptions.First(r => r.Value == "human");
        Class = ClassOptions.First(c => c.Value == Class.Value);
        _allSpells = SpellChoices(_builtEdition);
        _spellGroupsKey = null;
        _handbookSubclassesClass = null;
        _gearChoicesKey = null;
        _loading = false;
        ApplyGrantedSkills();
        SelectSpells(spells);
        RenameSteps();
        UpdateOriginOptions();
        foreach (var name in new[] { nameof(IsRevised), nameof(BackgroundIdeas), nameof(BackgroundDetail), nameof(RaceBonusHint), nameof(GearCaption),
                     nameof(SkillHint), nameof(SkillCountText), nameof(NextStepLabel) })
            OnPropertyChanged(name);
        UpdateClassOptions();
        UpdateExpertise();
        UpdateRacialBonuses();
        OnClassOrLevelChanged();
        OnSheetChanged();
    }

    public IReadOnlyList<Srd5e.AlignmentInfo> AlignmentOptions => Srd5e.Alignments;

    public IReadOnlyList<Option<CharacterController>> ControllerOptions { get; } =
    [
        new(CharacterController.Player, "Lo manejo yo"),
        new(CharacterController.Claude, "Compañero del DM"),
    ];

    public ObservableCollection<AbilityScoreViewModel> Abilities { get; }

    public ObservableCollection<SkillChoiceViewModel> Skills { get; }

    public IReadOnlyList<CreationStepViewModel> Steps { get; }

    /// <summary>The last 4d6 rolls, highest first, so the player sees the dice.</summary>
    public ObservableCollection<AbilityRollResult> RollResults { get; } = [];

    [ObservableProperty]
    private CreationStepViewModel _currentStep;

    /// <summary>The sheet as it would look now, shown next to the steps.</summary>
    [ObservableProperty]
    private CharacterSheetViewModel _preview;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabLabel))]
    private string _name = "";

    [ObservableProperty]
    private RaceChoice _race;

    [ObservableProperty]
    private ClassChoice _class;

    [ObservableProperty]
    private Option<CharacterController> _controller;

    [ObservableProperty]
    private string _background = "";

    [ObservableProperty]
    private Srd5e.AlignmentInfo? _alignment;

    [ObservableProperty]
    private int _maxHitPoints;

    [ObservableProperty]
    private int _armorClass = 10;

    [ObservableProperty]
    private string _equipment = "";

    [ObservableProperty]
    private int _gold;

    [ObservableProperty]
    private string _backstory = "";

    [ObservableProperty]
    private string _personalityTraits = "";

    [ObservableProperty]
    private string _ideals = "";

    [ObservableProperty]
    private string _bonds = "";

    [ObservableProperty]
    private string _flaws = "";

    /// <summary>Racial traits and class features, one per line. Follows the race and class until the player edits it.</summary>
    [ObservableProperty]
    private string _features = "";

    /// <summary>Armor, weapons, tools and languages, one per line. Follows the race, background and class until the player edits it.</summary>
    [ObservableProperty]
    private string _proficiencies = "";

    /// <summary>The idea passed to Claude when it creates the character.</summary>
    [ObservableProperty]
    private string _concept = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand), nameof(RollAbilitiesCommand), nameof(UseStandardArrayCommand), nameof(SuggestGearCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    private bool _hasRolls;

    public ObservableCollection<string> Problems { get; } = [];

    public bool IsLastStep => CurrentStep.Kind == CreationStepKind.Review;

    public bool IsFirstStep => CurrentStep.Number == 1;

    public string NextStepLabel => IsLastStep ? "" : $"Siguiente: {Steps[CurrentStep.Number].Title}";

    public string SkillHint
    {
        get
        {
            var cls = Srd5e.ClassById(Class.Value);
            var background = ProficiencyRules.BackgroundSkills(Background, _builtEdition).Count > 0 ? "más las 2 de tu trasfondo (ya marcadas)" : "más 2 de tu trasfondo";
            return cls is null ? ""
                : $"{cls.Name}: elegí {cls.SkillChoices} de las de borde rojo, {background}{ProficiencyRules.ExtraSkillsText(Race.Value, Background, _builtEdition)}. "
                  + "Si dos cosas te dan la misma, elegí otra cualquiera.";
        }
    }

    private int ExpectedSkills => ProficiencyRules.ExpectedSkills(Race.Value, Background, Class.Value, _builtEdition);

    /// <summary>How many skills the class has expertise in at the starting level.</summary>
    public int ExpertiseToPick => ProficiencyRules.ExpertiseCount(Class.Value, Level, _builtEdition);

    public bool HasExpertise => ExpertiseToPick > 0;

    public string ExpertiseHint => HasExpertise
        ? $"Pericia: marcá con ★ {ExpertiseToPick} de tus habilidades; sumás el doble de competencia. Llevás {Skills.Count(s => s.IsExpert)}."
          + (IsRevised && Class.Value == "wizard" ? " El mago la toma en Arcanos, Historia, Investigación, Medicina, Naturaleza o Religión." : "")
        : "";

    /// <summary>Which skills can take expertise now: the picked ones, when the class has it at this level.</summary>
    private void UpdateExpertise()
    {
        var has = HasExpertise;
        foreach (var skill in Skills)
        {
            skill.CanBeExpert = has && skill.IsSelected && ProficiencyRules.ExpertiseAllowed(Class.Value, skill.Skill.Id, _builtEdition);
            if (!skill.CanBeExpert)
                skill.IsExpert = false;
        }
        OnPropertyChanged(nameof(ExpertiseToPick));
        OnPropertyChanged(nameof(HasExpertise));
        OnPropertyChanged(nameof(ExpertiseHint));
    }

    public string SkillCountText => $"Elegiste {Skills.Count(s => s.IsSelected)} de {ExpectedSkills}.";

    public string RaceBonusHint => IsRevised
        ? $"Trasfondo: {Origin?.Label ?? "sin bonos"}, ya sumado."
        : Race.Value == "human" ? "Humano: +1 a todos los atributos, ya sumado."
        : $"{Race.Label}: {Srd5e.RacialBonusText(Race.Value)}, ya sumado.";

    /// <summary>The weapons found in the equipment, as attacks.</summary>
    public IReadOnlyList<SheetAttack> DetectedAttacks => Preview.Attacks;

    partial void OnCurrentStepChanged(CreationStepViewModel value)
    {
        UpdateSteps();
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(IsFirstStep));
        OnPropertyChanged(nameof(NextStepLabel));
        if (value.Kind == CreationStepKind.Review)
            UpdateProblems();
    }

    partial void OnRaceChanged(RaceChoice value)
    {
        ApplyGrantedSkills();
        UpdateRacialBonuses();
        UpdateDerived();
        OnPropertyChanged(nameof(RaceBonusHint));
        OnPropertyChanged(nameof(SkillHint));
        OnPropertyChanged(nameof(SkillCountText));
    }

    partial void OnClassChanged(ClassChoice? oldValue, ClassChoice newValue)
    {
        // A Handbook subclass of the class left behind does not go with the new one.
        if (!_loading && oldValue is not null && oldValue.Value != newValue.Value && UsesOtherSubclass
            && ClassProgression.FindHandbookSubclass(oldValue.Value, OtherSubclass, _builtEdition) is not null)
        {
            OtherSubclass = "";
            UsesOtherSubclass = false;
        }
        if (IsRevised && !_loading)
            UpdateOriginOptions();
        UpdateClassOptions();
        UpdateExpertise();
        UpdateRacialBonuses();
        OnClassOrLevelChanged();
        OnPropertyChanged(nameof(SkillHint));
        OnPropertyChanged(nameof(SkillCountText));
    }

    partial void OnArmorClassChanged(int value)
    {
        if (!_settingDerived)
            _armorClassEdited = true;
    }

    partial void OnMaxHitPointsChanged(int value)
    {
        if (!_settingDerived)
            _hitPointsEdited = true;
    }

    partial void OnFeaturesChanged(string value)
    {
        if (!_settingDerived)
            _featuresEdited = true;
    }

    partial void OnProficienciesChanged(string value)
    {
        if (!_settingDerived)
            _proficienciesEdited = true;
    }

    private static readonly HashSet<string> NotSheetProperties =
        [nameof(Preview), nameof(DetectedAttacks), nameof(Status), nameof(IsBusy), nameof(CurrentStep), nameof(IsLastStep), nameof(IsFirstStep),
         nameof(NextStepLabel), nameof(Concept), nameof(HasRolls), nameof(TabLabel), nameof(SkillHint), nameof(SkillCountText), nameof(RaceBonusHint),
         nameof(ImprovementPoints), nameof(ImprovementPointsLeft), nameof(HasImprovements), nameof(ImprovementsHint),
         nameof(HasSubclass), nameof(SubclassLaterHint), nameof(SrdSubclassName), nameof(SrdSubclassSummary), nameof(SrdSubclassFeatures),
         nameof(ClassFeaturesAtLevel), nameof(ClassFeaturesHeading), nameof(UsesSrdSubclass), nameof(HandbookSubclasses), nameof(HasHandbookSubclasses),
         nameof(Number), nameof(Heading), nameof(IsRemoteReady), nameof(RemoteHeading), nameof(RemoteTitle), nameof(RemoteDetail),
         nameof(ArmorClassHint), nameof(GearChoices), nameof(GearFixed), nameof(SpellGroups), nameof(IsCaster), nameof(CantripsToPick), nameof(SpellsToPick),
         nameof(SpellCountText), nameof(SpellRule), nameof(NotCasterHint), nameof(RaceOptions), nameof(ClassOptions), nameof(IsRevised),
         nameof(BackgroundIdeas), nameof(BackgroundDetail), nameof(OriginOptions), nameof(GearCaption), nameof(ExpertiseToPick), nameof(HasExpertise),
         nameof(ExpertiseHint)];

    private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is { } name && !NotSheetProperties.Contains(name))
            OnSheetChanged();
    }

    /// <summary>Redraws the preview and the rail after any change to the sheet.</summary>
    private void OnSheetChanged()
    {
        if (_loading || Steps is null)
            return;
        UpdateArmorClass();
        OnPropertyChanged(nameof(SpellsToPick));
        OnPropertyChanged(nameof(SpellCountText));
        OnPropertyChanged(nameof(SpellRule));
        Preview = new CharacterSheetViewModel(ToCharacter());
        ShowPortraitOnPreview();
        OnPropertyChanged(nameof(DetectedAttacks));
        UpdateSteps();
        if (CurrentStep.Kind == CreationStepKind.Review)
            UpdateProblems();
    }

    // --- The player's own portrait -------------------------------------------------------------------------------------------

    /// <summary>
    /// A picture from this PC the player picked as the character's portrait while making it: it goes on the sheet when the
    /// campaign starts (the host keeps it in the campaign's pictures; a joined player's app brings it to the host once seated).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPortrait))]
    private string? _portraitPath;

    public bool HasPortrait => PortraitPath is not null;

    /// <summary>The picture as it will be kept (checked, and made smaller when it is big).</summary>
    public byte[]? PortraitBytes { get; private set; }

    [ObservableProperty]
    private string? _portraitStatus;

    [RelayCommand]
    private void ChoosePortrait(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;
        try
        {
            PortraitBytes = Images.ImageFiles.Read(path);
            PortraitPath = path;
            PortraitStatus = null;
        }
        catch (Images.ImageImportException ex)
        {
            PortraitStatus = ex.Message;
        }
        ShowPortraitOnPreview();
    }

    [RelayCommand]
    private void ClearPortrait()
    {
        PortraitBytes = null;
        PortraitPath = null;
        PortraitStatus = null;
        ShowPortraitOnPreview();
    }

    private void ShowPortraitOnPreview()
    {
        if (Preview is not null)
            Preview.Portrait = PortraitPath is { } path ? ChatImageViewModel.OwnPortrait(path, Name.Trim()) : null;
    }

    private void UpdateSteps()
    {
        foreach (var step in Steps)
        {
            step.IsCurrent = step == CurrentStep;
            step.IsDone = step.Number < CurrentStep.Number;
            step.Summary = step.Kind switch
            {
                CreationStepKind.Idea => Name.Trim(),
                CreationStepKind.Race => Race.Label,
                CreationStepKind.Class => Class.Label,
                CreationStepKind.Abilities => string.Join(" · ", Abilities.OrderByDescending(a => a.Score).Take(2).Select(a => $"{a.ShortName} {a.Score}")),
                CreationStepKind.Background => Background.Trim(),
                CreationStepKind.Skills => $"{Skills.Count(s => s.IsSelected)} elegidas",
                CreationStepKind.Equipment => $"CA {ArmorClass}",
                CreationStepKind.Spells => IsCaster ? $"{SelectedSpells().Count()} elegidos" : "",
                CreationStepKind.Personality => string.IsNullOrWhiteSpace(PersonalityTraits + Ideals + Bonds + Flaws + Backstory) ? "" : "Escrita",
                _ => "",
            };
        }
    }

    private void UpdateProblems()
    {
        Problems.Clear();
        foreach (var problem in ToCharacter().Validate())
            Problems.Add(problem);
        var expected = ExpectedSkills;
        var chosen = Skills.Count(s => s.IsSelected);
        if (chosen != expected)
            Problems.Add($"Tenés {chosen} habilidades y lo normal son {expected}. Podés seguir igual.");
        var experts = Skills.Count(s => s.IsExpert);
        if (experts != ExpertiseToPick)
            Problems.Add($"Tenés pericia en {experts} habilidades y a tu nivel te tocan {ExpertiseToPick} (★ en el paso Habilidades).");
        var cantrips = SelectedSpells().Count(s => s.Spell.Level == 0);
        var spells = SelectedSpells().Count(s => s.Spell.Level > 0);
        if (cantrips != CantripsToPick || spells != SpellsToPick)
            Problems.Add($"Tenés {cantrips} trucos y {spells} conjuros; a tu nivel te tocan {CantripsToPick} y {SpellsToPick}.");
        if (HasSubclass && UsesOtherSubclass && string.IsNullOrWhiteSpace(OtherSubclass))
            Problems.Add($"Elegí o escribí tu subclase, o quedate con {SrdSubclassName}.");
    }

    private void UpdateClassOptions()
    {
        var options = Srd5e.ClassById(Class.Value, _builtEdition)?.SkillOptions ?? [];
        foreach (var skill in Skills)
            skill.IsClassOption = options.Contains(skill.Skill.Id);
        var key = ClassProgression.AbilityPriority(Class.Value).Take(2).ToHashSet() ?? [];
        foreach (var ability in Abilities)
            ability.IsKey = key.Contains(ability.Ability);
    }

    private void UpdateRacialBonuses()
    {
        var bonuses = IsRevised ? Origin?.Bonus ?? new AbilityScores(0, 0, 0, 0, 0, 0) : Srd5e.RacialBonuses(Race.Value, BaseScores());
        foreach (var ability in Abilities)
            ability.RacialBonus = bonuses[ability.Ability];
        if (!_keepImprovements)
            DistributeImprovements();
        UpdateDerived();
    }

    /// <summary>Two points per ability score improvement of the starting level: 0 at level 1 to 3, 10 at level 19.</summary>
    public int ImprovementPoints => 2 * ClassProgression.AbilityScoreImprovements(Class.Value, Level, _builtEdition);

    public int ImprovementPointsLeft => ImprovementPoints - Abilities.Sum(a => a.LevelBonus);

    public bool HasImprovements => ImprovementPoints > 0;

    public string? ImprovementsHint => HasImprovements
        ? $"Nivel {Level}: {ImprovementPoints / 2} mejoras de característica (+{ImprovementPoints} en total), ya repartidas en lo que más usa tu clase. "
          + (ImprovementPointsLeft > 0 ? $"Te quedan {ImprovementPointsLeft} por poner con «+». " : "Movelas con «−» y «+». ")
          + "Ningún atributo pasa de 20."
        : null;

    /// <summary>Puts the improvement points where the class needs them most, as a player usually would.</summary>
    private void DistributeImprovements()
    {
        var before = BaseScores();
        foreach (var ability in Abilities)
            before = before.With(ability.Ability, ability.BaseScore + ability.RacialBonus);
        var bonus = ClassProgression.DistributeImprovements(before, Priority(), ImprovementPoints);
        foreach (var ability in Abilities)
            ability.LevelBonus = bonus[ability.Ability];
        OnImprovementsChanged();
    }

    private void OnImprovementsChanged()
    {
        OnPropertyChanged(nameof(ImprovementPoints));
        OnPropertyChanged(nameof(ImprovementPointsLeft));
        OnPropertyChanged(nameof(HasImprovements));
        OnPropertyChanged(nameof(ImprovementsHint));
    }

    /// <summary>The SRD subclass of the class, or null for a class without one.</summary>
    private ClassProgression.SubclassInfo? SrdSubclassInfo => ClassProgression.SrdSubclass(Class.Value, _builtEdition);

    /// <summary>The starting level reaches the subclass, so the class step offers it.</summary>
    public bool HasSubclass => SrdSubclassInfo is { } info && Level >= info.Level;

    /// <summary>For a level below the subclass: when it comes.</summary>
    public string? SubclassLaterHint => SrdSubclassInfo is { } info && Level < info.Level
        ? $"A nivel {info.Level} elegís tu subclase ({info.Name} en el SRD)."
        : null;

    public string SrdSubclassName => SrdSubclassInfo?.Name ?? "";

    public string SrdSubclassSummary => SrdSubclassInfo?.Summary ?? "";

    public IReadOnlyList<string> SrdSubclassFeatures => ClassProgression.SrdSubclassFeatures(Class.Value, Level, _builtEdition);

    /// <summary>Another subclass than the SRD's, picked from the Handbook's or written by the player; the DM applies its features.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesSrdSubclass))]
    private bool _usesOtherSubclass;

    [ObservableProperty]
    private string _otherSubclass = "";

    public bool UsesSrdSubclass
    {
        get => !UsesOtherSubclass;
        set => UsesOtherSubclass = !value;
    }

    /// <summary>The subclass as it goes on the sheet: empty below its level.</summary>
    private string SubclassName => !HasSubclass ? ""
        : UsesOtherSubclass && !string.IsNullOrWhiteSpace(OtherSubclass) ? ClassProgression.SubclassName(Class.Value, OtherSubclass, _builtEdition)
        : SrdSubclassName;

    private IReadOnlyList<SubclassChoiceViewModel> _handbookSubclasses = [];
    private string? _handbookSubclassesClass;

    /// <summary>The Player's Handbook's other subclasses of the class, picked by name (their rules are not in the app).</summary>
    public IReadOnlyList<SubclassChoiceViewModel> HandbookSubclasses
    {
        get
        {
            if (_handbookSubclassesClass != Class.Value)
            {
                _handbookSubclassesClass = Class.Value;
                _handbookSubclasses = ClassProgression.HandbookSubclassOptions(Class.Value, _builtEdition).Select(i => new SubclassChoiceViewModel(this, i)).ToList();
            }
            return _handbookSubclasses;
        }
    }

    public bool HasHandbookSubclasses => HandbookSubclasses.Count > 0;

    internal bool IsPicked(ClassProgression.SubclassInfo info) =>
        UsesOtherSubclass && ClassProgression.FindHandbookSubclass(Class.Value, OtherSubclass, _builtEdition) == info;

    internal void PickSubclass(ClassProgression.SubclassInfo info)
    {
        OtherSubclass = info.Name;
        UsesOtherSubclass = true;
    }

    /// <summary>The class's features at the starting level, for the class step.</summary>
    public IReadOnlyList<string> ClassFeaturesAtLevel => ClassProgression.Features(Class.Value, Level, SubclassName, _builtEdition);

    public string ClassFeaturesHeading => $"AL NIVEL {Level}";

    partial void OnUsesOtherSubclassChanged(bool value) => OnSubclassChanged();

    partial void OnOtherSubclassChanged(string value) => OnSubclassChanged();

    private void OnSubclassChanged()
    {
        foreach (var choice in HandbookSubclasses)
            choice.Refresh();
        if (_loading)
            return;
        UpdateDerived();
        OnPropertyChanged(nameof(ClassFeaturesAtLevel));
    }

    private void OnClassOrLevelChanged()
    {
        foreach (var name in new[] { nameof(GearChoices), nameof(GearFixed), nameof(SpellGroups), nameof(IsCaster), nameof(CantripsToPick), nameof(SpellsToPick),
                     nameof(SpellCountText), nameof(SpellRule), nameof(NotCasterHint) })
            OnPropertyChanged(name);
        foreach (var name in new[] { nameof(HasSubclass), nameof(SubclassLaterHint), nameof(SrdSubclassName), nameof(SrdSubclassSummary),
                     nameof(SrdSubclassFeatures), nameof(ClassFeaturesAtLevel), nameof(ClassFeaturesHeading), nameof(HandbookSubclasses),
                     nameof(HasHandbookSubclasses) })
            OnPropertyChanged(name);
    }

    /// <summary>How the armor class adds up from the equipment, such as "Cota de mallas 16 + escudo 2".</summary>
    public string ArmorClassHint => SuggestedArmorClass().Explanation;

    private (int ArmorClass, string Explanation) SuggestedArmorClass() =>
        StartingGear.ArmorClass(Class.Value, SubclassName, Level, CurrentScores(), Equipment, _builtEdition);

    /// <summary>The armor class follows the equipment, class and Dexterity until the player types their own.</summary>
    private void UpdateArmorClass()
    {
        if (!_armorClassEdited)
        {
            // This runs inside UpdateDerived too (through the sheet redraw), so it puts the flag back as it found it.
            var setting = _settingDerived;
            _settingDerived = true;
            ArmorClass = SuggestedArmorClass().ArmorClass;
            _settingDerived = setting;
        }
        OnPropertyChanged(nameof(ArmorClassHint));
    }

    [RelayCommand]
    private void SuggestArmorClass()
    {
        _armorClassEdited = false;
        UpdateArmorClass();
    }

    private IReadOnlyList<GearChoiceViewModel> _gearChoices = [];
    private string? _gearChoicesKey;

    /// <summary>The SRD's starting equipment choices of the class, and in 2024 the background's.</summary>
    public IReadOnlyList<GearChoiceViewModel> GearChoices
    {
        get
        {
            var backgroundGear = IsRevised ? Rules2024.BackgroundGear(Background) : null;
            var key = $"{Class.Value}/{_builtEdition}/{(backgroundGear is null ? "" : KnownBackground!.Name)}";
            if (_gearChoicesKey != key)
            {
                _gearChoicesKey = key;
                _gearChoices = (StartingGear.ForClass(Class.Value, _builtEdition)?.Choices ?? []).Append(backgroundGear).OfType<IReadOnlyList<GearOption>>()
                    .Select(c => new GearChoiceViewModel(c, Class.Value)).ToList();
            }
            return _gearChoices;
        }
    }

    public string GearCaption => IsRevised ? "EQUIPO INICIAL DE TU CLASE Y TU TRASFONDO" : "EQUIPO INICIAL DE TU CLASE";

    /// <summary>What everyone of the class starts with, besides the choices.</summary>
    public string GearFixed => StartingGear.ForClass(Class.Value, _builtEdition)?.Fixed is { Length: > 0 } items ? $"Además: {items}."
        : IsRevised && KnownBackground is { IsSrd: false } known ? $"El equipo de «{known.Name}» está en el Manual del Jugador: agregalo a mano o tomá 50 po."
        : "";

    /// <summary>Writes the chosen starting equipment into the equipment box, replacing what was there; the 2024 packages also set the gold.</summary>
    [RelayCommand]
    private void UseStartingGear()
    {
        var chosen = GearChoices.Select(c => (c.Selected.Option, c.Selected.Weapon)).ToList();
        Equipment = StartingGear.Compose(Class.Value, chosen, _builtEdition);
        if (IsRevised)
            Gold = StartingGear.Gold(chosen.Select(c => c.Option));
    }

    private IReadOnlyList<SpellChoiceViewModel> _allSpells;
    private IReadOnlyList<SpellLevelGroup> _spellGroups = [];
    private string? _spellGroupsKey;

    /// <summary>The class's spells by level, cantrips first, up to the highest level its slots reach.</summary>
    public IReadOnlyList<SpellLevelGroup> SpellGroups
    {
        get
        {
            var top = SrdSpells.MaxSpellLevel(Class.Value, Level, _builtEdition);
            var key = $"{Class.Value}/{top}/{CantripsToPick > 0}/{_builtEdition}";
            if (_spellGroupsKey != key)
            {
                _spellGroupsKey = key;
                var levels = Enumerable.Range(CantripsToPick > 0 ? 0 : 1, top + (CantripsToPick > 0 ? 1 : 0)).Where(l => l <= top);
                _spellGroups = levels
                    .Select(l => new SpellLevelGroup(l == 0 ? "TRUCOS" : $"{l}.º NIVEL",
                        SrdSpells.ForClass(Class.Value, l, _builtEdition).Select(info => _allSpells.First(s => s.Spell == info)).ToList()))
                    .Where(g => g.Spells.Count > 0)
                    .ToList();
            }
            return _spellGroups;
        }
    }

    public int CantripsToPick => SrdSpells.Cantrips(Class.Value, Level);

    public int SpellsToPick => SrdSpells.SpellsToPick(Class.Value, Level, CurrentScores(), _builtEdition);

    public bool IsCaster => CantripsToPick > 0 || SpellsToPick > 0;

    public string SpellCountText => string.Join(" · ", new[]
    {
        CantripsToPick > 0 ? $"Trucos: {SelectedSpells().Count(s => s.Spell.Level == 0)} de {CantripsToPick}" : null,
        SpellsToPick > 0 ? $"Conjuros: {SelectedSpells().Count(s => s.Spell.Level > 0)} de {SpellsToPick}" : null,
    }.OfType<string>());

    public string SpellRule => SpellsToPick > 0 ? SrdSpells.PickRule(Class.Value, Level, CurrentScores(), _builtEdition) : "";

    public string NotCasterHint => Class.Value is "paladin" or "ranger" && !IsRevised
        ? $"{Class.Label}: tus conjuros llegan a nivel 2."
        : $"{Class.Label} no lanza conjuros. Si tu subclase los da (como el Caballero arcano o el Embaucador arcano), anotalos en tus rasgos y el DM te ayuda.";

    /// <summary>The chosen spells the class can have at this level; a choice left from another class stays out.</summary>
    private IEnumerable<SpellChoiceViewModel> SelectedSpells() => SpellGroups.SelectMany(g => g.Spells).Where(s => s.IsSelected);

    private void OnSpellsChanged()
    {
        if (_loading)
            return;
        OnPropertyChanged(nameof(SpellCountText));
        OnSheetChanged();
    }

    /// <summary>Marks these spells (English or Spanish names) and clears the rest.</summary>
    private void SelectSpells(IEnumerable<string> names)
    {
        var wanted = names.Select(n => SrdSpells.Find(n, _builtEdition)).OfType<SrdSpells.SpellInfo>().ToHashSet();
        var loading = _loading;
        _loading = true;
        foreach (var spell in _allSpells)
            spell.IsSelected = wanted.Contains(spell.Spell);
        _loading = loading;
    }

    private bool CanSuggestGear() => !IsBusy;

    /// <summary>Asks Claude for equipment and spells that fit the idea, background and story written so far.</summary>
    [RelayCommand(CanExecute = nameof(CanSuggestGear))]
    private async Task SuggestGearAsync()
    {
        var (generator, problem) = _generators.CreateGenerator();
        if (generator is null)
        {
            Status = problem;
            return;
        }

        IsBusy = true;
        Status = "Claude está pensando tu equipo" + (IsCaster ? " y tus conjuros..." : "...");
        try
        {
            var suggestion = await generator.SuggestGearAsync(new GearRequest(_campaign(), Concept, Build()));
            Equipment = suggestion.Equipment;
            Gold = suggestion.Gold;
            if (IsCaster)
            {
                SelectSpells(suggestion.Spells);
                OnSpellsChanged();
            }
            Status = "Listo: Claude completó el equipo" + (IsCaster ? " y los conjuros" : "") + ". Cambiá lo que quieras.";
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

    /// <summary>Puts one improvement point on an ability, up to 20.</summary>
    [RelayCommand]
    private void RaiseAbility(AbilityScoreViewModel? ability)
    {
        if (ability is null || ImprovementPointsLeft <= 0 || ability.Score >= 20)
            return;
        ability.LevelBonus++;
        OnImprovementsChanged();
    }

    /// <summary>Takes one improvement point back, to put it somewhere else.</summary>
    [RelayCommand]
    private void LowerAbility(AbilityScoreViewModel? ability)
    {
        if (ability is null || ability.LevelBonus <= 0)
            return;
        ability.LevelBonus--;
        OnImprovementsChanged();
    }

    /// <summary>Hit points and features follow the class, race, level and Constitution until the player types their own.</summary>
    private void UpdateDerived()
    {
        _settingDerived = true;
        if (!_hitPointsEdited)
            MaxHitPoints = Srd5e.SuggestedHitPoints(Class.Value, Level, Score(Ability.Constitution), SubclassName, _builtEdition, Race.Value, Background);
        if (!_featuresEdited)
            Features = Srd5e.DefaultFeatures(Race.Value, Class.Value, Level, SubclassName, _builtEdition, Background);
        if (!_proficienciesEdited)
            Proficiencies = ProficiencyRules.Default(Race.Value, Class.Value, Background, Level, SubclassName, _builtEdition);
        _settingDerived = false;
    }

    /// <summary>The scores as they go on the sheet: base, race and improvements.</summary>
    private AbilityScores CurrentScores()
    {
        var scores = AbilityScores.Average;
        foreach (var ability in Abilities)
            scores = scores.With(ability.Ability, ability.Score);
        return scores;
    }

    private AbilityScores BaseScores()
    {
        var scores = AbilityScores.Average;
        foreach (var ability in Abilities)
            scores = scores.With(ability.Ability, ability.BaseScore);
        return scores;
    }

    /// <summary>Recomputes hit points from the class, level and Constitution.</summary>
    [RelayCommand]
    private void SuggestHitPoints()
    {
        _hitPointsEdited = false;
        UpdateDerived();
    }

    /// <summary>Puts back the race's traits and the class's features.</summary>
    [RelayCommand]
    private void ResetFeatures()
    {
        _featuresEdited = false;
        UpdateDerived();
    }

    /// <summary>Puts back the armor, weapons, tools and languages the race, background and class give.</summary>
    [RelayCommand]
    private void ResetProficiencies()
    {
        _proficienciesEdited = false;
        UpdateDerived();
    }

    private int Level => Math.Clamp(_campaign().StartingLevel, 1, 20);

    private int Score(Ability ability) => Abilities.First(a => a.Ability == ability).Score;

    private bool CanChangeScores() => !IsBusy;

    /// <summary>Places 15, 14, 13, 12, 10 and 8 where the class needs them most.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeScores))]
    private void UseStandardArray()
    {
        Assign(Srd5e.StandardArray);
        RollResults.Clear();
        HasRolls = false;
    }

    /// <summary>Rolls 4d6 six times, keeps the best three of each, and puts the totals where the class needs them most.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeScores))]
    private void RollAbilities()
    {
        var rolls = Enumerable.Range(0, 6).Select(_ => _roller.Roll(DiceExpression.Parse("4d6kh3"))).OrderByDescending(r => r.Total).ToList();
        var order = Priority();
        RollResults.Clear();
        for (var i = 0; i < rolls.Count; i++)
        {
            var dropped = rolls[i].Rolls.Min();
            var kept = rolls[i].Rolls.OrderByDescending(r => r).Take(3).ToList();
            RollResults.Add(new AbilityRollResult(rolls[i].Total, kept, dropped, Srd5e.AbilityNames.First(a => a.Ability == order[i]).Short));
        }
        Assign(rolls.Select(r => r.Total).ToList());
        HasRolls = true;
    }

    private IReadOnlyList<Ability> Priority() => ClassProgression.AbilityPriority(Class.Value);

    /// <summary>Gives the scores, highest first, to the abilities the class needs most.</summary>
    private void Assign(IReadOnlyList<int> scores)
    {
        var order = Priority();
        var sorted = scores.OrderByDescending(s => s).ToList();
        _loading = true;
        for (var i = 0; i < order.Count; i++)
            Abilities.First(a => a.Ability == order[i]).BaseScore = sorted[i];
        _loading = false;
        UpdateRacialBonuses();
        OnSheetChanged();
    }

    /// <summary>Click one ability, then another, to swap their scores, like moving numbers around on paper.</summary>
    [RelayCommand]
    private void Swap(AbilityScoreViewModel? ability)
    {
        if (ability is null)
            return;
        var source = Abilities.FirstOrDefault(a => a.IsSwapSource);
        if (source is null)
        {
            ability.IsSwapSource = true;
            return;
        }
        source.IsSwapSource = false;
        if (source == ability)
            return;
        _loading = true;
        (source.BaseScore, ability.BaseScore) = (ability.BaseScore, source.BaseScore);
        _loading = false;
        UpdateRacialBonuses();
        OnSheetChanged();
    }

    [RelayCommand]
    private void PickBackground(string? background)
    {
        if (!string.IsNullOrWhiteSpace(background))
            Background = background;
    }

    [RelayCommand]
    private void PickRace(RaceChoice? race)
    {
        if (race is not null)
            Race = race;
    }

    [RelayCommand]
    private void PickClass(ClassChoice? cls)
    {
        if (cls is not null)
            Class = cls;
    }

    [RelayCommand]
    private void GoToStep(CreationStepViewModel? step)
    {
        if (step is not null)
            CurrentStep = step;
    }

    [RelayCommand]
    private void NextStep()
    {
        if (!IsLastStep)
            CurrentStep = Steps[CurrentStep.Number];
    }

    [RelayCommand]
    private void PreviousStep()
    {
        if (!IsFirstStep)
            CurrentStep = Steps[CurrentStep.Number - 2];
    }

    private bool CanGenerate() => !IsBusy;

    /// <summary>Asks Claude to fill in the whole sheet from the concept, then shows the review step.</summary>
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
            Status = "Listo. Revisá la hoja y cambiá lo que quieras.";
            CurrentStep = Steps[^1];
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
        _loading = true;
        Name = character.Name;
        Race = RaceOptions.FirstOrDefault(o => o.Value == character.Race) ?? Race;
        Class = ClassOptions.FirstOrDefault(o => o.Value == character.Class) ?? Class;
        Controller = ControllerOptions.First(o => o.Value == character.Controller);
        Background = character.Background;
        UsesOtherSubclass = !ClassProgression.IsSrdSubclass(character.Class, character.Subclass, _builtEdition);
        OtherSubclass = UsesOtherSubclass ? character.Subclass.Trim() : "";
        Alignment = Srd5e.Alignments.FirstOrDefault(a => a.Id == character.Alignment);
        // Stored scores include the racial increases (2014) or the background's (2024, taken as the usual spread); the sheet shows them apart.
        if (IsRevised)
        {
            OriginOptions = Rules2024.OriginOptions(Rules2024.OriginAbilities(character.Background, character.Class), character.Class);
            Origin = OriginOptions[0];
        }
        var bonuses = IsRevised ? Origin!.Bonus : Srd5e.RacialBonuses(character.Race, character.Abilities);
        foreach (var ability in Abilities)
            ability.BaseScore = Math.Max(1, character.Abilities[ability.Ability] - bonuses[ability.Ability]);
        foreach (var skill in Skills)
            skill.IsSelected = character.SkillProficiencies.Contains(skill.Skill.Id);
        // The race's and background's skills on the sheet come off with them if the player changes either.
        _granted = ProficiencyRules.GrantedSkills(character.Race, character.Background, _builtEdition);
        _autoMarked.Clear();
        _autoMarked.UnionWith(_granted.Where(character.SkillProficiencies.Contains));
        _settingDerived = true;
        MaxHitPoints = character.MaxHitPoints;
        if (!string.IsNullOrWhiteSpace(character.Features))
            Features = character.Features;
        if (!string.IsNullOrWhiteSpace(character.Proficiencies))
            Proficiencies = character.Proficiencies;
        _settingDerived = false;
        _hitPointsEdited = true;
        _featuresEdited = !string.IsNullOrWhiteSpace(character.Features);
        _proficienciesEdited = !string.IsNullOrWhiteSpace(character.Proficiencies);
        ArmorClass = character.ArmorClass;
        Equipment = character.Equipment;
        SelectSpells(character.Spells);
        Gold = character.Coins.Gold;
        Backstory = character.Backstory;
        PersonalityTraits = character.PersonalityTraits;
        Ideals = character.Ideals;
        Bonds = character.Bonds;
        Flaws = character.Flaws;
        RollResults.Clear();
        HasRolls = false;
        _loading = false;
        UpdateExpertise();
        foreach (var skill in Skills)
            skill.IsExpert = skill.CanBeExpert && character.Expertise.Contains(skill.Skill.Id);
        // Stored scores also include the starting level's improvements: take them back off so they can be moved around.
        _keepImprovements = true;
        var improvements = ClassProgression.TakeOffImprovements(character.Abilities, bonuses, Priority(), ImprovementPoints);
        foreach (var ability in Abilities)
        {
            ability.LevelBonus = improvements[ability.Ability];
            ability.BaseScore = Math.Max(1, character.Abilities[ability.Ability] - bonuses[ability.Ability] - ability.LevelBonus);
        }
        UpdateRacialBonuses();
        // The racial bonus is recomputed from the base scores; keep the stored totals exactly.
        foreach (var ability in Abilities.Where(a => a.Score != character.Abilities[a.Ability]))
            ability.BaseScore = character.Abilities[ability.Ability] - ability.RacialBonus - ability.LevelBonus;
        _keepImprovements = false;
        // A sheet whose armor class matches its equipment keeps following it; one with its own number keeps that.
        _armorClassEdited = character.ArmorClass != SuggestedArmorClass().ArmorClass;
        OnImprovementsChanged();
        OnClassOrLevelChanged();
        OnSheetChanged();
    }

    /// <summary>The character as the sheet has it; for a participant of the room, the one they sent.</summary>
    public Character ToCharacter() => RemoteCharacter ?? Build();

    private Character Build()
    {
        var abilities = CurrentScores();
        return new Character
        {
            Name = Name.Trim(),
            Race = Race.Value,
            Class = Class.Value,
            Level = Level,
            Subclass = SubclassName,
            Experience = Srd5e.ExperienceAtLevel(Level),
            Background = Background.Trim(),
            Abilities = abilities,
            MaxHitPoints = MaxHitPoints,
            ArmorClass = ArmorClass,
            Speed = Srd5e.RaceById(Race.Value, _builtEdition)?.Speed ?? 30,
            SkillProficiencies = Skills.Where(s => s.IsSelected).Select(s => s.Skill.Id).ToList(),
            Expertise = Skills.Where(s => s.IsSelected && s.IsExpert).Select(s => s.Skill.Id).ToList(),
            Proficiencies = Proficiencies.Trim(),
            Equipment = Equipment.Trim(),
            Spells = SelectedSpells().OrderBy(s => s.Spell.Level).ThenBy(s => s.Spell.Spanish).Select(s => s.Spell.Name).ToList(),
            Backstory = Backstory.Trim(),
            Controller = Controller.Value,
            Alignment = Alignment?.Id ?? "",
            PersonalityTraits = PersonalityTraits.Trim(),
            Ideals = Ideals.Trim(),
            Bonds = Bonds.Trim(),
            Flaws = Flaws.Trim(),
            Features = Features.Trim(),
            Coins = Coins.None with { Gold = Math.Max(0, Gold) },
        };
    }

    /// <summary>Called when the starting level changes in the campaign form.</summary>
    public void OnLevelChanged()
    {
        UpdateExpertise();
        UpdateRacialBonuses();
        OnClassOrLevelChanged();
        OnSheetChanged();
    }
}
