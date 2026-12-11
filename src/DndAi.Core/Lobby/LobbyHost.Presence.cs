namespace DndAi.Core.Lobby;

/// <summary>Someone writing at the table, as one viewer sees it.</summary>
/// <param name="Who">How the table calls them: «Lira (Ana)», the host's character, or <see cref="LobbyHost.DmTyping"/>.</param>
/// <param name="Channel">
/// Where, among the viewer's channels: null for the table; <see cref="LobbyHost.DmChannel"/> for the viewer's private channel
/// with the DM; a character's name for that player's whisper to the viewer or, when the viewer runs the game, for that
/// character's private channel.
/// </param>
public sealed record LobbyTyping(string Who, string? Channel = null);

/// <summary>Someone at the table as the list shows them, and whether their app or page is there right now.</summary>
public sealed record LobbyPerson(string Name, bool Online);

public sealed partial class LobbyHost
{
    /// <summary>The channel a player writes in to the DM alone, at a table a person runs.</summary>
    public const string DmChannel = "dm";

    /// <summary>Who writes when it is whoever runs the game.</summary>
    public const string DmTyping = "El DM";

    /// <summary>
    /// How long a "writing" mark lasts without news. Apps renew it while their player keeps typing
    /// (<see cref="TypingSignal.RenewEvery"/>), so this only clears one whose app closed mid-word.
    /// </summary>
    public static readonly TimeSpan TypingWindow = TimeSpan.FromSeconds(20);

    /// <summary>The host's own mark (participant ids are never empty).</summary>
    private const string HostKey = "";

    private readonly Dictionary<string, TypingMark> _typing = [];

    /// <summary>Someone started or stopped writing: the host's screens show who (<see cref="TypingForHost"/>).</summary>
    public event Action? TypingChanged;

    /// <param name="ByDm">Written by whoever runs the game, at a table a person runs.</param>
    /// <param name="Seat">The writer's own character, when a player writes.</param>
    /// <param name="Channel">
    /// Null for the table; <see cref="DmChannel"/> for a player writing to the DM alone; a character's name for a player's
    /// whisper to it or for the DM writing in its private channel.
    /// </param>
    private sealed record TypingMark(string Who, bool ByDm, string? Seat, string? Channel, DateTimeOffset Until);

