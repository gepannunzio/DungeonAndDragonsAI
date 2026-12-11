using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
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

public sealed record LobbyResult(bool Ok, string? Error = null, string? Line = null, LobbyDiceRoll? Roll = null);

/// <summary>
/// Where a table is. A campaign's table is always <see cref="Playing"/>. An online room opened before the campaign waits for
/// the host to pick one, then has everyone make a character for a new campaign, then plays.
/// </summary>
public enum LobbyStage
{
    Waiting,
    Creating,
    Playing,
}

/// <summary>A character a participant made in their app and sent to the host.</summary>
public sealed record LobbySubmission(string ParticipantId, string Player, Character Character);

/// <summary>A character Claude made on the host's PC for a participant, or why it could not.</summary>
public sealed record LobbyGenerated(Character? Character, string? Error);

/// <summary>Claude's equipment and spells for a participant's character, or why there are none.</summary>
public sealed record LobbyGear(GearSuggestion? Gear, string? Error);

/// <summary>Claude's answer to a player's question at a table a person runs, or why not.</summary>
public sealed record LobbyAnswer(string? Answer, string? Error);

/// <summary>A piece of a picture arrived (<see cref="Key"/> once the whole picture is kept), or why not.</summary>
public sealed record LobbyUpload(bool Ok, string? Key, string? Error);

/// <summary>
/// A roll made at the table, shown to everyone as it happens. <see cref="Roller"/> is who rolled ("Lira (Ana)", or the host's
/// character), set by the host and never by the one rolling. <see cref="Dice"/> are the faces as they fell; empty for a total
/// rolled with real dice and typed in.
/// </summary>
public sealed record LobbyDiceRoll(long Id, string Roller, string? Label, string Expression, IReadOnlyList<int> Dice, int Total, string Line,
    bool Critical = false, bool Fumble = false, bool Manual = false, IReadOnlyList<int>? Kept = null, RollMode Mode = RollMode.Normal,
    bool Private = false)
{
    public static LobbyDiceRoll From(long id, string roller, DiceRoll roll, string? label, bool isPrivate = false) =>
        new(id, roller, label, roll.Expression.ToString(), roll.Rolls, roll.Total, "🎲 " + roll.Describe(label),
            roll.IsCriticalHit, roll.IsCriticalMiss, roll.Manual, roll.Kept, roll.Mode, isPrivate);

    /// <summary>The roll as the dice tray shows it, for the player who made it.</summary>
    public DiceRoll ToDiceRoll() =>
        new(DiceExpression.TryParse(Expression, out var e) ? e : new DiceExpression(1, 20), Dice, Kept ?? Dice, Mode, Manual);
}

/// <summary>What a person running the game can ask a player to roll from their sheet.</summary>
public enum RollAskKind
{
    Check,
    Save,
    Skill,
    Initiative,
}

/// <summary>
/// A roll the DM (a person) asked one player for. <see cref="Name"/> is the ability or skill as the sheet shows it ("Sabiduría",
/// "Percepción"); the player's app finds the roll on their own sheet. <see cref="Private"/> rolls only the DM sees.
/// </summary>
public sealed record LobbyRollRequest(long Id, string Seat, RollAskKind Kind, string Name, bool Private)
{
    public string Text => new RollAsk(Kind, Name).Text;
}

/// <summary>A roll the DM can ask for: the same for every character, each player rolls it with their own sheet's numbers.</summary>
public sealed record RollAsk(RollAskKind Kind, string Name)
{
    /// <summary>"Salvación de Destreza", "Percepción", "Iniciativa".</summary>
    public string Text => Kind switch
    {
        RollAskKind.Check => $"Prueba de {Name}",
        RollAskKind.Save => $"Salvación de {Name}",
        RollAskKind.Initiative => "Iniciativa",
        _ => Name,
    };

    /// <summary>Every roll the DM can ask for: skills first, the ones asked most, then saves, checks and initiative.</summary>
    public static readonly IReadOnlyList<RollAsk> All =
        Srd5e.Skills.Select(s => new RollAsk(RollAskKind.Skill, s.Name))
            .Concat(Srd5e.AbilityNames.Select(a => new RollAsk(RollAskKind.Save, a.Name)))
            .Concat(Srd5e.AbilityNames.Select(a => new RollAsk(RollAskKind.Check, a.Name)))
            .Append(new RollAsk(RollAskKind.Initiative, "Iniciativa"))
            .ToList();

    public override string ToString() => Text;
}

/// <summary>
/// The table a host opens for a campaign: who is sitting at it, which character each one plays, and what they want to tell the DM.
/// It never talks to the DM itself. The chat takes the queued messages with <see cref="TakeBatch"/> when the DM is free and
/// publishes what the participants see with <see cref="Publish"/>. Every member is thread-safe: the web server calls in from
/// its own threads while the chat runs on the UI thread.
/// </summary>
public sealed partial class LobbyHost
{
    public const int MaxMessageLength = 1000;
    public const int MaxQueuedPerParticipant = 3;
    public const int MaxParticipants = 8;
    public const int MaxNameLength = 24;
    public const int MaxFailedJoinsPerMinute = 10;

    /// <summary>Rolls a participant can make before they reach the DM; enough for an attack and its damage, twice.</summary>
    public const int MaxPendingRolls = 6;

    /// <summary>How many of the latest rolls every view carries.</summary>
    public const int RecentRolls = 12;

    /// <summary>Rolls come from the table's dice; a typed one could be made up.</summary>
    public const string TypedRollError = "Las tiradas se hacen con los dados de la mesa, así todos las ven. Tocá el dado o la tirada de tu hoja.";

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

    /// <summary>What an online room is called before the host picks a campaign.</summary>
    public const string RoomTitle = "Sala de juego";

    /// <summary>Characters Claude can make for one participant at a room, so nobody spends the host's plan by accident.</summary>
    public const int MaxGenerationsPerParticipant = 6;

