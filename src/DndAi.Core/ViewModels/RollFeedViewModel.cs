using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DndAi.Core.Audio;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The rolls other people make at a shared table, shown as they happen: the dice tumble for a moment, land on the faces the
/// host rolled, and the total stays up with the name of who rolled. Rolls already made when the table was opened are not replayed.
/// </summary>
public sealed partial class RollFeedViewModel : ObservableObject
{
    public const int TumbleFrames = 10;

    public static readonly TimeSpan FrameDelay = TimeSpan.FromMilliseconds(60);

    /// <summary>How long a result stays up when nothing else was rolled.</summary>
    public static readonly TimeSpan HoldDelay = TimeSpan.FromSeconds(4);

    /// <summary>How long a result stays up when more rolls are waiting.</summary>
    public static readonly TimeSpan ShortHoldDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>A pile of dice is shown as this many at most; the total still counts them all.</summary>
    public const int MaxShownDice = 10;

    private readonly Func<TimeSpan, Task> _delay;
    private readonly DiceRoller _tumble;
    private readonly Queue<LobbyDiceRoll> _waiting = new();
    private long? _lastSeen;
    private bool _running;

    /// <param name="skip">Leaves out rolls this screen already showed its own way (the host's own, in the host's dice tray).</param>
    public RollFeedViewModel(Func<TimeSpan, Task>? delay = null, DiceRoller? faces = null, Func<LobbyDiceRoll, bool>? skip = null)
    {
        _delay = delay ?? (t => Task.Delay(t));
        _tumble = faces ?? new DiceRoller();
        _skip = skip ?? (_ => false);
    }

    private readonly Func<LobbyDiceRoll, bool> _skip;

    /// <summary>The roll on screen, or null when nothing is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(Title), nameof(Detail), nameof(TotalText), nameof(Sides))]
    private LobbyDiceRoll? _current;

    public bool IsVisible => Current is not null;

    /// <summary>The dice shown, each with its shape: random faces while tumbling, then the ones that fell.</summary>
    [ObservableProperty]
    private IReadOnlyList<DieFace> _faces = [];

    /// <summary>How the roll on screen landed (a lone d20's 20 or 1); plain while it tumbles.</summary>
    [ObservableProperty]
    private DieOutcome _outcome;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalText), nameof(IsLanded))]
    private bool _isTumbling;

    public bool IsLanded => Current is not null && !IsTumbling;

    /// <summary>"Lira (Ana) tira" or "Lira (Ana) · Ataque con espada".</summary>
    public string Title => Current is null ? "" : Current.Label is { } label ? $"{Current.Roller} · {label}" : $"{Current.Roller} tira";

    /// <summary>The line the DM gets, without the die emoji: "Ataque: 1d20+5 = 19 (14+5)".</summary>
    public string Detail => Current?.Line.Replace("🎲 ", "") ?? "";

    public string TotalText => Current is null || IsTumbling ? "…" : Current.Total.ToString(CultureInfo.InvariantCulture);

    /// <summary>The die drawn under the faces: "d20".</summary>
    public string Sides => Current is not null && DiceExpression.TryParse(Current.Expression, out var e) ? $"d{e.Sides}" : "";

    /// <summary>Takes the table's latest rolls and shows the new ones, one after another.</summary>
    public void Show(IReadOnlyList<LobbyDiceRoll>? rolls)
    {
        rolls ??= [];
        var newest = rolls.Count == 0 ? 0 : rolls.Max(r => r.Id);
        if (_lastSeen is null)
        {
            _lastSeen = newest;
            return;
        }
        foreach (var roll in rolls.Where(r => r.Id > _lastSeen).OrderBy(r => r.Id))
        {
            if (!_skip(roll))
                _waiting.Enqueue(roll);
        }
        _lastSeen = Math.Max(_lastSeen.Value, newest);
        if (!_running && _waiting.Count > 0)
            _ = RunAsync();
    }

    /// <summary>Forgets what was shown, for a table opened again.</summary>
    public void Reset()
    {
        _lastSeen = null;
        _waiting.Clear();
    }

    /// <summary>The run started last, so tests can wait for it.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    private Task RunAsync()
    {
        _running = true;
        return Running = Loop();

        async Task Loop()
        {
            try
            {
                while (_waiting.TryDequeue(out var roll))
                {
                    var sides = DiceExpression.TryParse(roll.Expression, out var e) ? e.Sides : 20;
                    var count = Math.Clamp(roll.Dice.Count, 1, MaxShownDice);
                    Current = roll;
                    Outcome = DieOutcome.Plain;
                    IsTumbling = true;
                    Sfx.Play(SoundEffect.DiceRoll);
                    for (var i = 0; i < TumbleFrames; i++)
                    {
                        Faces = DieFace.Tumbling(_tumble, sides, count, MaxShownDice);
                        await _delay(FrameDelay);
                    }
                    var landed = roll.ToDiceRoll();
                    Faces = roll.Manual
                        ? [new DieFace(sides, (roll.Total - (e?.Modifier ?? 0)).ToString(CultureInfo.InvariantCulture))]
                        : DieFace.Of(landed, MaxShownDice);
                    Outcome = roll.Critical || landed.IsCriticalHit ? DieOutcome.Critical
                        : roll.Fumble || landed.IsCriticalMiss ? DieOutcome.Fumble
                        : DieOutcome.Plain;
                    if (Outcome == DieOutcome.Critical)
                        Sfx.Play(SoundEffect.Critical);
                    else if (Outcome == DieOutcome.Fumble)
                        Sfx.Play(SoundEffect.Fumble);
                    IsTumbling = false;
                    await _delay(_waiting.Count > 0 ? ShortHoldDelay : HoldDelay);
                }
                Current = null;
                Faces = [];
                Outcome = DieOutcome.Plain;
            }
            finally
            {
                _running = false;
            }
        }
    }
}
