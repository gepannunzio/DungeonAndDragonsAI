namespace DndAi.Core.Dice;

/// <summary>How a die landed, for the way it is drawn: a natural 20 shines, a natural 1 cracks.</summary>
public enum DieOutcome
{
    Plain,
    Critical,
    Fumble,
}

/// <summary>
/// One die as the dice tray and the roll feed draw it: its shape comes from <see cref="Sides"/> (a triangle for a d4, a square
/// for a d6...), <see cref="Value"/> is the face up, and a die that does not count (the lower one with advantage) is drawn faint.
/// </summary>
public sealed record DieFace(int Sides, string Value, bool Kept = true, DieOutcome Outcome = DieOutcome.Plain)
{
    /// <summary>How far the die leans, in degrees: a die still tumbling leans this way and that; a landed one sits straight.</summary>
    public double Lean { get; init; }

    /// <summary>The shape's name, which the views use to pick it: d4, d6, d8, d10, d12, d20, or d20 for any other die.</summary>
    public string Shape => Sides switch
    {
        4 => "d4",
        6 => "d6",
        8 => "d8",
        10 or 100 => "d10",
        12 => "d12",
        _ => "d20",
    };

    /// <summary>A natural 20 or 1, which the views mark.</summary>
    public bool IsCritical => Outcome == DieOutcome.Critical;

    public bool IsFumble => Outcome == DieOutcome.Fumble;

    /// <summary>The faces of a roll that landed: every die rolled, the dropped ones faint, a lone d20's 20 or 1 marked.</summary>
    public static IReadOnlyList<DieFace> Of(DiceRoll roll, int max = 10)
    {
        var sides = roll.Expression.Sides;
        if (roll.Manual)
            return [new DieFace(sides, roll.Kept.Sum().ToString(System.Globalization.CultureInfo.InvariantCulture))];
        var kept = roll.Kept.ToList();
        var faces = new List<DieFace>();
        foreach (var value in roll.Rolls.Take(max))
        {
            var isKept = kept.Remove(value);
            var outcome = sides == 20 && isKept && roll.Kept.Count == 1
                ? value == 20 ? DieOutcome.Critical : value == 1 ? DieOutcome.Fumble : DieOutcome.Plain
                : DieOutcome.Plain;
            faces.Add(new DieFace(sides, value.ToString(System.Globalization.CultureInfo.InvariantCulture), isKept, outcome));
        }
        return faces;
    }

    /// <summary>Random faces for dice still tumbling.</summary>
    public static IReadOnlyList<DieFace> Tumbling(DiceRoller roller, int sides, int count, int max = 10) =>
        Enumerable.Range(0, Math.Clamp(count, 1, max))
            .Select(_ => new DieFace(sides, roller.RollDie(sides).ToString(System.Globalization.CultureInfo.InvariantCulture))
            {
                Lean = roller.RollDie(61) - 31,
            })
            .ToList();
}
