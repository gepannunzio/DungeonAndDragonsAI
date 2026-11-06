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
    private readonly Func<DiceExpression, RollMode, string?, Task<DiceRoll>>? _remote;

    /// <param name="delay">Waits between animation frames; tests pass one that returns at once.</param>
    /// <param name="remote">
    /// Rolls somewhere else (the host of a shared table) and returns what fell; the die tumbles until it answers. Such a
    /// tray takes no totals rolled with real dice, since nobody else could see them. It throws a <see cref="Lobby.LobbyException"/> on failure.
    /// </param>
    public DiceTrayViewModel(DiceRoller roller, Action<string> onResult, Func<TimeSpan, Task>? delay = null,
        Func<DiceExpression, RollMode, string?, Task<DiceRoll>>? remote = null)
    {
        _remote = remote;
        _roller = roller;
        _onResult = onResult;
        _delay = delay ?? (t => Task.Delay(t));
        _mode = ModeOptions[0];
    }

    /// <summary>A roll was made, with what it was for. The lobby shows it to the other players.</summary>
    public event Action<DiceRoll, string?>? Rolled;

    public IReadOnlyList<int> Dice => DiceExpression.StandardDice;

    /// <summary>Whether a total rolled with real dice can be typed in: only when this PC rolls.</summary>
    public bool AllowsManual => _remote is null;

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

    /// <summary>
    /// What a click on a sheet or a creature set the tray up for (a request being answered, a creature's roll), read by
    /// whoever handles <see cref="Rolled"/>; null for a roll set up by hand. It goes with the next roll and is cleared after it.
    /// </summary>
    public object? Context { get; private set; }

    /// <summary>A click on a sheet or a creature set the tray up; the roll waits for «Tirar».</summary>
    public event Action? Prepared;

    [RelayCommand]
    private void SelectDie(int sides)
    {
        Sides = sides;
        Face = sides.ToString(CultureInfo.InvariantCulture);
        // Picking another die by hand starts a roll of the player's own.
        Label = null;
        Context = null;
    }

    /// <summary>
    /// Sets up a roll from a character sheet (a skill, a save, an attack) or a creature, without rolling it: the player
    /// checks it, adds advantage or a bonus if they want, and rolls with «Tirar» (German, 2026-11-06).
    /// </summary>
    public void Prepare(string label, DiceExpression expression, object? context = null)
    {
        if (IsRolling)
            return;
        Count = expression.Count;
        Sides = expression.Sides;
        Modifier = expression.Modifier;
        Label = label;
        Context = context;
        Error = null;
        Face = expression.Sides.ToString(CultureInfo.InvariantCulture);
        Prepared?.Invoke();
    }

    [RelayCommand]
    private void AddDie() => Count = Math.Min(Count + 1, 20);

    [RelayCommand]
    private void RemoveDie() => Count = Math.Max(Count - 1, 1);

    [RelayCommand]
    private void IncreaseModifier() => Modifier = Math.Min(Modifier + 1, 20);

    [RelayCommand]
    private void DecreaseModifier() => Modifier = Math.Max(Modifier - 1, -20);

    /// <summary>Sets up a roll and rolls it at once, as «Tirar» would.</summary>
    public Task RollForAsync(string label, DiceExpression expression, object? context = null)
    {
        Prepare(label, expression, context);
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
            var mode = CanUseMode ? Mode.Value : RollMode.Normal;
            var rolling = _remote?.Invoke(expression, mode, Label);
            // The die keeps tumbling while the host answers.
            for (var i = 0; i < AnimationFrames || rolling is { IsCompleted: false }; i++)
            {
                Face = _roller.RollDie(expression.Sides).ToString(CultureInfo.InvariantCulture);
                await _delay(FrameDelay);
            }

            DiceRoll roll;
            try
            {
                roll = rolling is null ? _roller.Roll(expression, mode) : await rolling;
            }
            catch (Lobby.LobbyException ex)
            {
                Error = ex.Message;
                Face = expression.Sides.ToString(CultureInfo.InvariantCulture);
                return;
            }
            Face = roll.Kept.Sum().ToString(CultureInfo.InvariantCulture);
            Publish(roll);
        }
        finally
        {
            IsRolling = false;
        }
    }

    private bool CanUseManual() => AllowsManual && !IsRolling && !string.IsNullOrWhiteSpace(ManualResult);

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
        Context = null;
        Mode = ModeOptions[0];
        _onResult(LastResult);
    }
}