    /// <summary>
    /// A participant's app says they started (or stopped) writing, and where (see <see cref="TypingMark.Channel"/>). Only a
    /// change of who or where wakes the others: a renewal just keeps the mark.
    /// </summary>
    public LobbyResult Typing(string? token, bool on, string? channel = null)
    {
        bool changed;
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (!on)
            {
                changed = _typing.Remove(participant.Id);
            }
            else
            {
                if (NotPlaying(participant) is { } waiting)
                    return new(false, waiting);
                var dm = IsDm(participant);
                if (!TypingChannel(dm, participant, channel, out var where))
                    return new(false, "Ahí no podés escribir.");
                changed = Mark(participant.Id, new TypingMark(dm ? DmTyping : Speaker(participant), dm, dm ? null : participant.Seat, where,
                    _clock() + TypingWindow));
            }
            if (changed)
                Bump();
        }
        if (changed)
            TypingChanged?.Invoke();
        return new(true);
    }

    /// <summary>
    /// The host writes: as the DM at a table they run (in a character's private channel with <paramref name="channel"/>), or as
    /// their character at a table Claude runs. While someone else runs the game the host writes from their own player's app,
    /// as any participant, so this does nothing.
    /// </summary>
    public void HostTyping(bool on, string? channel = null)
    {
        bool changed;
        lock (_gate)
        {
            if (_closed)
                return;
            if (!on)
            {
                changed = _typing.Remove(HostKey);
            }
            else
            {
                if (RemoteDmLocked() is not null)
                    return;
                var dm = IsHumanDmLocked;
                string? where = null;
                if (!string.IsNullOrWhiteSpace(channel))
                {
                    if (!dm || _seats.FirstOrDefault(s => SameSeat(s.Name, channel)) is not { } seat)
                        return;
                    where = seat.Name;
                }
                changed = Mark(HostKey, new TypingMark(dm ? DmTyping : HostSpeaker(), dm, dm ? null : _hostSeat?.Name, where, _clock() + TypingWindow));
            }
            if (changed)
                Bump();
        }
        if (changed)
            TypingChanged?.Invoke();
    }

    /// <summary>Who is writing where the host can see it: the table, and at a table they run, each player's channel with them.</summary>
    public IReadOnlyList<LobbyTyping> TypingForHost()
    {
        lock (_gate)
            return TypingSeenBy(HostKey, IsHumanDmLocked && RemoteDmLocked() is null, _hostSeat?.Name) ?? [];
    }

    /// <summary>Drops the marks whose apps went quiet; true when one went, so the screens and the views change.</summary>
    public bool ExpireTyping()
    {
        int dropped;
        lock (_gate)
        {
            var now = _clock();
            var old = _typing.Where(t => t.Value.Until < now).Select(t => t.Key).ToList();
            foreach (var key in old)
                _typing.Remove(key);
            dropped = old.Count;
            if (dropped > 0)
                Bump();
        }
        if (dropped > 0)
            TypingChanged?.Invoke();
        return dropped > 0;
    }

    /// <summary>Who is at the table, in the same order and words as <see cref="LobbyView.Players"/>, and whether each is there now.</summary>
    private List<LobbyPerson> PeopleLocked()
    {
        var now = _clock();
        var people = _participants.Select(p => new LobbyPerson(Listed(p), now - p.LastSeen <= ConnectedWindow)).ToList();
        // While someone else runs the game, the host is one more participant and is listed as such.
        if (RemoteDmLocked() is null)
        {
            var hostSeats = HostSeats();
            people.Insert(0, new LobbyPerson(
                IsHumanDmLocked ? "Anfitrión (DM)" : hostSeats.Count == 0 ? "Anfitrión" : $"Anfitrión ({string.Join(", ", hostSeats)})", true));
        }
        return people;
    }

    /// <summary>Keeps a mark; true when the others should hear of it (someone new, or the same one somewhere else).</summary>
    private bool Mark(string key, TypingMark mark)
    {
        var changed = !_typing.TryGetValue(key, out var old) || old with { Until = mark.Until } != mark;
        _typing[key] = mark;
        return changed;
    }

    /// <summary>Where a participant may write: the table, and at a table a person runs, the DM or a whisper (players) or a character's channel (the DM).</summary>
    private bool TypingChannel(bool dm, Participant participant, string? channel, out string? where)
    {
        where = null;
        if (string.IsNullOrWhiteSpace(channel))
            return true;
        if (!IsHumanDmLocked)
            return false;
        if (dm)
        {
            where = _seats.FirstOrDefault(s => SameSeat(s.Name, channel))?.Name;
            return where is not null;
        }
        if (channel == DmChannel)
        {
            where = DmChannel;
            return participant.Seat is not null;
        }
        where = WhisperTargets(participant).FirstOrDefault(t => SameSeat(t, channel));
        return where is not null;
    }

    /// <summary>The marks one viewer sees (never their own), each in that viewer's channel; null when nobody writes.</summary>
    private List<LobbyTyping>? TypingSeenBy(string viewerKey, bool runsGame, string? seat)
    {
        var now = _clock();
        List<LobbyTyping>? seen = null;
        foreach (var (key, mark) in _typing)
        {
            if (key == viewerKey || mark.Until < now)
                continue;
            var (sees, channel) = mark switch
            {
                { Channel: null } => (true, null),
                { ByDm: true } => (SameSeat(mark.Channel, seat), DmChannel),
                { Channel: DmChannel } => (runsGame, mark.Seat),
                // A whisper: only its character's player sees it coming (the DM reads it once it is said).
                _ => (SameSeat(mark.Channel, seat), mark.Seat),
            };
            if (sees)
                (seen ??= []).Add(new LobbyTyping(mark.Who, channel));
        }
        return seen;
    }
}
