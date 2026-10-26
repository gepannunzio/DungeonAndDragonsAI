using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.Lobby;

/// <summary>A character a participant can take: one of the party members the player controls.</summary>
public sealed record LobbySeat(string Name, string Subtitle);

/// <summary>A seat as the join page lists it.</summary>
public sealed record LobbySeatInfo(string Name, string Subtitle, string? TakenBy);

/// <summary>What the join page needs before anyone has a token.</summary>
public sealed record LobbyInfo(string Title, IReadOnlyList<LobbySeatInfo> Seats, bool NeedsSeat, bool IsOpen);

public sealed record LobbyParticipantInfo(string Id, string Name, string? Seat, bool Connected);

/// <summary>A participant's message waiting for the DM to be free.</summary>
public sealed record LobbyQueued(string Speaker, string Text);

public sealed record LobbyJoinResult(string? Token, string? Error)
{
    public bool Ok => Token is not null;
}

public sealed record LobbyResult(bool Ok, string? Error = null, string? Line = null);

/// <summary>
/// The table a host opens for a campaign: who is sitting at it, which character each one plays, and what they want to tell the DM.
/// It never talks to the DM itself. The chat takes the queued messages with <see cref="TakeBatch"/> when the DM is free and
/// publishes what the participants see with <see cref="Publish"/>. Every member is thread-safe: the web server calls in from
/// its own threads while the chat runs on the UI thread.
/// </summary>
public sealed class LobbyHost
{
    public const int MaxMessageLength = 1000;
    public const int MaxQueuedPerParticipant = 3;
    public const int MaxParticipants = 8;
    public const int MaxNameLength = 24;
    public const int MaxFailedJoinsPerMinute = 10;

    /// <summary>
    /// Six characters from a 32-letter alphabet, about a billion codes: with ten wrong tries a minute allowed, guessing one
    /// through a public link would take far longer than any game lasts.
    /// </summary>
    public const int CodeLength = 6;

    /// <summary>A participant whose page has not asked for news in this long shows as disconnected.</summary>
    public static readonly TimeSpan ConnectedWindow = TimeSpan.FromSeconds(45);

    /// <summary>Letters and digits that cannot be mistaken for each other when read aloud or typed on a phone.</summary>
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private static readonly Regex NamePattern = new(@"^[\p{L}\p{N}][\p{L}\p{N} .'_-]*$", RegexOptions.CultureInvariant);

    // Names that would read as a role in the conversation ("Sistema: ...") and trip the input guard.
    private static readonly string[] ReservedNames = ["system", "sistema", "assistant", "asistente", "admin", "dm", "anfitrion", "host", "claude", "mesa"];

    private readonly object _gate = new();
    private readonly IReadOnlyList<LobbySeat> _seats;
    private readonly LobbySeat? _hostSeat;
    private readonly DiceRoller _roller;
    private readonly Func<DateTimeOffset> _clock;
    private readonly List<Participant> _participants = [];
    private readonly List<(Participant From, string Text)> _queue = [];
    private readonly List<string> _notes = [];
    private readonly List<DateTimeOffset> _failedJoins = [];
    private LobbySnapshot _snapshot;
    private long _revision = 1;
    private TaskCompletionSource _changed = NewSignal();
    private bool _closed;

    /// <param name="seats">The characters the host's player controls.</param>
    /// <param name="hostSeat">The one the host plays at this table; it is never offered to the others.</param>
    public LobbyHost(string title, IReadOnlyList<LobbySeat> seats, string? code = null, DiceRoller? roller = null, Func<DateTimeOffset>? clock = null,
        string? hostSeat = null)
    {
        Title = title;
        _hostSeat = seats.FirstOrDefault(s => string.Equals(s.Name, hostSeat?.Trim(), StringComparison.OrdinalIgnoreCase));
        _seats = seats.Where(s => s != _hostSeat).ToList();
        Code = code ?? NewCode();
        _roller = roller ?? new DiceRoller();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _snapshot = new LobbySnapshot([], new Dictionary<string, LobbySheet>(), false, null);
    }

    public string Title { get; }

    /// <summary>What a participant types to join, such as "K7QM2X".</summary>
    public string Code { get; }

    /// <summary>The character the host plays, or null when they did not pick one.</summary>
    public string? HostSeat => _hostSeat?.Name;

    /// <summary>
    /// Raised, on whichever thread caused it, when someone joins or leaves or a message is queued.
    /// Handlers must hop to their own thread.
    /// </summary>
    public event Action? Changed;