    private readonly object _gate = new();
    private List<LobbySeat> _seats;
    private LobbySeat? _hostSeat;
    private LobbyStage _stage = LobbyStage.Playing;
    private CampaignSettings? _settings;
    private object? _owner;
    private IReadOnlyList<string> _partyNames = [];
    private readonly DiceRoller _roller;
    private readonly Func<DateTimeOffset> _clock;
    private readonly List<Participant> _participants = [];
    private readonly List<(Participant From, string Text)> _queue = [];
    private readonly List<string> _notes = [];
    private readonly List<(Participant From, string Line)> _pendingRolls = [];
    private readonly List<LobbyDiceRoll> _rolls = [];
    private readonly Dictionary<long, string> _rollOwners = [];
    private readonly List<TableMessage> _events = [];
    private readonly List<LobbyRollRequest> _requests = [];
    private long _lastRequestId;
    private long _lastRollId;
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
        _title = title;
        _hostSeat = seats.FirstOrDefault(s => string.Equals(s.Name, hostSeat?.Trim(), StringComparison.OrdinalIgnoreCase));
        _seats = seats.Where(s => s != _hostSeat).ToList();
        Code = code ?? NewCode();
        _roller = roller ?? new DiceRoller();
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _snapshot = new LobbySnapshot([], new Dictionary<string, LobbySheet>(), false, null);
    }

    /// <summary>
    /// An online room the host opens before picking a campaign: friends join with just their name, make their characters
    /// for a new campaign or pick one of a saved campaign's, and the table follows whatever campaign the host opens.
    /// </summary>
    public static LobbyHost Room(string? code = null, DiceRoller? roller = null, Func<DateTimeOffset>? clock = null) =>
        new(RoomTitle, [], code, roller, clock) { IsRoom = true, _stage = LobbyStage.Waiting };

    private string _title;

    public string Title
    {
        get
        {
            lock (_gate)
                return _title;
        }
    }

    /// <summary>Opened as a room before the campaign, so it outlives the campaign the host has open.</summary>
    public bool IsRoom { get; private init; }

    public LobbyStage Stage
    {
        get
        {
            lock (_gate)
                return _stage;
        }
    }

    /// <summary>Makes a character with Claude on the host's PC, for participants who ask; none leaves them making it by hand.</summary>
    public Func<CharacterRequest, CancellationToken, Task<Character>>? Generator { get; set; }

    /// <summary>Suggests equipment and spells on the host's PC for a participant's character; set together with <see cref="Generator"/>.</summary>
    public Func<GearRequest, CancellationToken, Task<GearSuggestion>>? GearSuggester { get; set; }
    /// <summary>What a participant types to join, such as "K7QM2X".</summary>
    public string Code { get; }

    /// <summary>The character the host plays, or null when they did not pick one.</summary>
    public string? HostSeat
    {
        get
        {
            lock (_gate)
                return _hostSeat?.Name;
        }
    }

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

    /// <summary>The characters participants play. The host plays only their own; the DM runs the rest until someone takes them.</summary>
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
            // In a room the characters are picked inside the table, once the host opens a campaign.
            var seats = IsRoom ? [] : _seats.Select(s => new LobbySeatInfo(s.Name, s.Subtitle, SeatHolder(s.Name)?.Name)).ToList();
            if (_hostSeat is not null && !IsRoom)
                seats.Insert(0, new LobbySeatInfo(_hostSeat.Name, _hostSeat.Subtitle, HostTakenBy));
            return new LobbyInfo(_title, seats, NeedsSeat(), !_closed);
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
            if (IsRoom)
                seat = null;
            if (_hostSeat is not null && string.Equals(_hostSeat.Name, seat?.Trim(), StringComparison.OrdinalIgnoreCase))
                return new(null, $"A {_hostSeat.Name} lo juega el anfitrión. Elegí otro personaje.");
            if (NeedsSeat() || (_seats.Count > 0 && !string.IsNullOrWhiteSpace(seat)))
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
                // Without characters to pick at the door, the name alone gets a closed page its place back.
                if ((_seats.Count > 0 && !IsRoom) || now - namesake.LastSeen <= ConnectedWindow)
                    return new(null, "Ya hay alguien con ese nombre en la mesa.");
                previous = namesake;
            }
            if (previous is null && _participants.Count >= MaxParticipants)
                return new(null, "La mesa está llena.");

            joined = new Participant(previous?.Id ?? NewId(8), previous?.Name ?? cleanName, seatName ?? previous?.Seat, NewId(32))
            {
                LastSeen = now,
                Submitted = previous?.Submitted,
                Generations = previous?.Generations ?? 0,
            };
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
            if (participant.Id == _dmId)
            {
                _dmId = null;
                _dmView = null;
                _notes.Add($"{participant.Name} ya no dirige: vuelve a dirigir el anfitrión.");
            }
            _queue.RemoveAll(q => q.From == participant);
            _pendingRolls.RemoveAll(r => r.From == participant);
            _typing.Remove(participant.Id);
            var verb = kicked ? "salió de la mesa" : "dejó la mesa";
            _notes.Add(participant.Seat is null ? $"{participant.Name} {verb}." : $"{participant.Name} {verb}; {participant.Seat} queda libre y lo lleva el DM.");
            Bump();
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Queues what a participant tells the DM. It goes out with the next turn. At a table a person runs it goes to the table
    /// at once: to everyone, or only to the DM when <paramref name="toDm"/>.
    /// </summary>
    /// <param name="whisperTo">At a table a person runs, another player's character to whisper to; the DM reads it too.</param>
    /// <param name="image">At a table a person runs, a picture this participant brought (<see cref="Upload"/>) to go with the line.</param>
    public LobbyResult Say(string? token, string? text, bool toDm = false, string? whisperTo = null, string? image = null)
    {
        bool wasTyping;
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (NotPlaying(participant) is { } waiting)
                return new(false, waiting);
            if (IsHumanDmLocked)
            {
                if (SayToTable(participant, text, toDm, whisperTo, image) is { Ok: false } refused)
                    return refused;
            }
            else if (image is not null)
            {
                return new(false, "Las imágenes en el chat se comparten en mesas con un DM humano.");
            }
            else if (QueueForDm(participant, text) is { Ok: false } refusedForDm)
            {
                return refusedForDm;
            }
            // The line went: they are not writing any more.
            wasTyping = _typing.Remove(participant.Id);
            if (wasTyping)
                Bump();
        }
        Changed?.Invoke();
        if (wasTyping)
            TypingChanged?.Invoke();
        return new(true);
    }

    private LobbyResult QueueForDm(Participant participant, string? text)
    {
        var clean = (text ?? "").Replace("\r\n", "\n").Trim();
        var rolls = _pendingRolls.Where(r => r.From == participant).Select(r => r.Line).ToList();
        if (clean.Length == 0 && rolls.Count == 0)
            return new(false, "El mensaje está vacío.");
        if (clean.Contains("🎲", StringComparison.Ordinal))
            return new(false, TypedRollError);
        if (clean.Length > MaxMessageLength)
            return new(false, $"El mensaje es demasiado largo (máximo {MaxMessageLength} caracteres).");
        if (clean.Length > 0 && PlayerInputGuard.Check(clean) is { Allowed: false } verdict)
            return new(false, verdict.Notice);
        if (_queue.Count(q => q.From == participant) >= MaxQueuedPerParticipant)
            return new(false, "Ya tenés mensajes esperando al DM. Esperá a que responda.");
        // The rolls made since the last message go with it, as the host rolled them.
        _queue.Add((participant, string.Join("\n", (clean.Length > 0 ? new[] { clean } : []).Concat(rolls))));
        _pendingRolls.RemoveAll(r => r.From == participant);
        Bump();
        return new(true);
    }

    /// <summary>
    /// Rolls for a participant, so the result comes from the host and not from their device. Everyone sees it at once, and
    /// it waits to go to the DM with the participant's next message, so nobody can change it. At a table a person runs it
    /// goes to the table at once; <paramref name="toDm"/> (or a private <paramref name="request"/>) shows it only to the DM.
    /// </summary>
    public LobbyResult Roll(string? token, string? expression, string? label, RollMode mode = RollMode.Normal, bool toDm = false,
        long? request = null)
    {
        if (!DiceExpression.TryParse(expression, out var parsed))
            return new(false, "No entiendo esa tirada. Probá con algo como 1d20+3.");
        var cleanLabel = CleanLabel(label);
        LobbyDiceRoll made;
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (NotPlaying(participant) is { } waiting)
                return new(false, waiting);
            if (IsHumanDmLocked)
            {
                if (request is { } id && _requests.FirstOrDefault(r => r.Id == id && SameSeat(r.Seat, participant.Seat)) is { } asked)
                {
                    toDm |= asked.Private;
                    _requests.Remove(asked);
                }
                made = AddRoll(Speaker(participant), _roller.Roll(parsed, mode), cleanLabel, toDm ? participant.Id : null);
                _events.Add(new TableMessage
                {
                    Speaker = Speaker(participant), Text = made.Line, Kind = TableMessageKind.Roll, Channel = toDm ? participant.Seat : null,
                });
                Bump();
            }
            else
            {
                if (_pendingRolls.Count(r => r.From == participant) >= MaxPendingRolls)
                    return new(false, "Ya tenés varias tiradas esperando. Mandale tu mensaje al DM con ellas.");
                made = AddRoll(Speaker(participant), _roller.Roll(parsed, mode), cleanLabel);
                _pendingRolls.Add((participant, made.Line));
                Bump();
            }
        }
        Changed?.Invoke();
        return new(true, Line: made.Line, Roll: made);
    }

    /// <summary>Shows everyone a roll the host made in their own app. It reaches the DM in the host's message, as before.</summary>
    /// <param name="hideDetail">A creature's roll: the players see the dice and the total, never its bonuses.</param>
    /// <param name="toSeat">A roll in a character's private channel: only that character's player (and the DM) sees it fly.</param>
    public LobbyDiceRoll? RecordHostRoll(DiceRoll roll, string? label, bool hideDetail = false, string? toSeat = null)
    {
        LobbyDiceRoll made;
        lock (_gate)
        {
            string? privateTo = null;
            if (toSeat is not null)
            {
                if (_participants.FirstOrDefault(p => SameSeat(p.Seat, toSeat)) is not { } player)
                    return null;
                privateTo = player.Id;
            }
            made = AddRoll(HostRoller(), roll, CleanLabel(label), privateTo, hideDetail);
            Bump();
        }
        Changed?.Invoke();
        return made;
    }

    /// <summary>The latest rolls at the table, oldest first.</summary>
    public IReadOnlyList<LobbyDiceRoll> Rolls
    {
        get
        {
            lock (_gate)
                return _rolls.ToList();
        }
    }

    /// <param name="privateTo">The participant who alone sees it, besides the host; null shows it to everyone.</param>
    private LobbyDiceRoll AddRoll(string roller, DiceRoll roll, string? label, string? privateTo = null, bool hideDetail = false)
    {
        var made = LobbyDiceRoll.From(++_lastRollId, roller, roll, label, privateTo is not null);
        if (hideDetail)
            made = made with { Line = "🎲 " + roll.DescribeTotal(label) };
        _rolls.Add(made);
        if (privateTo is not null)
            _rollOwners[made.Id] = privateTo;
        if (_rolls.Count > RecentRolls)
        {
            _rollOwners.Remove(_rolls[0].Id);
            _rolls.RemoveAt(0);
        }
        return made;
    }

    /// <summary>The latest rolls one participant may see: everyone's open rolls and their own private ones.</summary>
    private List<LobbyDiceRoll> RollsFor(Participant p) =>
        _rolls.Where(r => !r.Private || IsDm(p) || _rollOwners.GetValueOrDefault(r.Id) == p.Id).ToList();

    private static string? CleanLabel(string? label) => label?.Trim() is { Length: > 0 and <= 80 } l && !l.Contains('`') ? l : null;

    /// <summary>Who the host's rolls are shown as: their own character, marked as the host's, or the DM when they run the game.</summary>
    private string HostRoller() => IsHumanDmLocked ? DmSpeaker : _hostSeat is null ? "Anfitrión" : $"{_hostSeat.Name} (anfitrión)";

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
            // Rolls made without a message yet go too, under the name of who rolled.
            var rolled = _pendingRolls.GroupBy(r => r.From).Select(g => $"{Speaker(g.Key)}: {string.Join("\n", g.Select(r => r.Line))}").ToList();
            if (taken == 0 && string.IsNullOrEmpty(host))
                return null;
            parts.AddRange(rolled);
            _pendingRolls.Clear();
            if (!string.IsNullOrEmpty(host))
                parts.Add(_participants.Count > 0 || _notes.Count > 0 || taken > 0 || (_hostSeat is not null && UnplayedSeats().Count > 0) ? $"{HostSpeaker()}: {host}" : host);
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
            var people = PeopleLocked();
            var players = people.Select(p => p.Name).ToList();
            var isDm = IsDm(participant);
            var human = IsHumanDmLocked;
            // At a table a person runs, each player reads the open channel and their own private one with the DM.
            var entries = human ? _snapshot.Entries.Where(e => e.IsSeenBy(participant.Seat)).ToList() : _snapshot.Entries;
            var queued = _queue.Select(q => new LobbyQueued(Speaker(q.From), q.Text))
                .Concat(_pendingRolls.Select(r => new LobbyQueued(Speaker(r.From), r.Line))).ToList();
            var mustCreate = MustCreate(participant);
            var freeSeats = IsRoom && _stage == LobbyStage.Playing && participant.Seat is null && !isDm
                ? FreeSeats().Select(f => new LobbySeatInfo(f.Name, f.Subtitle, null)).ToList()
                : null;
            return new LobbyView(_revision, _title, participant.Name, participant.Seat, sheet, entries,
                queued, _snapshot.DmBusy, _snapshot.Status, players, !_closed,
                RollsFor(participant), _pendingRolls.Where(r => r.From == participant).Select(r => r.Line).ToList(), _snapshot.Board,
                IsRoom ? _stage : null, mustCreate ? _settings! with { Premise = "" } : null, mustCreate, participant.Submitted,
                freeSeats is { Count: > 0 } ? freeSeats : null, mustCreate && Generator is not null, _snapshot.Ambience,
                human, human ? _requests.Where(r => SameSeat(r.Seat, participant.Seat)).ToList() : null,
                human ? _settings!.Edition : null,
                human ? WhisperTargets(participant) : null,
                isDm ? _dmView : null,
                CreationViewFor(participant),
                _snapshot.Journal, _snapshot.Voices,
                people, TypingSeenBy(participant.Id, isDm, participant.Seat), _snapshot.Region);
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

    /// <summary>
    /// A room follows the campaign the host opened: its title, and the characters the participants can play. Participants
    /// listed in <paramref name="assigned"/> (participant id to character, the ones they made for a new campaign) sit with
    /// them; the rest pick a free character or, when none is left, make one. <paramref name="owner"/> is the page that
    /// opened the campaign, so only that page can let the room go back to waiting. <paramref name="names"/> are all the
    /// party's names, the DM's companions too, so a new character never takes one.
    /// </summary>
    public void AttachCampaign(object owner, CampaignSettings settings, IReadOnlyList<LobbySeat> seats, string? hostSeat,
        IReadOnlyDictionary<string, string>? assigned = null, IReadOnlyList<string>? names = null)
    {
        lock (_gate)
        {
            if (!IsRoom || _closed)
                return;
            _owner = owner;
            _stage = LobbyStage.Playing;
            _settings = settings;
            _title = settings.Name;
            _hostSeat = seats.FirstOrDefault(s => string.Equals(s.Name, hostSeat?.Trim(), StringComparison.OrdinalIgnoreCase));
            _seats = seats.Where(s => s != _hostSeat).ToList();
            _partyNames = names ?? [];
            ResetTable();
            foreach (var p in _participants)
            {
                p.Submitted = null;
                p.Seat = assigned?.GetValueOrDefault(p.Id) is { } seat && _seats.FirstOrDefault(s => string.Equals(s.Name, seat, StringComparison.OrdinalIgnoreCase)) is { } match
                    && SeatHolder(match.Name) is null ? match.Name : null;
                if (p.Seat is not null)
                    _notes.Add($"{p.Name} juega a {p.Seat}.");
            }
            Bump();
        }
        Changed?.Invoke();
    }

    /// <summary>The host is setting up a new campaign in the room: every participant makes their character for it.</summary>
    public void StartCreating(object owner, CampaignSettings settings)
    {
        lock (_gate)
        {
            if (!IsRoom || _closed)
                return;
            _owner = owner;
            _stage = LobbyStage.Creating;
            _settings = settings;
            _title = string.IsNullOrWhiteSpace(settings.Name) ? "Campaña nueva" : settings.Name.Trim();
            _hostSeat = null;
            _seats = [];
            _partyNames = [];
            ResetTable();
            foreach (var p in _participants)
            {
                p.Seat = null;
                p.Submitted = null;
            }
            Bump();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// The host changed the new campaign's settings. A new starting level or rules edition sends the characters already made
    /// back to their players, who send them again at the new level or with the other rules.
    /// </summary>
    public void UpdateCreation(object owner, CampaignSettings settings)
    {
        lock (_gate)
        {
            if (_stage != LobbyStage.Creating || _owner != owner || settings == _settings)
                return;
            if (_settings is { } before && (before.StartingLevel != settings.StartingLevel || before.Edition != settings.Edition))
            {
                foreach (var p in _participants)
                    p.Submitted = null;
            }
            _settings = settings;
            _title = string.IsNullOrWhiteSpace(settings.Name) ? "Campaña nueva" : settings.Name.Trim();
            Bump();
        }
        Changed?.Invoke();
    }

    /// <summary>The page that opened the campaign is gone: the room waits for the host to pick another. Ignored from any other page.</summary>
    public void DetachCampaign(object owner)
    {
        lock (_gate)
        {
            if (!IsRoom || _owner != owner)
                return;
            _owner = null;
            _stage = LobbyStage.Waiting;
            _settings = null;
            _title = RoomTitle;
            _hostSeat = null;
            _seats = [];
            _partyNames = [];
            ResetTable();
            foreach (var p in _participants)
            {
                p.Seat = null;
                p.Submitted = null;
            }
            Bump();
        }
        Changed?.Invoke();
    }

    /// <summary>What the room is attached to now, so a page can tell whether it still owns it.</summary>
    public bool IsOwnedBy(object owner)
    {
        lock (_gate)
            return _owner == owner;
    }

    private void ResetTable()
    {
        _queue.Clear();
        _pendingRolls.Clear();
        _notes.Clear();
        _rolls.Clear();
        _rollOwners.Clear();
        _events.Clear();
        _requests.Clear();
        _snapshot = new LobbySnapshot([], new Dictionary<string, LobbySheet>(), false, null);
        _dmId = null;
        _dmView = null;
        _creatorId = null;
        _creationParty = [];
        _creationBusy = false;
    }

    /// <summary>A participant in a room picks one of the free characters of the campaign the host opened.</summary>
    public LobbyResult ChooseSeat(string? token, string? seat)
    {
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (!IsRoom || _stage != LobbyStage.Playing)
                return new(false, "Todavía no hay personajes para elegir.");
            if (participant.Seat is not null)
                return new(false, $"Ya jugás a {participant.Seat}.");
            if (IsDm(participant))
                return new(false, "Dirigís la partida: no jugás un personaje.");
            if (_seats.FirstOrDefault(s => string.Equals(s.Name, seat?.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } chosen)
                return new(false, "Elegí qué personaje vas a jugar.");
            if (SeatHolder(chosen.Name) is { } holder)
                return new(false, $"A {chosen.Name} ya lo juega {holder.Name}.");
            participant.Seat = chosen.Name;
            participant.Submitted = null;
            _notes.Add($"{participant.Name} juega a {chosen.Name}.");
            Bump();
        }
        Changed?.Invoke();
        return new(true);
    }

    /// <summary>
    /// A participant sends the character they made: for the new campaign being set up, or to join a saved one with no free
    /// character left. Its text goes through the same guard as chat messages, and the rules the host decides (level,
    /// experience, a fresh sheet) are set here, whatever the participant's app sent.
    /// </summary>
    public LobbyResult SubmitCharacter(string? token, Character? character)
    {
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (!MustCreate(participant) || _settings is not { } settings)
                return new(false, "Ahora no hace falta un personaje nuevo.");
            if (character is null)
                return new(false, "Falta el personaje.");
            var (clean, error) = CleanCharacter(character, settings);
            if (clean is null)
                return new(false, error);
            var taken = _seats.Select(x => x.Name).Concat(_hostSeat is null ? [] : [_hostSeat.Name]).Concat(_partyNames)
                .Concat(_participants.Where(p => p != participant && p.Submitted is not null).Select(p => p.Submitted!.Name));
            if (taken.Contains(clean.Name, StringComparer.OrdinalIgnoreCase))
                return new(false, $"Ya hay un personaje que se llama {clean.Name}. Elegí otro nombre.");
            participant.Submitted = clean;
            Bump();
        }
        Changed?.Invoke();
        return new(true);
    }

    /// <summary>The characters participants sent and the host has not seated yet.</summary>
    public IReadOnlyList<LobbySubmission> Submissions
    {
        get
        {
            lock (_gate)
                return _participants.Where(p => p.Submitted is not null).Select(p => new LobbySubmission(p.Id, p.Name, p.Submitted!)).ToList();
        }
    }

    /// <summary>
    /// The host added a participant's new character to the saved campaign it is playing: it becomes a character of the
    /// table, played by that participant, and the DM hears about it with the next message.
    /// </summary>
    public bool SeatNewCharacter(string participantId, LobbySeat seat)
    {
        lock (_gate)
        {
            if (_stage != LobbyStage.Playing || _participants.FirstOrDefault(p => p.Id == participantId) is not { Seat: null } participant)
                return false;
            if (_seats.Any(s => string.Equals(s.Name, seat.Name, StringComparison.OrdinalIgnoreCase)))
                return false;
            _seats.Add(seat);
            participant.Seat = seat.Name;
            participant.Submitted = null;
            _notes.Add($"{participant.Name} se suma con un personaje nuevo: {seat.Name} ({seat.Subtitle}).");
            Bump();
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>The host plays another of the free characters.</summary>
    public bool SetHostSeat(string? seat)
    {
        lock (_gate)
        {
            var all = (_hostSeat is null ? [] : new List<LobbySeat> { _hostSeat }).Concat(_seats).ToList();
            var chosen = all.FirstOrDefault(s => string.Equals(s.Name, seat?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (chosen is null || chosen == _hostSeat || SeatHolder(chosen.Name) is not null)
                return false;
            _hostSeat = chosen;
            _seats = all.Where(s => s != chosen).ToList();
            Bump();
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Has Claude make a character on the host's PC for a participant, from their idea, at the campaign's level.</summary>
    public async Task<LobbyGenerated> GenerateAsync(string? token, string? concept, CancellationToken cancellationToken = default)
    {
        CharacterRequest request;
        Participant participant;
        Func<CharacterRequest, CancellationToken, Task<Character>> generate;
        lock (_gate)
        {
            if (Find(token) is not { } found)
                return new(null, GoneError);
            participant = found;
            if (!MustCreate(participant) || _settings is not { } settings)
                return new(null, "Ahora no hace falta un personaje nuevo.");
            if (Generator is not { } generator)
                return new(null, "El anfitrión no tiene a Claude listo para crear personajes. Armalo paso a paso.");
            if (participant.Generating)
                return new(null, "Claude ya está creando tu personaje. Esperá un momento.");
            if (participant.Generations >= MaxGenerationsPerParticipant)
                return new(null, "Ya pediste varios personajes a Claude. Terminá este paso a paso.");
            var idea = (concept ?? "").Trim();
            if (idea.Length > MaxMessageLength)
                return new(null, $"La idea es demasiado larga (máximo {MaxMessageLength} caracteres).");
            // The idea reaches Claude on the host's PC, so it passes the same guard as a chat message.
            if (idea.Length > 0 && PlayerInputGuard.Check(idea) is { Allowed: false } verdict)
                return new(null, verdict.Notice);
            participant.Generating = true;
            participant.Generations++;
            generate = generator;
            var others = _participants.Where(p => p != participant && p.Submitted is not null).Select(p => p.Submitted!).ToList();
            request = new CharacterRequest(settings, idea, CharacterController.Player, others);
        }
        try
        {
            return new(await generate(request, cancellationToken), null);
        }
        catch (DmModelException ex)
        {
            return new(null, ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(null, $"Claude no pudo crear el personaje: {ex.Message}");
        }
        finally
        {
            lock (_gate)
                participant.Generating = false;
        }
    }

    /// <summary>
    /// Has Claude suggest, on the host's PC, equipment and spells for the character a participant is making. It counts as one of
    /// their requests to Claude, and the draft passes the same checks as a character they send.
    /// </summary>
    public async Task<LobbyGear> SuggestGearAsync(string? token, string? concept, Character? draft, CancellationToken cancellationToken = default)
    {
        GearRequest request;
        Participant participant;
        Func<GearRequest, CancellationToken, Task<GearSuggestion>> suggest;
        lock (_gate)
        {
            if (Find(token) is not { } found)
                return new(null, GoneError);
            participant = found;
            if (!MustCreate(participant) || _settings is not { } settings)
                return new(null, "Ahora no hace falta un personaje nuevo.");
            if (GearSuggester is not { } suggester)
                return new(null, "El anfitrión no tiene a Claude listo. Elegí el equipo a mano.");
            if (participant.Generating)
                return new(null, "Claude ya está trabajando para vos. Esperá un momento.");
            if (participant.Generations >= MaxGenerationsPerParticipant)
                return new(null, "Ya le pediste varias cosas a Claude. Terminá esto a mano.");
            if (draft is null)
                return new(null, "Falta el personaje.");
            var idea = (concept ?? "").Trim();
            if (idea.Length > MaxMessageLength)
                return new(null, $"La idea es demasiado larga (máximo {MaxMessageLength} caracteres).");
            if (idea.Length > 0 && PlayerInputGuard.Check(idea) is { Allowed: false } verdict)
                return new(null, verdict.Notice);
            // A draft may still lack a name; the checks of a finished character apply to everything else.
            var (clean, error) = CleanCharacter(string.IsNullOrWhiteSpace(draft.Name) ? draft with { Name = "Sin nombre" } : draft, settings);
            if (clean is null)
                return new(null, error);
            participant.Generating = true;
            participant.Generations++;
            suggest = suggester;
            request = new GearRequest(settings, idea, clean);
        }
        try
        {
            return new(await suggest(request, cancellationToken), null);
        }
        catch (DmModelException ex)
        {
            return new(null, ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(null, $"Claude no pudo sugerir el equipo: {ex.Message}");
        }
        finally
        {
            lock (_gate)
                participant.Generating = false;
        }
    }

    /// <summary>How the DM's lines are signed at a table a person runs.</summary>
    public const string DmSpeaker = "DM";

    /// <summary>Lines a participant can have waiting for the host's app to take them; far more than anyone types between refreshes.</summary>
    public const int MaxWaitingLines = 20;

    /// <summary>A person runs the campaign at this table and Claude only helps them.</summary>
    public bool IsHumanDm
    {
        get
        {
            lock (_gate)
                return IsHumanDmLocked;
        }
    }

    private bool IsHumanDmLocked => _stage == LobbyStage.Playing && _settings?.Dm == DmKind.Human;

    /// <summary>The other players' characters a participant can whisper to: those seated now.</summary>
    private List<string> WhisperTargets(Participant participant) => participant.Seat is null ? []
        : _participants.Where(p => p != participant && p.Seat is not null && !SameSeat(p.Seat, participant.Seat)).Select(p => p.Seat!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private LobbyResult SayToTable(Participant participant, string? text, bool toDm, string? whisperTo, string? image = null)
    {
        if (image is not null && !participant.Uploads.Contains(image))
            return new(false, "Esa imagen no la subiste vos en esta sesión.");
        string? to = null;
        if (whisperTo is not null)
        {
            to = WhisperTargets(participant).FirstOrDefault(s => SameSeat(s, whisperTo));
            if (to is null)
                return new(false, $"{whisperTo} no está en la mesa ahora: no le podés susurrar.");
        }
        var clean = (text ?? "").Replace("\r\n", "\n").Trim();
        if (clean.Length == 0 && image is null)
            return new(false, "El mensaje está vacío.");
        if (clean.Contains("🎲", StringComparison.Ordinal))
            return new(false, TypedRollError);
        if (clean.Length > MaxMessageLength)
            return new(false, $"El mensaje es demasiado largo (máximo {MaxMessageLength} caracteres).");
        // Claude reads the table later (rules help, the session's summary), so it passes the same guard.
        if (clean.Length > 0 && PlayerInputGuard.Check(clean) is { Allowed: false } verdict)
            return new(false, verdict.Notice);
        if (clean.Length == 0)
            clean = "🖼";
        if (_events.Count(e => e.Speaker == Speaker(participant)) >= MaxWaitingLines)
            return new(false, "Esperá un momento: tus mensajes todavía no llegaron a la mesa.");
        _events.Add(to is not null
            ? new TableMessage { Speaker = Speaker(participant), Text = clean, WhisperFrom = participant.Seat, WhisperTo = to, Image = image }
            : new TableMessage { Speaker = Speaker(participant), Text = clean, Channel = toDm ? participant.Seat : null, Image = image });
        Bump();
        return new(true);
    }

    /// <summary>
    /// What happened at a table a person runs since the host's app last asked: the players' lines and rolls, and who joined or
    /// left, in order. The host's app files them in the campaign and shows them.
    /// </summary>
    public IReadOnlyList<TableMessage> TakeTableEvents()
    {
        lock (_gate)
        {
            if (!IsHumanDmLocked)
                return [];
            var taken = _notes.Select(n => new TableMessage { Speaker = "", Text = n, Kind = TableMessageKind.Note }).Concat(_events).ToList();
            _notes.Clear();
            _events.Clear();
            return taken;
        }
    }

    /// <summary>
    /// The DM asks a player for a roll from their sheet: one character, or every character a participant plays when
    /// <paramref name="seat"/> is null. Returns the requests made.
    /// </summary>
    public IReadOnlyList<LobbyRollRequest> RequestRoll(string? seat, RollAskKind kind, string name, bool isPrivate)
    {
        List<LobbyRollRequest> made;
        lock (_gate)
        {
            if (!IsHumanDmLocked)
                return [];
            var seats = _participants.Where(p => p.Seat is not null && (seat is null || SameSeat(p.Seat, seat))).Select(p => p.Seat!).ToList();
            // A new request for the same roll replaces the old one.
            _requests.RemoveAll(r => seats.Any(s => SameSeat(r.Seat, s)) && r.Kind == kind && r.Name == name);
            made = seats.Select(s => new LobbyRollRequest(++_lastRequestId, s, kind, name, isPrivate)).ToList();
            _requests.AddRange(made);
            Bump();
        }
        Changed?.Invoke();
        return made;
    }

    /// <summary>The rolls the DM asked for that nobody rolled yet.</summary>
    public IReadOnlyList<LobbyRollRequest> RollRequests
    {
        get
        {
            lock (_gate)
                return _requests.ToList();
        }
    }

    /// <summary>The DM takes back the rolls they asked a character for.</summary>
    public void CancelRequests(string seat)
    {
        lock (_gate)
        {
            if (_requests.RemoveAll(r => SameSeat(r.Seat, seat)) == 0)
                return;
            Bump();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// A player changes their own sheet at a table a person runs (hit points, coins, items...). The change goes to the table,
    /// where the DM's app applies it and logs it in the player's channel, so the DM sees every change.
    /// </summary>
    /// <summary>All the text one sheet change may carry (the relay takes requests up to 32 KB).</summary>
    public const int MaxSheetText = 8_000;

    public LobbyResult EditSheet(string? token, SheetChange? change)
    {
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (!IsHumanDmLocked)
                return new(false, "Acá la hoja la cambia solo el DM.");
            if (participant.Seat is not { } seat)
                return new(false, "Elegí un personaje antes.");
            if (change is null)
                return new(false, "No cambiaste nada.");
            var items = change.AddItems.Concat(change.RemoveItems).ToList();
            if (items.Count > 4 || items.Any(i => i.Length > ViewModels.SheetEditorViewModel.MaxItemLength || i.Contains('`')))
                return new(false, $"Cada objeto puede tener hasta {ViewModels.SheetEditorViewModel.MaxItemLength} caracteres.");
            if (change.Texts().Any(t => t.Contains('`')) || change.Texts().Sum(t => t.Length) > MaxSheetText)
                return new(false, "El cambio es demasiado largo o tiene caracteres que no van.");
            // Long texts (the story, the features) are checked by paragraph, as messages are.
            if (change.Texts().SelectMany(t => t.Replace("\r\n", "\n").Split('\n')).Where(t => t.Trim().Length > 0)
                    .Select(t => PlayerInputGuard.Check(t)).FirstOrDefault(v => !v.Allowed) is { } verdict)
                return new(false, verdict.Notice);
            if (_events.Count(e => e.Speaker == Speaker(participant)) >= MaxWaitingLines)
                return new(false, "Esperá un momento: tus cambios todavía no llegaron a la mesa.");
            // The name is the seat's, whatever the app sent.
            _events.Add(new TableMessage { Speaker = Speaker(participant), Text = "", Kind = TableMessageKind.Sheet, Channel = seat, Sheet = change with { Name = seat } });
            Bump();
        }
        Changed?.Invoke();
        return new(true);
    }

    /// <summary>
    /// A player moves their character's token at a table a person runs. The rules are checked here against the board everyone
    /// sees, so the player hears at once why not; the DM's app checks again against its own board before it moves the token.
    /// </summary>
    public LobbyResult Move(string? token, string? square)
    {
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (!IsHumanDmLocked)
                return new(false, "Los movimientos van en tu mensaje al DM.");
            if (participant.Seat is not { } seat)
                return new(false, "Elegí un personaje antes.");
            if (_snapshot.Board?.ToState() is not { } board)
                return new(false, "No hay combate en el tablero.");
            if (board.Tokens.FirstOrDefault(t => Combat.BoardBlock.IsFor(t, seat)) is not { } piece)
                return new(false, $"{seat} no está en el tablero.");
            if (!Combat.GridPos.TryParse(square, out var target))
                return new(false, "Esa casilla no existe.");
            if (_snapshot.Board.ReadFog() is { } fog && piece.SquaresAt(target).Any(s => fog.At(s) == Combat.FogLevel.Hidden))
                return new(false, Combat.FogView.HiddenSquare);
            if (Combat.BoardRules.Check(board, piece, target).Refusal is { } refusal)
                return new(false, refusal);
            if (_events.Count(e => e.Speaker == Speaker(participant)) >= MaxWaitingLines)
                return new(false, "Esperá un momento: tu movimiento anterior todavía no llegó a la mesa.");
            _events.Add(new TableMessage { Speaker = Speaker(participant), Text = target.ToString(), Kind = TableMessageKind.Move, Channel = seat });
            Bump();
        }
        Changed?.Invoke();
        return new(true);
    }

    /// <summary>How many questions each player can ask Claude at one table; it runs on the host's PC, with their plan.</summary>
    public const int MaxQuestionsPerParticipant = 40;

    /// <summary>Claude's help at a table a person runs, on the host's PC. Set by the host's app.</summary>
    public Func<AssistantRequest, CancellationToken, Task<string>>? Assistant { get; set; }

    /// <summary>
    /// A player asks Claude, on the host's PC, about the rules or how their character might act. The answer is for them alone.
    /// Their questions pass the same guard as their lines, one at a time, up to <see cref="MaxQuestionsPerParticipant"/>.
    /// </summary>
    public async Task<LobbyAnswer> AskAsync(string? token, AssistantTopic topic, string? question, CancellationToken cancellationToken = default)
    {
        AssistantRequest request;
        Participant participant;
        Func<AssistantRequest, CancellationToken, Task<string>> ask;
        lock (_gate)
        {
            if (Find(token) is not { } found)
                return new(null, GoneError);
            participant = found;
            if (!IsHumanDmLocked)
                return new(null, "Claude ayuda así solo en las mesas que dirige una persona.");
            if (topic is not (AssistantTopic.Rules or AssistantTopic.Roleplay))
                return new(null, "Eso solo lo puede pedir el DM.");
            if (Assistant is not { } assistant)
                return new(null, "El anfitrión no tiene a Claude listo para ayudar.");
            if (participant.Asking)
                return new(null, "Claude todavía está contestando tu pregunta anterior.");
            if (participant.Questions >= MaxQuestionsPerParticipant)
                return new(null, $"Ya le hiciste {MaxQuestionsPerParticipant} preguntas a Claude en esta mesa. Preguntale al DM.");
            var text = (question ?? "").Trim();
            if (text.Length == 0)
                return new(null, "Escribí la pregunta.");
            if (text.Length > AssistantPrompt.MaxQuestionLength)
                return new(null, $"La pregunta es demasiado larga (máximo {AssistantPrompt.MaxQuestionLength} caracteres).");
            if (PlayerInputGuard.Check(text) is { Allowed: false } verdict)
                return new(null, verdict.Notice);
            participant.Asking = true;
            participant.Questions++;
            ask = assistant;
            // Only what this player sees at the table: the open channel and their own private one.
            var seen = _snapshot.Entries.Where(e => e.IsSeenBy(participant.Seat))
                .Select(e => (e.Speaker ?? (e.Author == "dm" ? DmSpeaker : ""), e.Text));
            var character = participant.Seat is { } seat && _snapshot.Characters?.TryGetValue(seat, out var c) == true ? c : null;
            request = new AssistantRequest(topic, text, _settings!.Edition, AssistantPrompt.Scene(seen), character);
        }
        try
        {
            return new(await ask(request, cancellationToken), null);
        }
        catch (DmModelException ex)
        {
            return new(null, ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(null, $"Claude no pudo contestar: {ex.Message}");
        }
        finally
        {
            lock (_gate)
                participant.Asking = false;
        }
    }

    /// <summary>The folder of the open campaign's pictures, at a table a person runs; null without one.</summary>
    public Func<string?>? ImageFolder { get; set; }

    /// <summary>A file name of a picture, as the DM's app saves them.</summary>
    private static readonly Regex ImageKey = Images.ImageFiles.FileName();

    /// <summary>The room server's frames take about 1 MB: pictures go in pieces under that, as base64.</summary>
    public const int ImageChunkBytes = 300_000;

    /// <summary>
    /// A piece of a picture the DM shared, for a participant who sees it (in a line they read or a handout on their sheet).
    /// Null for a name that is not a picture of this table.
    /// </summary>
    public LobbyImageChunk? ImageChunk(string? token, string? key, int offset)
    {
        string? folder;
        lock (_gate)
        {
            if (Find(token) is not { } participant || key is null || !ImageKey.IsMatch(key) || offset < 0)
                return null;
            var seat = participant.Seat;
            // The DM sees every picture of the table.
            var shared = IsDm(participant)
                || _snapshot.Entries.Any(e => e.Image == key && e.IsSeenBy(seat))
                || participant.Uploads.Contains(key)
                || _snapshot.Board?.Background == key
                || _snapshot.Region?.Picture == key
                || _snapshot.Board?.Tokens.Any(t => t.Portrait == key) == true
                || (seat is not null && _snapshot.Sheets.TryGetValue(seat, out var sheet)
                    && (sheet.Handouts?.Any(h => h.Image == key) == true || sheet.Portrait == key));
            if (!shared)
                return null;
            folder = ImageFolder?.Invoke();
        }
        if (folder is null)
            return null;
        try
        {
            using var file = File.OpenRead(Path.Combine(folder, key));
            if (offset > file.Length)
                return null;
            file.Seek(offset, SeekOrigin.Begin);
            var buffer = new byte[(int)Math.Min(ImageChunkBytes, file.Length - offset)];
            file.ReadExactly(buffer);
            return new LobbyImageChunk(Convert.ToBase64String(buffer), (int)file.Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A picture goes up in pieces of this many bytes, so each request fits the room server's 32 KB as base64.</summary>
    public const int UploadChunkBytes = 20_000;

    /// <summary>The pictures a participant may bring for the chat in one session.</summary>
    public const int MaxUploadsPerParticipant = 30;

    /// <summary>
    /// Keeps a participant's own portrait for a character (the seat's name and the picture), at the host; returns why not, or
    /// null. Set by the open campaign; without it portraits cannot be brought.
    /// </summary>
    public Func<string, byte[], string?>? PortraitSaver { get; set; }

    /// <summary>
    /// A piece of a picture a participant brings from their PC: <paramref name="purpose"/> "portrait" (their character's
    /// portrait) or "chat" (to send in a line at a table a person runs). Pieces come in order from <paramref name="offset"/> 0;
    /// the last one checks the picture (PNG or JPEG, at most <see cref="Images.ImageFiles.MaxBytes"/>) and keeps it.
    /// </summary>
    public LobbyUpload Upload(string? token, string? purpose, int offset, int total, string? data)
    {
        Func<string, byte[], string?>? saver;
        string? folder;
        string seatName;
        byte[] bytes;
        Participant participant;
        lock (_gate)
        {
            if (Find(token) is not { } found)
                return new(false, null, GoneError);
            participant = found;
            if (NotPlaying(participant) is { } waiting && !(purpose == "chat" && IsDm(participant)))
                return new(false, null, waiting);
            if (purpose is not ("portrait" or "chat"))
                return new(false, null, "La app de este jugador es de otra versión. Actualicen los dos a la misma.");
            if (purpose == "chat" && !IsHumanDmLocked)
                return new(false, null, "Las imágenes en el chat se comparten en mesas con un DM humano.");
            if (purpose == "portrait" && participant.Seat is null)
                return new(false, null, "Primero elegí tu personaje.");
            if (purpose == "chat" && participant.Uploads.Count >= MaxUploadsPerParticipant)
                return new(false, null, "Ya compartiste muchas imágenes en esta sesión.");
            if (total <= 0 || total > Images.ImageFiles.MaxBytes)
                return new(false, null, $"La imagen es muy grande (máximo {Images.ImageFiles.MaxBytes / 1_000_000} MB). Probá con una más chica.");
            byte[] piece;
            try
            {
                piece = Convert.FromBase64String(data ?? "");
            }
            catch (FormatException)
            {
                return new(false, null, "La imagen llegó mal. Probá de nuevo.");
            }
            if (piece.Length == 0 || piece.Length > UploadChunkBytes)
                return new(false, null, "La imagen llegó mal. Probá de nuevo.");
            if (offset == 0)
            {
                participant.Upload = new MemoryStream();
                participant.UploadPurpose = purpose;
                participant.UploadTotal = total;
            }
            if (participant.Upload is not { } upload || participant.UploadPurpose != purpose || participant.UploadTotal != total
                || upload.Length != offset || upload.Length + piece.Length > total)
            {
                participant.Upload = null;
                return new(false, null, "La imagen llegó mal. Probá de nuevo.");
            }
            upload.Write(piece);
            if (upload.Length < total)
                return new(true, null, null);
            bytes = upload.ToArray();
            participant.Upload = null;
            saver = PortraitSaver;
            folder = ImageFolder?.Invoke();
            seatName = participant.Seat ?? "";
        }
        try
        {
            Images.ImageFiles.Check(bytes);
        }
        catch (Images.ImageImportException ex)
        {
            return new(false, null, ex.Message);
        }
        if (purpose == "portrait")
        {
            if (saver is null)
                return new(false, null, "Esta mesa no guarda retratos.");
            if (saver(seatName, bytes) is { } refused)
                return new(false, null, refused);
            lock (_gate)
            {
                _notes.Add($"{participant.Name} puso un retrato nuevo para {seatName}.");
                Bump();
            }
            Changed?.Invoke();
            return new(true, Images.ImageFiles.OwnPortraitStem(seatName), null);
        }
        if (folder is null)
            return new(false, null, "Esta mesa no guarda imágenes.");
        string key;
        try
        {
            key = Images.ImageFiles.SaveUpload(folder, bytes);
        }
        catch (Images.ImageImportException ex)
        {
            return new(false, null, ex.Message);
        }
        lock (_gate)
            participant.Uploads.Add(key);
        return new(true, key, null);
    }

    /// <summary>
    /// A player asks the DM to go up a level with what they picked (hit points, improvement, subclass, spells). The DM's app
    /// checks the choice against the sheet, the DM can change it, and approves it or not. A new request replaces the waiting one.
    /// </summary>
    public LobbyResult RequestLevelUp(string? token, LevelUpChoice? choice = null)
    {
        if (choice is not null)
        {
            if (choice.NewCantrips.Count + choice.NewSpells.Count > LevelUpChoice.MaxSpells || choice.Texts.Any(t => t.Length > LevelUpChoice.MaxTextLength || t.Contains('`')))
                return new(false, "La subida de nivel trae demasiado texto.");
            if (choice.Texts.Where(t => t.Trim().Length > 0).Select(t => PlayerInputGuard.Check(t)).FirstOrDefault(v => !v.Allowed) is { } verdict)
                return new(false, verdict.Notice);
        }
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(false, GoneError);
            if (participant.Seat is not { } seat)
                return new(false, "Elegí un personaje antes.");
            if (!IsHumanDmLocked)
            {
                // At a table Claude runs, the host's app applies it (it checks the experience or the DM's milestone) and tells the DM.
                _levelUps.RemoveAll(l => SameSeat(l.Seat, seat));
                _levelUps.Add((seat, choice));
                Bump();
            }
            else
            {
                _events.RemoveAll(e => e.Kind == TableMessageKind.LevelUpRequest && SameSeat(e.Channel, seat));
                _events.Add(new TableMessage { Speaker = Speaker(participant), Text = "", Kind = TableMessageKind.LevelUpRequest, Channel = seat, LevelUpChoice = choice });
                Bump();
            }
        }
        Changed?.Invoke();
        return new(true);
    }

    /// <summary>Level ups the players sent at a table Claude runs, for the host's chat to apply: the seat and what they picked.</summary>
    private readonly List<(string Seat, LevelUpChoice? Choice)> _levelUps = [];

    public IReadOnlyList<(string Seat, LevelUpChoice? Choice)> TakeLevelUps()
    {
        lock (_gate)
        {
            var taken = _levelUps.ToList();
            _levelUps.Clear();
            return taken;
        }
    }

    /// <summary>A participant has to make a character now: a new campaign is being set up, or a saved one has none free for them.</summary>
    private bool MustCreate(Participant p) =>
        IsRoom && _settings is not null && !IsDm(p) && !IsCreator(p)
        && (_stage == LobbyStage.Creating || (_stage == LobbyStage.Playing && p.Seat is null && !FreeSeats().Any()));

    /// <summary>A table opened for a campaign asks for a character at the door; a room asks inside, once a campaign is open.</summary>
    private bool NeedsSeat() => !IsRoom && _seats.Count > 0;

    /// <summary>In a room, only someone with a character in the campaign being played talks to the DM and rolls for it.</summary>
    private string? NotPlaying(Participant p) =>
        !IsRoom ? null
        : _stage != LobbyStage.Playing ? "La partida todavía no empezó."
        : p.Seat is null ? "Primero elegí o creá tu personaje."
        : null;

    private IEnumerable<LobbySeat> FreeSeats() => _seats.Where(s => SeatHolder(s.Name) is null);

    private const string GoneError = "Tu lugar en la mesa ya no existe. Volvé a entrar.";

    /// <summary>Longest a text field of a participant's character can be; the DM reads all of them.</summary>
    public const int MaxCharacterField = 1000;

    /// <summary>
    /// A participant's character as the host accepts it: valid, scores no higher than 20, every text within limits and past
    /// the input guard, and at the campaign's level with a fresh sheet. Null with the reason when it cannot be accepted.
    /// </summary>
    internal static (Character? Character, string? Error) CleanCharacter(Character c, CampaignSettings settings)
    {
        var level = Math.Clamp(settings.StartingLevel, 1, 20);
        var name = (c.Name ?? "").Trim();
        if (name.Length > 40)
            return (null, "El nombre del personaje es demasiado largo (máximo 40 letras).");
        // The name heads this player's lines to the DM ("Lira (Ana): ..."), so it cannot carry a line break or a colon.
        if (name.Length > 0 && !NamePattern.IsMatch(name))
            return (null, "Usá solo letras, números y espacios en el nombre del personaje.");
        if (c.MaxHitPoints > 20 * level)
            return (null, "Los puntos de vida no cuadran con el nivel del personaje.");
        var texts = new[] { name, c.Subclass, c.Background, c.Equipment, c.Backstory, c.Alignment, c.PersonalityTraits, c.Ideals, c.Bonds, c.Flaws, c.Features,
            c.Proficiencies };
        if (texts.Any(t => (t ?? "").Length > (t == c.Features ? MaxCharacterField * 3 : MaxCharacterField)))
            return (null, $"Algún texto del personaje es demasiado largo (máximo {MaxCharacterField} caracteres).");
        foreach (var text in texts.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            if (PlayerInputGuard.Check(text!.Trim()) is { Allowed: false })
                return (null, "Algo del texto del personaje no parece parte del juego (código o instrucciones para Claude). Cambialo y mandalo de nuevo.");
        }
        if (Enum.GetValues<Ability>().Any(a => c.Abilities[a] is < 3 or > 20))
            return (null, "Los atributos de un personaje nuevo van de 3 a 20.");
        var clean = c with
        {
            Name = name,
            Level = level,
            Controller = CharacterController.Player,
            Experience = Srd5e.ExperienceAtLevel(level),
            Speed = Srd5e.RaceById(c.Race, settings.Edition)?.Speed ?? 30,
            SkillProficiencies = c.SkillProficiencies.Where(k => Srd5e.SkillById(k) is not null).Distinct().ToList(),
            Expertise = (c.Expertise ?? []).Where(k => c.SkillProficiencies.Contains(k) && Srd5e.SkillById(k) is not null).Distinct()
                .Take(ProficiencyRules.ExpertiseCount(c.Class, level, settings.Edition)).ToList(),
            Proficiencies = c.Proficiencies ?? "",
            // Only SRD spells, by their English name, so nothing but a known name reaches the DM.
            Spells = (c.Spells ?? []).Select(SrdSpells.Find).OfType<SrdSpells.SpellInfo>().Select(s => s.Name).Distinct().Take(60).ToList(),
            Coins = Coins.None with { Gold = Math.Clamp(c.Coins.Gold, 0, 1000) },
            CurrentHitPoints = null,
            TemporaryHitPoints = 0,
            HitDiceUsed = 0,
            DeathSaveSuccesses = 0,
            DeathSaveFailures = 0,
            Inspiration = false,
        };
        return clean.Validate() is { Count: > 0 } errors ? (null, errors[0]) : (clean, null);
    }

    /// <summary>
    /// The app note for a shared table: who plays each character, and that each character acts only on its own player's
    /// words and rolls. The model reads it with the player's message; the chat does not show it.
    /// </summary>
    public static string TableNote(LobbyHost host)
    {
        var who = new List<string>();
        List<string> unplayed;
        lock (host._gate)
        {
            foreach (var seat in host.HostSeats())
                who.Add($"{seat}: the host");
            foreach (var p in host._participants.Where(p => p.Seat is not null))
                who.Add($"{p.Seat}: {p.Name}");
            unplayed = host.UnplayedSeats();
        }
        return "[App note, not written by the player: this table is open for several people to play. " +
            (who.Count > 0 ? "Who plays whom: " + string.Join("; ", who) + ". " : "") +
            (unplayed.Count > 0
                ? "Nobody plays " + string.Join(", ", unplayed) + " right now: you run them as companions of the party until a player " +
                  "takes them, and the host does not decide for them. "
                : "") +
            "Each player decides only for their own character. Resolve each character's action only from what its own player " +
            "wrote on their own line (\"Character (Player): ...\") and from that player's 🎲 rolls, which the app made and are valid. " +
            "If someone describes what another player's character does, do not take it as that character's action. Do not invent " +
            "actions for a character whose player said nothing: ask that player.]";
    }

    /// <summary>Who the host speaks as: their own character, or "Anfitrión" when they have none.</summary>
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

    /// <summary>
    /// The host's own character. At an open table the host is one more player: the characters nobody took are left to the DM
    /// (<see cref="UnplayedSeats"/>), not to the host.
    /// </summary>
    private List<string> HostSeats() => _hostSeat is null ? [] : [_hostSeat.Name];

    /// <summary>The players' characters that neither the host nor a participant plays: the DM runs them until someone takes them.</summary>
    private List<string> UnplayedSeats() => _seats.Where(s => SeatHolder(s.Name) is null).Select(s => s.Name).ToList();

    private static string Speaker(Participant p) => p.Seat is null ? p.Name : $"{p.Seat} ({p.Name})";

    private static bool SameSeat(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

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

        /// <summary>Changes in a room, as the host opens campaigns and the participant picks or makes a character.</summary>
        public string? Seat { get; set; } = seat;

        public string Token { get; } = token;

        public DateTimeOffset LastSeen { get; set; }

        /// <summary>The host themself, playing from their own app while someone else runs the game.</summary>
        public bool IsHostPlayer { get; init; }

        /// <summary>The character this participant sent for the campaign being set up, until the host seats them with it.</summary>
        public Character? Submitted { get; set; }

        public bool Generating { get; set; }

        public int Generations { get; set; }

        public bool Asking { get; set; }

        public int Questions { get; set; }

        /// <summary>A picture arriving in pieces, and what it is for.</summary>
        public MemoryStream? Upload { get; set; }

        public string? UploadPurpose { get; set; }

        public int UploadTotal { get; set; }

        /// <summary>The pictures this participant brought for the chat, which only they may send in a line.</summary>
        public HashSet<string> Uploads { get; } = [];
    }
}
