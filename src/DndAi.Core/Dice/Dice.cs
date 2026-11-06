using System.Globalization;
using System.Text.RegularExpressions;

namespace DndAi.Core.Dice;

/// <summary>How a d20 roll is made: once, or twice keeping the higher or lower result.</summary>
public enum RollMode
{
    Normal,
    Advantage,
    Disadvantage,
}

/// <summary>A dice expression such as "d20+5", "2d6-1" or "4d6kh3" (roll 4, keep the highest 3).</summary>
public sealed partial record DiceExpression(int Count, int Sides, int Modifier = 0, int? KeepHighest = null)
{
    public static readonly IReadOnlyList<int> StandardDice = [4, 6, 8, 10, 12, 20, 100];

    [GeneratedRegex(@"^\s*(\d*)\s*d\s*(\d+)\s*(?:kh\s*(\d+))?\s*(?:([+-])\s*(\d+))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Pattern();

    public static bool TryParse(string? text, out DiceExpression expression)
    {
        expression = new DiceExpression(1, 20);
        if (text is null)
            return false;
        var match = Pattern().Match(text);
        if (!match.Success)
            return false;

        var count = match.Groups[1].Value.Length == 0 ? 1 : int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var sides = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        int? keep = match.Groups[3].Success ? int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) : null;
        var modifier = match.Groups[5].Success ? int.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture) : 0;
        if (match.Groups[4].Value == "-")
            modifier = -modifier;

        if (count is < 1 or > 100 || sides is < 2 or > 1000 || keep is < 1 || keep > count || Math.Abs(modifier) > 1000)
            return false;
        expression = new DiceExpression(count, sides, modifier, keep);
        return true;
    }

    public static DiceExpression Parse(string text) =>
        TryParse(text, out var expression) ? expression : throw new FormatException($"Not a dice expression: {text}");

    public int Minimum => (KeepHighest ?? Count) + Modifier;

    public int Maximum => (KeepHighest ?? Count) * Sides + Modifier;

    public override string ToString()
    {
        var dice = $"{(Count == 1 ? "" : Count.ToString(CultureInfo.InvariantCulture))}d{Sides}";
        if (KeepHighest is { } keep)
            dice += $"kh{keep}";
        return Modifier switch
        {
            > 0 => $"{dice}+{Modifier}",
            < 0 => $"{dice}{Modifier}",
            _ => dice,
        };
    }
}

/// <summary>The outcome of one roll. <see cref="Rolls"/> holds every die; <see cref="Kept"/> the ones that count.</summary>
public sealed record DiceRoll(DiceExpression Expression, IReadOnlyList<int> Rolls, IReadOnlyList<int> Kept, RollMode Mode = RollMode.Normal, bool Manual = false)
{
    public int Total => Kept.Sum() + Expression.Modifier;

    /// <summary>A natural 20 or 1 on a single d20.</summary>
    public bool IsCriticalHit => Expression is { Sides: 20, Count: 1 } && Kept is [20];

    public bool IsCriticalMiss => Expression is { Sides: 20, Count: 1 } && Kept is [1];

    /// <summary>The line sent to the DM, for example "Sigilo: d20+3 = 15 (12+3)".</summary>
    /// <summary>
    /// The roll as players see a creature's: what was rolled and the total, without the expression or its bonuses
    /// ("Garra: 17 con ventaja (¡20 natural!)").
    /// </summary>
    public string DescribeTotal(string? label = null)
    {
        var mode = Mode switch
        {
            RollMode.Advantage => " con ventaja",
            RollMode.Disadvantage => " con desventaja",
            _ => "",
        };
        var critical = IsCriticalHit ? " (¡20 natural!)" : IsCriticalMiss ? " (1 natural)" : "";
        return $"{(label is null ? "" : label + ": ")}{Total}{mode}{critical}";
    }

    public string Describe(string? label = null)
    {
        var mode = Mode switch
        {
            RollMode.Advantage => " con ventaja",
            RollMode.Disadvantage => " con desventaja",
            _ => "",
        };
        var head = $"{(label is null ? "" : label + ": ")}{Expression}{mode} = {Total}";
        if (Manual)
            return head + " (dado físico)";

        var dice = Rolls.Count == Kept.Count
            ? string.Join("+", Rolls)
            : $"[{string.Join(", ", Rolls)}] → {string.Join("+", Kept)}";
        var detail = Expression.Modifier switch
        {
            > 0 => $"{dice}+{Expression.Modifier}",
            < 0 => $"{dice}{Expression.Modifier}",
            _ => dice,
        };
        var critical = IsCriticalHit ? ", ¡20 natural!" : IsCriticalMiss ? ", 1 natural" : "";
        return detail == Total.ToString(CultureInfo.InvariantCulture) && critical.Length == 0
            ? head
            : $"{head} ({detail}{critical})";
    }
}

public sealed class DiceRoller
{
    private readonly Func<int, int> _roll;

    /// <param name="roll">Returns a value from 1 to the given number of sides. Defaults to a shared random generator.</param>
    public DiceRoller(Func<int, int>? roll = null)
    {
        _roll = roll ?? (sides => Random.Shared.Next(1, sides + 1));
    }

    public int RollDie(int sides) => _roll(sides);

    public DiceRoll Roll(DiceExpression expression, RollMode mode = RollMode.Normal)
    {
        // Advantage and disadvantage only apply to a single d20.
        if (mode != RollMode.Normal && expression is { Count: 1, Sides: 20, KeepHighest: null })
        {
            var a = _roll(20);
            var b = _roll(20);
            var kept = mode == RollMode.Advantage ? Math.Max(a, b) : Math.Min(a, b);
            return new DiceRoll(expression, [a, b], [kept], mode);
        }

        var rolls = Enumerable.Range(0, expression.Count).Select(_ => _roll(expression.Sides)).ToList();
        var keptDice = expression.KeepHighest is { } keep
            ? rolls.OrderByDescending(r => r).Take(keep).ToList()
            : rolls;
        return new DiceRoll(expression, rolls, keptDice);
    }

    /// <summary>A result the player rolled with real dice and typed in.</summary>
    public static DiceRoll Manual(DiceExpression expression, int total, RollMode mode = RollMode.Normal) =>
        new(expression, [], [total - expression.Modifier], mode, Manual: true);
}
