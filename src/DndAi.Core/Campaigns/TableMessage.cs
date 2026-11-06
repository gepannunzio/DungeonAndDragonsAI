using DndAi.Core.Characters;

namespace DndAi.Core.Campaigns;

public enum TableMessageKind
{
    /// <summary>Someone wrote it.</summary>
    Say,

    /// <summary>A roll made with the table's dice.</summary>
    Roll,

    /// <summary>What the app tells the table: who joined, what the DM asked to roll.</summary>
    Note,

    /// <summary>A change to a sheet (<see cref="TableMessage.Sheet"/>), made by the DM or by the character's player. Replayed to rebuild the sheets.</summary>
    Sheet,

    /// <summary>A player asks to move their token to the square in <see cref="TableMessage.Text"/>. Applied to the board, never kept.</summary>
    Move,

    /// <summary>The DM approved a level up: <see cref="TableMessage.NewSheet"/> replaces the sheet. Replayed.</summary>
    LevelUp,

    /// <summary>A player asks the DM to go up a level. Shown to the DM to approve, never kept.</summary>
    LevelUpRequest,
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

    /// <summary>A whisper between two players: the one who wrote it and the one it is for (characters). The DM sees it too.</summary>
    public string? WhisperFrom { get; init; }

    public string? WhisperTo { get; init; }

    public bool IsWhisper => WhisperTo is not null;

    /// <summary>The picture that goes with this line: a file name in the campaign's image folder ("1a2b3c.png").</summary>
    public string? Image { get; init; }

    /// <summary>The change of a <see cref="TableMessageKind.Sheet"/> line.</summary>
    public SheetChange? Sheet { get; init; }

    /// <summary>The sheet after a <see cref="TableMessageKind.LevelUp"/>.</summary>
    public Character? NewSheet { get; init; }

    /// <summary>What the player picked for a <see cref="TableMessageKind.LevelUpRequest"/>, and what the DM approved for a <see cref="TableMessageKind.LevelUp"/>.</summary>
    public LevelUpChoice? LevelUpChoice { get; init; }

    /// <summary>Something the DM handed out with this note (the session's summary, a letter), filed in the sheets' story tab.</summary>
    public Handout? Handout { get; init; }

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// What only the DM reads in place of <see cref="Text"/>: a creature's roll the players saw shows them the total, and the DM
    /// the dice and the bonuses. Null for every other line.
    /// </summary>
    public string? DmDetail { get; init; }

    /// <summary>The app wrote it (a note, a sheet's change, a level up), not a person.</summary>
    public bool IsNote => Kind is TableMessageKind.Note or TableMessageKind.Sheet or TableMessageKind.LevelUp;

    /// <summary>Whether a player whose character is <paramref name="seat"/> sees this line.</summary>
    public bool IsSeenBy(string? seat) =>
        !DmOnly && (IsWhisper
            ? seat is not null && (string.Equals(WhisperFrom, seat, StringComparison.OrdinalIgnoreCase) || string.Equals(WhisperTo, seat, StringComparison.OrdinalIgnoreCase))
            : Channel is null || (seat is not null && string.Equals(Channel, seat, StringComparison.OrdinalIgnoreCase)));
}
