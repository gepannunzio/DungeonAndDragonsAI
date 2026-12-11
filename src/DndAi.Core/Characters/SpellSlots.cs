using DndAi.Core.Campaigns;

namespace DndAi.Core.Characters;

/// <summary>A spell level's slots on a sheet: how many the character has and how many are spent since the last rest.</summary>
/// <param name="Pact">A warlock's pact slots, which come back on a short rest.</param>
public sealed record SpellSlotLevel(int Level, int Total, int Used, bool Pact)
{
    public int Left => Total - Used;
}

/// <summary>
/// The spell slots a sheet shows: the class table's slots for the character's level, and the ones spent, which only the DM
/// changes (the sheet block's <c>spell_slots_used</c>, or a human DM's edit) and a long rest gives back.
/// </summary>
public static class SpellSlots
{
    /// <summary>The highest spell level there is.</summary>
    public const int MaxLevel = 9;

    /// <summary>The key a sheet block may use for a warlock's pact slots instead of their level.</summary>
    public const int PactKey = 0;

    /// <summary>The character's slots by spell level, lowest first; none for a class without spells at that level.</summary>
    public static IReadOnlyList<SpellSlotLevel> Of(Character c)
    {
        if (c.Class == "warlock")
        {
            var (count, level) = ClassProgression.PactSlots(c.Level);
            return [new SpellSlotLevel(level, count, Math.Clamp(UsedAt(c, level), 0, count), Pact: true)];
        }
        return ClassProgression.SpellSlots(c.Class, c.Level, EditionOf(c))
            .Select((total, i) => new SpellSlotLevel(i + 1, total, Math.Clamp(UsedAt(c, i + 1), 0, total), Pact: false))
            .ToList();
    }

    /// <summary>
    /// The edition the slots follow. The tables only differ for a 1st-level paladin or ranger, who casts with the 2024 rules
    /// and not with the 2014 ones, so a sheet that has spells at that level is a 2024 one.
    /// </summary>
    private static RulesEdition EditionOf(Character c) =>
        c.Class is "paladin" or "ranger" && c.Level == 1 && c.Spells.Count > 0 ? RulesEdition.Revised2024 : RulesEdition.Classic2014;

    private static int UsedAt(Character c, int level) => level >= 1 && level <= c.SpellSlotsUsed.Count ? c.SpellSlotsUsed[level - 1] : 0;

    /// <summary>
    /// The spent slots after a change that sets some levels (the rest keep theirs): each is kept between none and the
    /// level's slots, and levels without slots spend none. <see cref="PactKey"/> means the warlock's pact slots.
    /// </summary>
    public static IReadOnlyList<int> WithUsed(Character c, IReadOnlyDictionary<int, int> used)
    {
        var slots = Of(c);
        var list = new int[MaxLevel];
        foreach (var slot in slots)
            list[slot.Level - 1] = slot.Used;
        foreach (var (key, value) in used)
        {
            var level = key == PactKey && slots is [{ Pact: true } pact] ? pact.Level : key;
            if (slots.FirstOrDefault(s => s.Level == level) is { } slot)
                list[level - 1] = Math.Clamp(value, 0, slot.Total);
        }
        return Trimmed(list);
    }

    /// <summary>Every slot back: what a long rest does (and a short rest, for a warlock's pact slots).</summary>
    public static IReadOnlyDictionary<int, int>? Rested(Character c) =>
        Of(c) is { Count: > 0 } slots ? slots.ToDictionary(s => s.Level, _ => 0) : null;

    private static IReadOnlyList<int> Trimmed(int[] list)
    {
        var count = list.Length;
        while (count > 0 && list[count - 1] == 0)
            count--;
        return list.Take(count).ToList();
    }

    /// <summary>"1.º", the spell level as the sheet writes it.</summary>
    public static string LevelName(int level) => $"{level}.º";

    /// <summary>For the DM's app note: "1st 2/4, 2nd 0/2" or "pact slots (3rd level) 1/2"; null without slots.</summary>
    public static string? DmText(Character c)
    {
        var slots = Of(c);
        if (slots.Count == 0)
            return null;
        if (slots is [{ Pact: true } pact])
            return $"pact slots ({Ordinal(pact.Level)} level) {pact.Used}/{pact.Total} used";
        return string.Join(", ", slots.Select(s => $"{Ordinal(s.Level)} {s.Used}/{s.Total}")) + " used";
    }

    private static string Ordinal(int n) => n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => $"{n}th" };

    /// <summary>The spent slots as the table's log says them: "espacios de 1.º usados 1 → 2".</summary>
    internal static IEnumerable<string> Describe(Character before, Character after)
    {
        var had = Of(before);
        foreach (var slot in Of(after))
        {
            var was = had.FirstOrDefault(s => s.Level == slot.Level)?.Used ?? 0;
            if (was != slot.Used)
                yield return $"espacios {(slot.Pact ? "de pacto" : "de " + LevelName(slot.Level))} usados {was} → {slot.Used}";
        }
    }
}