    public bool IsOpen
    {
        get
        {
            lock (_gate)
                return !_closed;
        }
    }

    /// <summary>Whether a participant's message is waiting for the DM. Notes about who joined do not count: they ride along with the next message.</summary>
    public bool HasQueued
    {
        get
        {
            lock (_gate)
                return _queue.Count > 0;
        }
    }

    public IReadOnlyList<LobbyParticipantInfo> Participants
    {
        get
        {
            lock (_gate)
            {
                var now = _clock();
                return _participants.Select(p => new LobbyParticipantInfo(p.Id, p.Name, p.Seat, now - p.LastSeen <= ConnectedWindow)).ToList();
            }
        }
    }

    /// <summary>The characters participants play; the host plays the rest.</summary>
    public IReadOnlyList<string> TakenSeats
    {
        get
        {
            lock (_gate)
                return _participants.Where(p => p.Seat is not null).Select(p => p.Seat!).ToList();
        }
    }

    public LobbyInfo Info()
    {
        lock (_gate)
        {
            var seats = _seats.Select(s => new LobbySeatInfo(s.Name, s.Subtitle, SeatHolder(s.Name)?.Name)).ToList();
            if (_hostSeat is not null)
                seats.Insert(0, new LobbySeatInfo(_hostSeat.Name, _hostSeat.Subtitle, HostTakenBy));
            return new LobbyInfo(Title, seats, _seats.Count > 0, !_closed);
        }
    }

    public LobbyJoinResult Join(string? name, string? code, string? seat)
    {
        Participant joined;
        lock (_gate)
        {
            if (_closed)
                return new(null, "El lobby está cerrado.");
            var now = _clock();
            _failedJoins.RemoveAll(t => now - t > TimeSpan.FromMinutes(1));
            if (_failedJoins.Count >= MaxFailedJoinsPerMinute)
                return new(null, "Demasiados intentos con un código equivocado. Esperá un minuto.");
            if (!string.Equals(code?.Trim(), Code, StringComparison.OrdinalIgnoreCase))
            {
                _failedJoins.Add(now);
                return new(null, "El código no es correcto. Pedíselo al anfitrión.");
            }

            var cleanName = (name ?? "").Trim();
            if (CheckName(cleanName) is { } nameError)
                return new(null, nameError);

            string? seatName = null;
            Participant? previous = null;
            if (_hostSeat is not null && string.Equals(_hostSeat.Name, seat?.Trim(), StringComparison.OrdinalIgnoreCase))
                return new(null, $"A {_hostSeat.Name} lo juega el anfitrión. Elegí otro personaje.");
            if (_seats.Count > 0)
            {
                var chosen = _seats.FirstOrDefault(s => string.Equals(s.Name, seat?.Trim(), StringComparison.OrdinalIgnoreCase));
                if (chosen is null)
                    return new(null, "Elegí qué personaje vas a jugar.");
                seatName = chosen.Name;
                if (SeatHolder(seatName) is { } holder)
                {
                    // Coming back after closing the page: the same name takes the seat back once the old page has gone quiet,
                    // so nobody can take a seat from someone who is still playing just by typing their name.
                    if (!string.Equals(holder.Name, cleanName, StringComparison.OrdinalIgnoreCase))
                        return new(null, $"A {seatName} ya lo juega {holder.Name}.");
                    if (now - holder.LastSeen <= ConnectedWindow)
                        return new(null, $"A {seatName} ya lo juega {holder.Name} desde otra página. Si sos vos, cerrala y probá de nuevo en un minuto.");
                    previous = holder;
                }
            }
            if (previous is null && _participants.FirstOrDefault(p => string.Equals(p.Name, cleanName, StringComparison.OrdinalIgnoreCase)) is { } namesake)
            {
                // Without characters to pick, the name alone gets a closed page its place back.
                if (_seats.Count > 0 || now - namesake.LastSeen <= ConnectedWindow)
                    return new(null, "Ya hay alguien con ese nombre en la mesa.");
                previous = namesake;
            }
            if (previous is null && _participants.Count >= MaxParticipants)
                return new(null, "La mesa está llena.");

            joined = new Participant(previous?.Id ?? NewId(8), previous?.Name ?? cleanName, seatName, NewId(32)) { LastSeen = now };
            if (previous is not null)
            {
                _participants[_participants.IndexOf(previous)] = joined;
                RetargetQueue(previous, joined);
            }
            else
            {
                _participants.Add(joined);
                _notes.Add(seatName is null ? $"{cleanName} se sumó a la mesa." : $"{cleanName} se sumó a la mesa y juega a {seatName}.");
            }
            Bump();
        }
        Changed?.Invoke();
        return new(joined.Token, null);
    }

