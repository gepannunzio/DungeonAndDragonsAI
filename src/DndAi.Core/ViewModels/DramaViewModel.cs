using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Audio;

namespace DndAi.Core.ViewModels;

public enum DramaKind
{
    /// <summary>The player's character fell to 0 hit points.</summary>
    Fall,

    /// <summary>The player's character went up a level.</summary>
    LevelUp,

    /// <summary>The DM played the victory music.</summary>
    Victory,
}

/// <summary>A moment the screen marks for a few seconds: what happened, big, and who it happened to.</summary>
public sealed record DramaMoment(DramaKind Kind, string Title, string? Subtitle = null)
{
    public static DramaMoment Fall(IReadOnlyList<string> names) => new(DramaKind.Fall,
        names.Count == 1 ? $"{names[0]} cae" : $"{string.Join(", ", names.SkipLast(1))} y {names[^1]} caen",
        "A 0 puntos de golpe: salvaciones de muerte");

    public static DramaMoment LevelUp(string name, int level) => new(DramaKind.LevelUp, $"¡Nivel {level}!", name);

    public static DramaMoment Victory { get; } = new(DramaKind.Victory, "¡Victoria!");
}

/// <summary>
/// The dramatic moments of a screen: a character of the player's falling to 0 hit points (the heartbeat, the room going grey
/// and red), a level up (gold and laurels), the victory music (a banner). Each shows for <see cref="Duration"/> or until it is
/// clicked; while one of the player's characters stays at 0 hit points the screen's edges keep a faint red. Live events only,
/// and the app hides it all with the visual effects off (Configuración → Apariencia).
/// </summary>
public sealed partial class DramaViewModel(Func<TimeSpan, CancellationToken, Task>? delay = null) : ObservableObject
{
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(4.5);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    private CancellationTokenSource? _showing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMoment), nameof(IsFall), nameof(IsLevelUp), nameof(IsVictory))]
    private DramaMoment? _moment;

    public bool HasMoment => Moment is not null;

    public bool IsFall => Moment?.Kind == DramaKind.Fall;

    public bool IsLevelUp => Moment?.Kind == DramaKind.LevelUp;

    public bool IsVictory => Moment?.Kind == DramaKind.Victory;

    /// <summary>"Bram está a 0 PV", while one of the player's characters is; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDying))]
    private string? _dying;

    public bool IsDying => Dying is not null;

    public void Show(DramaMoment moment)
    {
        _showing?.Cancel();
        var showing = _showing = new CancellationTokenSource();
        // Cleared first, so the same kind twice in a row plays again.
        Moment = null;
        Moment = moment;
        if (moment.Kind == DramaKind.Fall)
            Sfx.Play(SoundEffect.Heartbeat);
        _ = HideLaterAsync(moment, showing.Token);
    }

    private async Task HideLaterAsync(DramaMoment moment, CancellationToken cancellationToken)
    {
        try
        {
            await _delay(Duration, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (!cancellationToken.IsCancellationRequested && ReferenceEquals(Moment, moment))
            Moment = null;
    }

    [RelayCommand]
    private void Dismiss()
    {
        _showing?.Cancel();
        Moment = null;
    }

    /// <summary>The player's characters now at 0 hit points (with hit points to lose), for the red at the screen's edges.</summary>
    public void SetDying(IEnumerable<string> names)
    {
        var list = names.ToList();
        Dying = list.Count switch
        {
            0 => null,
            1 => $"{list[0]} está a 0 PV: salvaciones de muerte",
            _ => $"{string.Join(", ", list.SkipLast(1))} y {list[^1]} están a 0 PV: salvaciones de muerte",
        };
    }
}
