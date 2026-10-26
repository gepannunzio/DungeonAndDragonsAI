using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Dice;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The dice tray: pick a die and a modifier, roll it with a short tumbling animation or type in a result
/// rolled with real dice. Each result is handed to <c>onResult</c> as the line to send to the DM.
/// </summary>
public sealed partial class DiceTrayViewModel : ObservableObject
{
    /// <summary>How many random faces flash by before the result lands.</summary>
    public const int AnimationFrames = 12;

    public static readonly TimeSpan FrameDelay = TimeSpan.FromMilliseconds(55);

    private readonly DiceRoller _roller;
    private readonly Action<string> _onResult;
    private readonly Func<TimeSpan, Task> _delay;

    /// <param name="delay">Waits between animation frames; tests pass one that returns at once.</param>
    public DiceTrayViewModel(DiceRoller roller, Action<string> onResult, Func<TimeSpan, Task>? delay = null)
    {
        _roller = roller;
        _onResult = onResult;
        _delay = delay ?? (t => Task.Delay(t));
        _mode = ModeOptions[0];
    }

    /// <summary>A roll was made, with what it was for. The lobby shows it to the other players.</summary>
    public event Action<DiceRoll, string?>? Rolled;

    public IReadOnlyList<int> Dice => DiceExpression.StandardDice;

    public IReadOnlyList<Option<RollMode>> ModeOptions { get; } =
    [
        new(RollMode.Normal, "Normal"),
        new(RollMode.Advantage, "Con ventaja"),
        new(RollMode.Disadvantage, "Con desventaja"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Expression), nameof(CanUseMode))]
    private int _sides = 20;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Expression), nameof(CanUseMode))]
    private int _count = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Expression))]
    private int _modifier;

    [ObservableProperty]
    private Option<RollMode> _mode;

    /// <summary>What is being rolled, for example "Bram, Sigilo". Cleared after each roll.</summary>
    [ObservableProperty]
    private string? _label;

    /// <summary>The face shown on the die: random while tumbling, then the result.</summary>
    [ObservableProperty]
    private string _face = "20";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RollCommand), nameof(UseManualResultCommand))]
    private bool _isRolling;

    [ObservableProperty]
    private DiceRoll? _lastRoll;

    /// <summary>The last result as it was sent, shown under the die.</summary>
    [ObservableProperty]
    private string? _lastResult;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UseManualResultCommand))]
    private string _manualResult = "";

    [ObservableProperty]
    private string? _error;

    public DiceExpression Expression => new(Math.Clamp(Count, 1, 100), Sides, Modifier);

    /// <summary>Advantage and disadvantage only apply to a single d20.</summary>
    public bool CanUseMode => Sides == 20 && Count == 1;

    [RelayCommand]
    private void SelectDie(int sides)
    {
        Sides = sides;
        Face = sides.ToString(CultureInfo.InvariantCulture);
    }

    [RelayCommand]
    private void AddDie() => Count = Math.Min(Count + 1, 20);

    [RelayCommand]
    private void RemoveDie() => Count = Math.Max(Count - 1, 1);

    [RelayCommand]
    private void IncreaseModifier() => Modifier = Math.Min(Modifier + 1, 20);

    [RelayCommand]
    private void DecreaseModifier() => Modifier = Math.Max(Modifier - 1, -20);

    /// <summary>Sets up a roll from a character sheet (a skill, a save, an ability) and rolls it.</summary>
    public Task RollForAsync(string label, DiceExpression expression)
    {
        Count = expression.Count;
        Sides = expression.Sides;
        Modifier = expression.Modifier;
        Label = label;
        return RollAsync();
    }

    private bool CanRoll() => !IsRolling;

    [RelayCommand(CanExecute = nameof(CanRoll))]
    private async Task RollAsync()
    {
        Error = null;
        IsRolling = true;
        try
        {
            var expression = Expression;
            for (var i = 0; i < AnimationFrames; i++)
            {
                Face = _roller.RollDie(expression.Sides).ToString(CultureInfo.InvariantCulture);
                await _delay(FrameDelay);
            }

            var roll = _roller.Roll(expression, CanUseMode ? Mode.Value : RollMode.Normal);
            Face = roll.Kept.Sum().ToString(CultureInfo.InvariantCulture);
            Publish(roll);
        }
        finally
        {
            IsRolling = false;
        }
    }

    private bool CanUseManual() => !IsRolling && !string.IsNullOrWhiteSpace(ManualResult);

    /// <summary>Uses a total rolled with real dice, modifier included.</summary>
    [RelayCommand(CanExecute = nameof(CanUseManual))]
    private void UseManualResult()
    {
        var expression = Expression;
        if (!int.TryParse(ManualResult.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var total)
            || total < expression.Minimum || total > expression.Maximum)
        {
            Error = $"Con {expression} el total va de {expression.Minimum} a {expression.Maximum}.";
            return;
        }

        Error = null;
        ManualResult = "";
        var roll = DiceRoller.Manual(expression, total, CanUseMode ? Mode.Value : RollMode.Normal);
        Face = (total - expression.Modifier).ToString(CultureInfo.InvariantCulture);
        Publish(roll);
    }

    private void Publish(DiceRoll roll)
    {
        LastRoll = roll;
        LastResult = "🎲 " + roll.Describe(Label);
        Rolled?.Invoke(roll, Label);
        Label = null;
        Mode = ModeOptions[0];
        _onResult(LastResult);
    }
}