    /// <summary>The participant leaves; their character goes back to the host and their unsent messages are dropped.</summary>
    public bool Leave(string? token) => Remove(p => p.Token == token, kicked: false);

    /// <summary>The host takes someone off the table.</summary>
    public bool Kick(string participantId) => Remove(p => p.Id == participantId, kicked: true);

    private bool Remove(Func<Participant, bool> match, bool kicked)
    {
        lock (_gate)
        {
            var participant = _participants.FirstOrDefault(match);
            if (participant is null)
                return false;
            _participants.Remove(participant);
            _queue.RemoveAll(q => q.From == participant);
            var verb = kicked ? "salió de la mesa" : "dejó la mesa";
            _notes.Add(participant.Seat is null ? $"{participant.Name} {verb}." : $"{participant.Name} {verb}; a {participant.Seat} lo juega el anfitrión.");
            Bump();
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Queues what a participant tells the DM. It goes out with the next turn.</summary>
    public LobbyResult Say(string? token, string? text)
    {
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, "Tu lugar en la mesa ya no existe. Volvé a entrar.");
            var clean = (text ?? "").Replace("\r\n", "\n").Trim();
            if (clean.Length == 0)
                return new(false, "El mensaje está vacío.");
            if (clean.Length > MaxMessageLength)
                return new(false, $"El mensaje es demasiado largo (máximo {MaxMessageLength} caracteres).");
            if (PlayerInputGuard.Check(clean) is { Allowed: false } verdict)
                return new(false, verdict.Notice);
            if (_queue.Count(q => q.From == participant) >= MaxQueuedPerParticipant)
                return new(false, "Ya tenés mensajes esperando al DM. Esperá a que responda.");
            _queue.Add((participant, clean));
            Bump();
        }
        Changed?.Invoke();
        return new(true);
    }

    /// <summary>Rolls for a participant, so the result comes from the host and not from their browser.</summary>
    public LobbyResult Roll(string? token, string? expression, string? label)
    {
        lock (_gate)
        {
            if (Find(token) is null)
                return new(false, "Tu lugar en la mesa ya no existe. Volvé a entrar.");
        }
        if (!DiceExpression.TryParse(expression, out var parsed))
            return new(false, "No entiendo esa tirada. Probá con algo como 1d20+3.");
        var cleanLabel = label?.Trim() is { Length: > 0 and <= 80 } l && !l.Contains('`') ? l : null;
        return new(true, Line: "🎲 " + _roller.Roll(parsed).Describe(cleanLabel));
    }

    /// <summary>
    /// The message the DM gets this turn: notes about who joined or left, the queued messages, then the host's own text.
    /// Each line says who speaks ("Lira (Ana): ..."), since several people now play. Messages that would push the
    /// message over the input limit wait for the next turn. Null when there is nothing to send.
    /// </summary>
    public string? TakeBatch(string? hostText = null)
    {
        lock (_gate)
        {
            var host = hostText?.Trim();
            var parts = new List<string>();
            if (_notes.Count > 0)
                parts.Add("[Mesa: " + string.Join(" ", _notes) + "]");
            var used = parts.Sum(p => p.Length + 2) + (string.IsNullOrEmpty(host) ? 0 : HostSpeaker().Length + host.Length + 4);
            var taken = 0;
            foreach (var (from, text) in _queue)
            {
                var line = $"{Speaker(from)}: {text}";
                if (taken > 0 && used + line.Length + 2 > PlayerInputGuard.MaxLength)
                    break;
                parts.Add(line);
                used += line.Length + 2;
                taken++;
            }
            if (!string.IsNullOrEmpty(host))
                parts.Add(_participants.Count > 0 || _notes.Count > 0 || taken > 0 ? $"{HostSpeaker()}: {host}" : host);
            if (taken == 0 && string.IsNullOrEmpty(host))
                return null;
            _queue.RemoveRange(0, taken);
            _notes.Clear();
            Bump();
            return string.Join("\n\n", parts);
        }
    }

    /// <summary>Shows the participants the chat as it is now.</summary>
    public void Publish(LobbySnapshot snapshot)
    {
        lock (_gate)
        {
            _snapshot = snapshot;
            Bump();
        }
    }

