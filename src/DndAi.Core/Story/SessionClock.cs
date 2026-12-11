namespace DndAi.Core.Story;

/// <summary>
/// Counts a campaign's sessions while its lines are replayed in order: a new one starts after a pause of
/// <see cref="Pause"/> or more between two lines, or with the first line after the players ended one («Terminar sesión»).
/// </summary>
public sealed class SessionClock
{
    /// <summary>A pause this long between two lines is a new sitting.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromHours(3);

    private DateTimeOffset? _last;
    private bool _closed;

    /// <summary>The session the last line belongs to, from 1.</summary>
    public int Number { get; private set; } = 1;

    /// <summary>When the last line was said (now, before any).</summary>
    public DateTimeOffset Last => _last ?? DateTimeOffset.UtcNow;

    /// <summary>A line said at this time; returns its session.</summary>
    public int Tick(DateTimeOffset at)
    {
        if (_last is { } last && (_closed || at - last >= Pause))
        {
            Number++;
            _closed = false;
        }
        _last = at;
        return Number;
    }

    /// <summary>The players ended the session: the next line starts another.</summary>
    public void Close() => _closed = true;
}
