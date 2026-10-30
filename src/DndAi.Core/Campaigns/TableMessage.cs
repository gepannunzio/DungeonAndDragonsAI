namespace DndAi.Core.Campaigns;

public enum TableMessageKind
{
    /// <summary>Someone wrote it.</summary>
    Say,

    /// <summary>A roll made with the table's dice.</summary>
    Roll,

    /// <summary>What the app tells the table: who joined, what the DM asked to roll.</summary>
    Note,
}

/// <summary>
/// One line at a table a person runs. <see cref="Channel"/> is null for the whole party, or the name of the character whose
/// private channel with the DM it is in. <see cref="DmOnly"/> lines (the DM's hidden rolls) are never shown to the players.
/// </summary>
public sealed record TableMessage
{
    /// <summary>Who said it, as shown: "DM", or "Lira (Ana)" for a player. Empty for the app's notes.</summary>
    public required string Speaker { get; init; }

    public required string Text { get; init; }

    public TableMessageKind Kind { get; init; } = TableMessageKind.Say;

    public bool FromDm { get; init; }

    public string? Channel { get; init; }

    public bool DmOnly { get; init; }

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Whether a player whose character is <paramref name="seat"/> sees this line.</summary>
    public bool IsSeenBy(string? seat) =>
        !DmOnly && (Channel is null || (seat is not null && string.Equals(Channel, seat, StringComparison.OrdinalIgnoreCase)));
}
