using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;

namespace DndAi.Core.ViewModels;

/// <summary>A spell to tick in the level up's lists.</summary>
public sealed partial class LevelUpSpellOption : ObservableObject
{
    private readonly Action<LevelUpSpellOption> _changed;

    public LevelUpSpellOption(SrdSpells.SpellInfo spell, Action<LevelUpSpellOption> changed)
    {
        Spell = spell;
        _changed = changed;
    }

    public SrdSpells.SpellInfo Spell { get; }

    public string Name => Spell.Spanish;

    public string Details => Spell.Details;

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _changed(this);
}

/// <summary>A skill to tick for this level's expertise.</summary>
public sealed partial class LevelUpSkillOption(string id, string name, Action<LevelUpSkillOption> changed) : ObservableObject
{
    public string Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => changed(this);
}

public sealed record AbilityOption(Ability Ability, string Name, int Score)
{
    public string Label => $"{Name} ({Score})";

    public override string ToString() => Label;
}

public sealed record SubclassOption(string Name, string Summary, bool IsSrd)
{
    public string Label => IsSrd ? $"{Name} (SRD)" : Name;

    public override string ToString() => Label;
}

/// <summary>
/// The level up, step by step, shared by the DM's app and the joined player's: hit points (average or a roll the DM's app
/// makes), the ability score improvement or a feat, the subclass, new cantrips and spells (with the swap of one known spell),
/// and the preview of the whole new sheet. The player sends the choice to the DM; the DM can change it and approves it.
/// </summary>
public sealed partial class LevelUpViewModel : ObservableObject
{
    private bool _loading;

    /// <param name="rollNote">Who rolls the hit die when the player picks rolling, said next to the roll.</param>
    /// <param name="granted">The DM granted this level (a milestone at a campaign Claude runs), whatever the experience.</param>
    public LevelUpViewModel(LevelUpPlan plan, LevelUpChoice? choice = null, string? rollNote = null, bool granted = false)
    {
        Plan = plan;
        _granted = granted;
        _rollNote = rollNote ?? "la tirada la hace la app del DM cuando aprueba";
        var c = plan.Character;
        AbilityOptions = Srd5e.AbilityNames.Select(a => new AbilityOption(a.Ability, a.Name, c.Abilities[a.Ability])).ToList();
        if (plan.SrdSubclass is { } srd)
            SubclassOptions.Add(new SubclassOption(srd.Name, srd.Summary, true));
        foreach (var s in plan.HandbookSubclasses)
            SubclassOptions.Add(new SubclassOption(s.Name, s.Summary, false));
        foreach (var s in plan.CantripOptions)
            Cantrips.Add(new LevelUpSpellOption(s, SpellTicked));
        foreach (var s in plan.SpellOptions)
            Spells.Add(new LevelUpSpellOption(s, SpellTicked));
        ReplaceableSpells = plan.KnownSpells.Select(SrdSpells.Display).ToList();
        foreach (var id in plan.ExpertiseOptions)
            ExpertiseOptions.Add(new LevelUpSkillOption(id, Srd5e.SkillById(id)!.Name, SkillTicked));
        Load(choice ?? LevelUp.DefaultChoice(plan));
    }

    public LevelUpPlan Plan { get; }

    public string Title => $"{Plan.Character.Name} sube al nivel {Plan.Level}";

    private readonly bool _granted;

    public string ExperienceText => LevelUp.HasExperience(Plan.Character)
        ? $"Tiene {Plan.Character.Experience:N0} PX: le alcanza para el nivel {Plan.Level}."
        : _granted ? $"El DM le dio el nivel {Plan.Level}."
        : $"Tiene {Plan.Character.Experience:N0} PX de los {Srd5e.ExperienceAtLevel(Plan.Level):N0} del nivel {Plan.Level}: lo decide el DM.";

    // --- Hit points -------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    private bool _useAverage = true;

    partial void OnUseAverageChanged(bool value)
    {
        OnPropertyChanged(nameof(UseRoll));
        Refresh();
    }

    /// <summary>The other radio button of the hit points.</summary>
    public bool UseRoll
    {
        get => !UseAverage;
        set => UseAverage = !value;
    }

    public string AverageText
    {
        get
        {
            var con = LevelUp.Abilities(Plan, Choice).ModifierOf(Ability.Constitution);
            return $"Promedio: {Plan.AverageDie} {Signed(con)} CON = {Math.Max(1, Plan.AverageDie + con)}";
        }
    }

    private readonly string _rollNote;

    public string RollText => $"Tirar 1d{Plan.HitDie} {Signed(LevelUp.Abilities(Plan, Choice).ModifierOf(Ability.Constitution))} CON ({_rollNote})";

    // --- Improvement ------------------------------------------------------------------------------------------------------

    public bool HasImprovement => Plan.ImprovementDue;

