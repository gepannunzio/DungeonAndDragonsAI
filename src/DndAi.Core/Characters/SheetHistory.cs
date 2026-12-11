using System.Globalization;

namespace DndAi.Core.Characters;

/// <summary>One change of a sheet in play: what changed, why, and when.</summary>
/// <param name="Change">"PV 12 → 8 (−4) · + Cuerda" (<see cref="SheetChange.Describe"/>).</param>
/// <param name="Why">"Mordida del lobo", "Subida de nivel", "Pedido de Ana: vendió la gema"; empty when nobody said.</param>
/// <param name="Session">The campaign's session it happened in, from 1 (<see cref="Story.SessionClock"/>).</param>
public sealed record SheetHistoryEntry(string Change, string Why, int Session, DateTimeOffset When)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasWhy => Why.Length > 0;
}

/// <summary>A session's changes on the sheet, newest first: "Sesión 3 · 12 de diciembre".</summary>
public sealed record SheetHistoryGroup(string Title, IReadOnlyList<SheetHistoryEntry> Entries);

/// <summary>A sheet's history: the changes the game made to it, newest first.</summary>
public static class SheetHistory
{
    /// <summary>The most a sheet keeps (a long campaign's oldest changes go).</summary>
    public const int MaxEntries = 300;

    /// <summary>The most that travel to a joined player with their sheet.</summary>
    public const int MaxShared = 60;

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>The entries by session, newest first, each titled with its session and the day it was played.</summary>
    public static IReadOnlyList<SheetHistoryGroup> Groups(IEnumerable<SheetHistoryEntry> newestFirst) => newestFirst
        .GroupBy(e => e.Session)
        .Select(g => new SheetHistoryGroup($"Sesión {g.Key} · {Day(g.Last().When)}", g.ToList()))
        .ToList();

    /// <summary>"12 de diciembre", on this PC's clock.</summary>
    public static string Day(DateTimeOffset when) => when.ToLocalTime().ToString("d 'de' MMMM", Spanish);
}
