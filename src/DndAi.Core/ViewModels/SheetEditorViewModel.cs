using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Characters;

namespace DndAi.Core.ViewModels;

/// <summary>
/// What changes on a sheet in play at a table a person runs: hit points, death saves, inspiration, experience, coins and
/// items, typed straight on the sheet once «Editar» is on. The DM edits any sheet and a player their own; each change goes
/// to the character's channel, so the DM sees the player's and the player the DM's.
/// </summary>
public sealed partial class SheetEditorViewModel : ObservableObject
{
    public const int MaxItemLength = 80;

    private readonly Func<SheetChange, Task<string?>> _apply;
    private Character? _character;

    /// <param name="apply">Makes the change; returns why it could not, or null.</param>
    public SheetEditorViewModel(Func<SheetChange, Task<string?>> apply)
    {
        _apply = apply;
    }

    public bool HasCharacter => _character is not null;

    public string Title => _character is null ? "" : $"Cambiar la hoja de {_character.Name}";

    public string MaxHitPointsText => _character is null ? "" : $"de {_character.MaxHitPoints}";

    /// <summary>What the equipment holds now, to pick one to take out.</summary>
    public IReadOnlyList<string> Items => _character is null ? [] : Characters.Items.Split(_character.Equipment);

    [ObservableProperty]
    private int _hitPoints;

    [ObservableProperty]
    private int _temporaryHitPoints;

    [ObservableProperty]
    private int _hitDiceUsed;

    [ObservableProperty]
    private int _deathSaveSuccesses;

    [ObservableProperty]
    private int _deathSaveFailures;

    [ObservableProperty]
    private bool _inspiration;

    [ObservableProperty]
    private int _experience;

    [ObservableProperty]
    private int _copper;

    [ObservableProperty]
    private int _silver;

    [ObservableProperty]
    private int _electrum;

    [ObservableProperty]
    private int _gold;

    [ObservableProperty]
    private int _platinum;

    [ObservableProperty]
    private string _addItem = "";

    [ObservableProperty]
    private string? _removeItem;

    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private bool _isApplying;

    /// <summary>The sheet shows boxes to type in instead of its numbers.</summary>
    [ObservableProperty]
    private bool _isEditing;

    [RelayCommand]
    private void StartEditing()
    {
        if (_character is null)
            return;
        Status = null;
        Fill();
        IsEditing = true;
    }

    /// <summary>Leaves the sheet as it was.</summary>
    [RelayCommand]
    private void StopEditing()
    {
        Reset();
        IsEditing = false;
    }

    /// <summary>
    /// Shows a character's sheet as it is now. The same character coming back from the table (a refresh) does not undo what
    /// is being typed: it only reloads while nothing was changed.
    /// </summary>
    public void Load(Character? character)
    {
        var same = character is not null && _character is not null && string.Equals(character.Name, _character.Name, StringComparison.OrdinalIgnoreCase);
        if (same && Build() is not null && !IsApplying)
        {
            _character = character;
            OnPropertyChanged(nameof(Items));
            return;
        }
        _character = character;
        if (!same)
        {
            Status = null;
            IsEditing = false;
        }
        Fill();
    }

    private void Fill()
    {
        var c = _character;
        HitPoints = c?.HitPoints ?? 0;
        TemporaryHitPoints = c?.TemporaryHitPoints ?? 0;
        HitDiceUsed = c?.HitDiceUsed ?? 0;
        DeathSaveSuccesses = c?.DeathSaveSuccesses ?? 0;
        DeathSaveFailures = c?.DeathSaveFailures ?? 0;
        Inspiration = c?.Inspiration ?? false;
        Experience = c?.Experience ?? 0;
        Copper = c?.Coins.Copper ?? 0;
        Silver = c?.Coins.Silver ?? 0;
        Electrum = c?.Coins.Electrum ?? 0;
        Gold = c?.Coins.Gold ?? 0;
        Platinum = c?.Coins.Platinum ?? 0;
        AddItem = "";
        RemoveItem = null;
        OnPropertyChanged(nameof(HasCharacter));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(MaxHitPointsText));
        OnPropertyChanged(nameof(Items));
    }

    /// <summary>The change typed so far, with only what differs from the sheet; null when nothing does.</summary>
    public SheetChange? Build()
    {
        if (_character is not { } c)
            return null;
        static int? Diff(int value, int was) => value == was ? null : value;
        var add = AddItem.Trim();
        var change = new SheetChange(c.Name)
        {
            HitPoints = Diff(HitPoints, c.HitPoints),
            TemporaryHitPoints = Diff(TemporaryHitPoints, c.TemporaryHitPoints),
            HitDiceUsed = Diff(HitDiceUsed, c.HitDiceUsed),
            DeathSaveSuccesses = Diff(DeathSaveSuccesses, c.DeathSaveSuccesses),
            DeathSaveFailures = Diff(DeathSaveFailures, c.DeathSaveFailures),
            Inspiration = Inspiration == c.Inspiration ? null : Inspiration,
            Experience = Diff(Experience, c.Experience),
            Copper = Diff(Copper, c.Coins.Copper),
            Silver = Diff(Silver, c.Coins.Silver),
            Electrum = Diff(Electrum, c.Coins.Electrum),
            Gold = Diff(Gold, c.Coins.Gold),
            Platinum = Diff(Platinum, c.Coins.Platinum),
            AddItems = add.Length > 0 ? [add] : [],
            RemoveItems = RemoveItem is { Length: > 0 } remove ? [remove] : [],
        };
        return SheetChange.Describe(c, change.ApplyTo(c)).Length == 0 ? null : change;
    }

    private bool CanApply() => !IsApplying;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (AddItem.Trim().Length > MaxItemLength)
        {
            Status = $"El objeto es demasiado largo (máximo {MaxItemLength} caracteres).";
            return;
        }
        if (Build() is not { } change)
        {
            Status = "No cambiaste nada.";
            return;
        }
        IsApplying = true;
        try
        {
            Status = await _apply(change);
            if (Status is null)
            {
                Fill();
                IsEditing = false;
            }
        }
        finally
        {
            IsApplying = false;
        }
    }

    /// <summary>Back to what the sheet says.</summary>
    [RelayCommand]
    private void Reset()
    {
        Status = null;
        Fill();
    }
}
