namespace DndAi.Core.Lobby;

/// <summary>
/// Tells the table when this player writes: on with the first letters, again every <see cref="RenewEvery"/> while they keep
/// typing, and off when the box empties, the message goes, or they stop for <see cref="IdleAfter"/>. Only changes travel, so
/// a player typing costs one small request every few seconds. Sending is best effort: a failure only loses the mark.
/// </summary>
/// <param name="send">Sends "on" or "off" for a channel (null: the table).</param>
public sealed class TypingSignal(Func<bool, string?, Task> send, Func<DateTimeOffset>? clock = null,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>Nothing typed for this long counts as having stopped.</summary>
    public static readonly TimeSpan IdleAfter = TimeSpan.FromSeconds(6);

    /// <summary>How often a mark is renewed while the player keeps typing; well inside <see cref="LobbyHost.TypingWindow"/>.</summary>
    public static readonly TimeSpan RenewEvery = TimeSpan.FromSeconds(8);

    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private CancellationTokenSource? _idle;
    private DateTimeOffset _sentAt;
    private string? _text;

    /// <summary>The table was told this player is writing.</summary>
    public bool IsOn { get; private set; }

    /// <summary>Where the table was told they write.</summary>
    public string? Channel { get; private set; }

    /// <summary>The box changed: <paramref name="text"/> as it is now, written in <paramref name="channel"/>.</summary>
    public void Typed(string? text, string? channel = null)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            Stop();
            return;
        }
        // The same text again (the box was refilled with what it had) is not typing.
        if (IsOn && text == _text && channel == Channel)
            return;
        _text = text;
        var now = _clock();
        if (!IsOn || channel != Channel || now - _sentAt >= RenewEvery)
        {
            IsOn = true;
            Channel = channel;
            _sentAt = now;
            _ = SendAsync(true, channel);
        }
        RestartIdle();
    }

    /// <summary>The message went, the box emptied, or the player left the table: off, if it was on.</summary>
    public void Stop()
    {
        _idle?.Cancel();
        _idle = null;
        _text = null;
        if (!IsOn)
            return;
        IsOn = false;
        _ = SendAsync(false, Channel);
    }

    private void RestartIdle()
    {
        _idle?.Cancel();
        var idle = new CancellationTokenSource();
        _idle = idle;
        _ = WaitIdleAsync(idle);
    }

    private async Task WaitIdleAsync(CancellationTokenSource idle)
    {
        try
        {
            await _delay(IdleAfter, idle.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (_idle == idle)
            Stop();
    }

    private async Task SendAsync(bool on, string? channel)
    {
        try
        {
            await send(on, channel);
        }
        catch (Exception ex) when (ex is LobbyException or OperationCanceledException or ObjectDisposedException or InvalidOperationException
                                       or TimeoutException or System.Net.Http.HttpRequestException or System.Net.WebSockets.WebSocketException)
        {
            // Only the mark is lost; the next letters send it again.
        }
    }
}

/// <summary>The line under the transcript that says who is writing.</summary>
public static class TypingText
{
    /// <summary>«Lira (Ana) está escribiendo…», «Lira (Ana) y Bram están escribiendo…», «Varios están escribiendo…»; null for nobody.</summary>
    public static string? Of(IEnumerable<string> who)
    {
        var names = who.Distinct(StringComparer.Ordinal).ToList();
        return names.Count switch
        {
            0 => null,
            1 => $"{names[0]} está escribiendo…",
            2 => $"{names[0]} y {names[1]} están escribiendo…",
            _ => "Varios están escribiendo…",
        };
    }

    /// <summary>Who writes in one of the viewer's channels (null: the table).</summary>
    public static string? In(IEnumerable<LobbyTyping>? typing, string? channel) =>
        Of((typing ?? []).Where(t => string.Equals(t.Channel, channel, StringComparison.OrdinalIgnoreCase)).Select(t => t.Who));
}
