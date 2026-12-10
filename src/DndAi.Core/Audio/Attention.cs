namespace DndAi.Core.Audio;

/// <summary>Why the table wants the player back.</summary>
public enum AttentionReason
{
    /// <summary>The DM (Claude) answered.</summary>
    DmReplied,

    /// <summary>Someone wrote at the table, or whispered to this player.</summary>
    Message,

    /// <summary>The DM asked this player for a roll.</summary>
    RollRequested,

    /// <summary>It is this player's turn on the board.</summary>
    YourTurn,

    /// <summary>A player sent the DM something to approve (a sheet change, a level up).</summary>
    PlayerRequest,
}

/// <summary>
/// Something at the table needs the player. The app blinks in the taskbar and chimes, but only while its window is behind
/// others and only if the player wants it (<see cref="Settings.AppSettings.AttentionAlerts"/>), so nothing happens while they look.
/// </summary>
public static class Attention
{
    public static event Action<AttentionReason>? Requested;

    public static void Request(AttentionReason reason) => Requested?.Invoke(reason);
}
