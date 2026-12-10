using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

/// <summary>One roll in the history: who rolled, what for, the result and how it landed.</summary>
public sealed record RollHistoryEntry(string Who, string Text, int Total, DieOutcome Outcome, bool Mine, DateTimeOffset At)
{
    public bool IsCritical => Outcome == DieOutcome.Critical;

    public bool IsFumble => Outcome == DieOutcome.Fumble;

    /// <summary>"21:04".</summary>
    public string Time => At.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Which rolls the history shows.</summary>
public enum RollHistoryFilter
{
    All,
    Mine,
    Criticals,
}

/// <summary>
/// The rolls of this session, newest first: this player's own and, at a shared table, everyone's that this player may see.
/// It lives as long as the screen does (it is not saved: the DM's transcript keeps the rolls that matter).
/// </summary>
public sealed partial class RollHistoryViewModel : ObservableObject
{
    /// <summary>The history keeps this many rolls; older ones drop off.</summary>
    public const int Max = 200;

    private readonly List<RollHistoryEntry> _all = [];
    private readonly HashSet<long> _seenTable = [];
    private readonly Func<DateTimeOffset> _now;

    public RollHistoryViewModel(Func<DateTimeOffset>? now = null)
    {
        _now = now ?? (() => DateTimeOffset.Now);
        _filter = Filters[0];
    }

    public IReadOnlyList<Option<RollHistoryFilter>> Filters { get; } =
    [
        new(RollHistoryFilter.All, "Todas"),
        new(RollHistoryFilter.Mine, "Mías"),
        new(RollHistoryFilter.Criticals, "20 y 1 naturales"),
    ];

    [ObservableProperty]
    private Option<RollHistoryFilter>? _filter;

    partial void OnFilterChanged(Option<RollHistoryFilter>? value) => Refresh();

    /// <summary>The rolls shown, newest first.</summary>
    public ObservableCollection<RollHistoryEntry> Shown { get; } = [];

    public bool IsEmpty => Shown.Count == 0;

    /// <summary>How many rolls there are in all, for the expander's header.</summary>
    public int Count => _all.Count;

    public string Header => _all.Count == 0 ? "Historial de tiradas" : $"Historial de tiradas ({_all.Count})";

    /// <summary>A roll made on this PC, by this player.</summary>
    public void AddOwn(DiceRoll roll, string? label, string who = "Vos") =>
        Add(new RollHistoryEntry(who, roll.Describe(label), roll.Total, OutcomeOf(roll.IsCriticalHit, roll.IsCriticalMiss), true, _now()));

    /// <summary>The table's rolls as the latest view has them; the ones not seen yet go in. <paramref name="mine"/> marks this player's.</summary>
    public void AddTable(IReadOnlyList<LobbyDiceRoll>? rolls, Func<LobbyDiceRoll, bool> mine)
    {
        foreach (var roll in (rolls ?? []).OrderBy(r => r.Id))
        {
            if (!_seenTable.Add(roll.Id))
                continue;
            Add(new RollHistoryEntry(roll.Roller, roll.Line.Replace("🎲 ", ""), roll.Total, OutcomeOf(roll.Critical, roll.Fumble), mine(roll), _now()));
        }
    }

    [RelayCommand]
    private void Clear()
    {
        _all.Clear();
        Refresh();
    }

    private static DieOutcome OutcomeOf(bool critical, bool fumble) =>
        critical ? DieOutcome.Critical : fumble ? DieOutcome.Fumble : DieOutcome.Plain;

    private void Add(RollHistoryEntry entry)
    {
        _all.Insert(0, entry);
        if (Passes(entry))
            Shown.Insert(0, entry);
        if (_all.Count > Max)
        {
            var oldest = _all[^1];
            _all.RemoveAt(_all.Count - 1);
            for (var i = Shown.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(Shown[i], oldest))
                {
                    Shown.RemoveAt(i);
                    break;
                }
            }
        }
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(Header));
    }

    private bool Passes(RollHistoryEntry entry) => (Filter?.Value ?? RollHistoryFilter.All) switch
    {
        RollHistoryFilter.Mine => entry.Mine,
        RollHistoryFilter.Criticals => entry.Outcome != DieOutcome.Plain,
        _ => true,
    };

    private void Refresh()
    {
        var shown = _all.Where(Passes).ToList();
        Shown.Clear();
        foreach (var entry in shown)
            Shown.Add(entry);
        Notify();
    }
}