    /// <summary>What one participant sees. Null when the token is unknown.</summary>
    public LobbyView? View(string? token)
    {
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return null;
            participant.LastSeen = _clock();
            var sheet = participant.Seat is not null && _snapshot.Sheets.TryGetValue(participant.Seat, out var s) ? s : null;
            var players = _participants.Select(p => p.Seat is null ? p.Name : $"{p.Name} ({p.Seat})").ToList();
            var hostSeats = HostSeats();
            players.Insert(0, hostSeats.Count == 0 ? "Anfitrión" : $"Anfitrión ({string.Join(", ", hostSeats)})");
            return new LobbyView(_revision, Title, participant.Name, participant.Seat, sheet, _snapshot.Entries,
                _queue.Select(q => new LobbyQueued(Speaker(q.From), q.Text)).ToList(),
                _snapshot.DmBusy, _snapshot.Status, players, !_closed);
        }
    }

    /// <summary>The character a participant plays, as the host's app has it now. Null without a seat or a known token.</summary>
    public Character? CharacterOf(string? token)
    {
        lock (_gate)
        {
            return Find(token)?.Seat is { } seat && _snapshot.Characters?.TryGetValue(seat, out var character) == true ? character : null;
        }
    }

    /// <summary>Waits until something changes after <paramref name="since"/>, or the timeout passes, then returns the participant's view.</summary>
    public async Task<LobbyView?> WaitAsync(string? token, long since, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        Task signal;
        lock (_gate)
        {
            if (Find(token) is null)
                return null;
            if (_revision != since || _closed)
                return View(token);
            signal = _changed.Task;
        }
        try
        {
            await signal.WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException)
        {
        }
        return View(token);
    }

    /// <summary>Ends the table: pages waiting for news are woken and every later call is refused.</summary>
    public void Close()
    {
        lock (_gate)
        {
            if (_closed)
                return;
            _closed = true;
            Bump();
        }
        Changed?.Invoke();
    }

    /// <summary>Who the host speaks as: the player's characters nobody took ("Bram y Kael"), or "Anfitrión" when all are taken.</summary>
    public string HostSpeaker()
    {
        lock (_gate)
        {
            var mine = HostSeats();
            return mine.Count switch
            {
                0 => "Anfitrión",
                1 => mine[0],
                _ => string.Join(", ", mine.SkipLast(1)) + " y " + mine[^1],
            };
        }
    }

    /// <summary>What the join lists show as the holder of the host's own character.</summary>
    public const string HostTakenBy = "el anfitrión";

    /// <summary>The host's own character first, then the ones nobody took, which the host keeps playing.</summary>
    private List<string> HostSeats() =>
        (_hostSeat is null ? [] : new List<string> { _hostSeat.Name }).Concat(_seats.Where(s => SeatHolder(s.Name) is null).Select(s => s.Name)).ToList();

    private static string Speaker(Participant p) => p.Seat is null ? p.Name : $"{p.Seat} ({p.Name})";

    private Participant? SeatHolder(string seat) =>
        _participants.FirstOrDefault(p => string.Equals(p.Seat, seat, StringComparison.OrdinalIgnoreCase));

    private Participant? Find(string? token) =>
        token is null || _closed ? null : _participants.FirstOrDefault(p => CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(p.Token), Encoding.UTF8.GetBytes(token)));

    private void RetargetQueue(Participant from, Participant to)
    {
        for (var i = 0; i < _queue.Count; i++)
        {
            if (_queue[i].From == from)
                _queue[i] = (to, _queue[i].Text);
        }
    }

    private void Bump()
    {
        _revision++;
        var previous = _changed;
        _changed = NewSignal();
        previous.TrySetResult();
    }

    internal static string? CheckName(string name)
    {
        if (name.Length == 0)
            return "Escribí tu nombre.";
        if (name.Length > MaxNameLength)
            return $"El nombre es demasiado largo (máximo {MaxNameLength} letras).";
        if (!NamePattern.IsMatch(name))
            return "Usá solo letras, números y espacios en el nombre.";
        var folded = Fold(name).ToLowerInvariant();
        if (ReservedNames.Contains(folded))
            return "Elegí otro nombre.";
        return null;
    }

    private static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static string NewCode() =>
        new(Enumerable.Range(0, CodeLength).Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]).ToArray());

    private static string NewId(int bytes) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes / 2)).ToLowerInvariant();

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Participant(string id, string name, string? seat, string token)
    {
        public string Id { get; } = id;

        public string Name { get; } = name;

        public string? Seat { get; } = seat;

        public string Token { get; } = token;

        public DateTimeOffset LastSeen { get; set; }
    }
}