    public string ImprovementHint => Plan.Edition == RulesEdition.Revised2024
        ? "Este nivel da una dote: la de Mejora de característica (+2 a una o +1 a dos, hasta 20) u otra que el DM permita."
        : "Este nivel da una mejora de característica: +2 a una o +1 a dos (hasta 20), o una dote si el DM las permite.";

    public IReadOnlyList<AbilityOption> AbilityOptions { get; }

    [ObservableProperty]
    private bool _isPlusTwo = true;

    [ObservableProperty]
    private bool _isPlusOneOne;

    [ObservableProperty]
    private bool _isFeat;

    [ObservableProperty]
    private AbilityOption? _firstAbility;

    [ObservableProperty]
    private AbilityOption? _secondAbility;

    [ObservableProperty]
    private string _feat = "";

    public bool ShowsFirst => !IsFeat;

    public bool ShowsSecond => IsPlusOneOne;

    partial void OnIsPlusTwoChanged(bool value) => Refresh();

    partial void OnIsPlusOneOneChanged(bool value) => Refresh();

    partial void OnIsFeatChanged(bool value) => Refresh();

    partial void OnFirstAbilityChanged(AbilityOption? value) => Refresh();

    partial void OnSecondAbilityChanged(AbilityOption? value) => Refresh();

    partial void OnFeatChanged(string value) => Refresh();

    // --- Subclass ---------------------------------------------------------------------------------------------------------

    public bool HasSubclass => Plan.SubclassDue;

    public string SubclassHint => $"En el nivel {Plan.Level} elegís tu subclase. La del SRD trae sus rasgos en la hoja; las del Manual del Jugador van por nombre y sus rasgos los aplica el DM. También podés escribir otra.";

    public ObservableCollection<SubclassOption> SubclassOptions { get; } = [];

    [ObservableProperty]
    private string _subclass = "";

    partial void OnSubclassChanged(string value) => Refresh();

    public string SubclassSummary => SubclassOptions.FirstOrDefault(o => string.Equals(o.Name, Subclass.Trim(), StringComparison.OrdinalIgnoreCase)) is { } o
        ? o.Summary
        : ClassProgression.FindHandbookSubclass(Plan.Character.Class, Subclass, Plan.Edition)?.Summary ?? "";

    // --- Spells -----------------------------------------------------------------------------------------------------------

    public ObservableCollection<LevelUpSpellOption> Cantrips { get; } = [];

    public ObservableCollection<LevelUpSpellOption> Spells { get; } = [];

    public bool HasCantrips => Plan.NewCantrips > 0 && Cantrips.Count > 0;

    public int SpellCount => Plan.NewSpells(LevelUp.Abilities(Plan, Choice));

    public bool HasSpells => SpellCount > 0 && Spells.Count > 0;

    public string CantripsHint => $"Elegí {Plan.NewCantrips} truco(s) nuevo(s): llevás {Cantrips.Count(s => s.IsSelected)}.";

    public string SpellsHint => $"Elegí {SpellCount} conjuro(s) nuevo(s), hasta de {Plan.MaxSpellLevel}.º nivel: llevás {Spells.Count(s => s.IsSelected)}.";

    public bool CanReplace => Plan.CanReplaceSpell && ReplaceableSpells.Count > 0;

    public IReadOnlyList<string> ReplaceableSpells { get; }

    public IReadOnlyList<string> ReplacementOptions => Spells.Select(s => s.Name).ToList();

    [ObservableProperty]
    private string? _replacedSpell;

    [ObservableProperty]
    private string? _replacementSpell;

    partial void OnReplacedSpellChanged(string? value) => Refresh();

    partial void OnReplacementSpellChanged(string? value) => Refresh();

    /// <summary>A tick past the level's count is taken back, so the lists never hold more than the level gives.</summary>
    private void SpellTicked(LevelUpSpellOption option)
    {
        if (_loading)
            return;
        if (option.IsSelected)
        {
            var (list, max) = Cantrips.Contains(option) ? (Cantrips, Plan.NewCantrips) : (Spells, SpellCount);
            if (list.Count(s => s.IsSelected) > max)
            {
                option.IsSelected = false;
                return;
            }
        }
        Refresh();
    }

    // --- Expertise --------------------------------------------------------------------------------------------------------

    public ObservableCollection<LevelUpSkillOption> ExpertiseOptions { get; } = [];

    public bool HasExpertise => Plan.NewExpertise > 0 && ExpertiseOptions.Count > 0;

    public string ExpertiseHint => $"Pericia: elegí {Plan.NewExpertise} habilidad(es) en las que ya sos competente; sumás el doble de competencia. Llevás {ExpertiseOptions.Count(s => s.IsSelected)}.";

    private void SkillTicked(LevelUpSkillOption option)
    {
        if (_loading)
            return;
        if (option.IsSelected && ExpertiseOptions.Count(s => s.IsSelected) > Plan.NewExpertise)
        {
            option.IsSelected = false;
            return;
        }
        Refresh();
    }

    // --- The whole --------------------------------------------------------------------------------------------------------

    /// <summary>What is picked now.</summary>
    public LevelUpChoice Choice => new()
    {
        HitPoints = UseAverage ? HitPointMethod.Average : HitPointMethod.Roll,
        Improvement = IsFeat ? ImprovementKind.Feat : IsPlusOneOne ? ImprovementKind.PlusOneOne : ImprovementKind.PlusTwo,
        First = FirstAbility?.Ability,
        Second = IsPlusOneOne ? SecondAbility?.Ability : null,
        Feat = IsFeat ? Feat.Trim() : "",
        Subclass = HasSubclass ? Subclass.Trim() : "",
        NewCantrips = Cantrips.Where(s => s.IsSelected).Select(s => s.Spell.Name).ToList(),
        NewSpells = Spells.Where(s => s.IsSelected).Select(s => s.Spell.Name).ToList(),
        ReplacedSpell = CanReplace && ReplacementSpell is not null ? SrdSpells.Find(ReplacedSpell, Plan.Edition)?.Name ?? ReplacedSpell ?? "" : "",
        ReplacementSpell = CanReplace && ReplacedSpell is not null
            ? Spells.FirstOrDefault(s => s.Name == ReplacementSpell)?.Spell.Name ?? ""
            : "",
        Expertise = ExpertiseOptions.Where(s => s.IsSelected).Select(s => s.Id).ToList(),
    };

    /// <summary>What the choice is missing or has wrong, or null when it is ready.</summary>
    public string? Problem => LevelUp.Check(Plan, Choice);

    public bool IsReady => Problem is null;

    /// <summary>The level as it would go on the sheet now.</summary>
    public LevelUpProposal Preview => LevelUp.Apply(Plan, Choice);

    public IReadOnlyList<string> PreviewLines => Preview.Changes;

    /// <summary>Picks a choice (the player's, sent to the DM) in the lists.</summary>
    public void Load(LevelUpChoice choice)
    {
        _loading = true;
        UseAverage = choice.HitPoints == HitPointMethod.Average;
        IsFeat = choice.Improvement == ImprovementKind.Feat;
        IsPlusOneOne = choice.Improvement == ImprovementKind.PlusOneOne;
        IsPlusTwo = choice.Improvement == ImprovementKind.PlusTwo;
        FirstAbility = AbilityOptions.FirstOrDefault(a => a.Ability == choice.First);
        SecondAbility = AbilityOptions.FirstOrDefault(a => a.Ability == choice.Second);
        Feat = choice.Feat;
        Subclass = choice.Subclass;
        bool Picked(IReadOnlyList<string> names, SrdSpells.SpellInfo spell) =>
            names.Any(n => string.Equals(SrdSpells.Find(n, Plan.Edition)?.Name ?? n, spell.Name, StringComparison.OrdinalIgnoreCase));
        // Only as many as the level gives: a choice from elsewhere cannot tick more.
        var cantrips = 0;
        foreach (var s in Cantrips)
            s.IsSelected = Picked(choice.NewCantrips, s.Spell) && cantrips++ < Plan.NewCantrips;
        var spells = 0;
        var count = Plan.NewSpells(LevelUp.Abilities(Plan, choice));
        foreach (var s in Spells)
            s.IsSelected = Picked(choice.NewSpells, s.Spell) && spells++ < count;
        ReplacedSpell = ReplaceableSpells.FirstOrDefault(n => SrdSpells.Find(n, Plan.Edition)?.Name == SrdSpells.Find(choice.ReplacedSpell, Plan.Edition)?.Name && choice.ReplacedSpell.Length > 0);
        ReplacementSpell = Spells.FirstOrDefault(s => string.Equals(s.Spell.Name, choice.ReplacementSpell, StringComparison.OrdinalIgnoreCase))?.Name;
        var experts = 0;
        foreach (var s in ExpertiseOptions)
            s.IsSelected = (choice.Expertise ?? []).Contains(s.Id) && experts++ < Plan.NewExpertise;
        _loading = false;
        Refresh();
    }

    private void Refresh()
    {
        if (_loading)
            return;
        // A lower improvement may take back prepared spells the higher one gave.
        var count = SpellCount;
        foreach (var extra in Spells.Where(s => s.IsSelected).Skip(count).ToList())
        {
            _loading = true;
            extra.IsSelected = false;
            _loading = false;
        }
        OnPropertyChanged(nameof(ShowsFirst));
        OnPropertyChanged(nameof(ShowsSecond));
        OnPropertyChanged(nameof(AverageText));
        OnPropertyChanged(nameof(RollText));
        OnPropertyChanged(nameof(SubclassSummary));
        OnPropertyChanged(nameof(SpellCount));
        OnPropertyChanged(nameof(HasSpells));
        OnPropertyChanged(nameof(CantripsHint));
        OnPropertyChanged(nameof(SpellsHint));
        OnPropertyChanged(nameof(ExpertiseHint));
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(PreviewLines));
    }

    private static string Signed(int n) => n >= 0 ? $"+ {n}" : $"− {-n}";
}
