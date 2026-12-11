using System.Text.Json.Serialization;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;

namespace DndAi.Core.Lobby;

/// <summary>
/// What the participant who runs the game from their own app gets with every view: a number that changes whenever the host's
/// copy of the campaign has something new for them (lines, players' requests, characters, portraits), so their app asks for it
/// with the "sync" command. Only that participant gets it.
/// </summary>
public sealed record LobbyDmView(long Version);

/// <summary>
/// What the remote DM's app asks the host's app, which keeps the campaign, to do. The remote DM runs the same table the host
/// would (<see cref="ViewModels.DmTableViewModel"/>) on a copy of the campaign, and every change goes to the host as one of these:
/// <list type="bullet">
/// <item>"campaign": a piece of the campaign's JSON from <see cref="Offset"/> (the copy, once, when the role starts).</item>
/// <item>"sync": what is new since line <see cref="Offset"/>, players' request <see cref="Ack"/> and party member <see cref="Members"/> (<see cref="RemoteDmSync"/>).</item>
/// <item>"post": a line of the table (<see cref="Text"/> is the <see cref="Campaigns.TableMessage"/>'s JSON).</item>
/// <item>"fly": a roll of the DM's that flies across the players' screens (<see cref="Text"/> a <see cref="LobbyDiceRoll"/>;
/// <see cref="Hidden"/> hides its bonuses; <see cref="Channel"/> shows it to one character's player).</item>
/// <item>"board": the board (<see cref="Text"/> a board block, or null when the fight ends; <see cref="Hidden"/> while the players do not see it).</item>
/// <item>"library": the DM's own creatures and maps (<see cref="Text"/>, <see cref="RemoteDmLibrary"/>).</item>
/// <item>"region": the party's region map (<see cref="Text"/> a <see cref="Story.RegionMap"/>'s JSON, its picture already brought up).</item>
/// <item>"ask-roll": a <see cref="RollAsk"/> (<see cref="Kind"/>, <see cref="Name"/>) to <see cref="Channel"/>'s player, or everyone; <see cref="Private"/>.</item>
/// <item>"portrait": the picture <see cref="Image"/>, which the DM brought, as <see cref="Character"/>'s portrait.</item>
/// <item>"assist-raw": Claude on the host's PC (<see cref="Text"/> the <see cref="AssistantRequest"/>'s JSON: rules, narration,
/// the summary, a picture's prompt, an encounter, a creature's Spanish);
/// "draw": a picture for the scene (<see cref="Text"/> the English prompt, <see cref="Label"/> its title), drawn on the host's PC.</item>
/// <item>"notebook-read" (<see cref="Section"/>) and "notebook-write" (a piece of the section at <see cref="Offset"/> of <see cref="Total"/>).</item>
/// <item>"release": the remote DM gives the role back.</item>
/// <item>"chunk": a piece (at <see cref="Offset"/> of <see cref="Total"/>) of a command too big for one request, as JSON.</item>
/// </list>
/// </summary>
public sealed record LobbyDmCommand(
    string Action,
    string? Text = null,
    string? Channel = null,
    string? Image = null,
    string? Expression = null,
    string? Label = null,
    RollMode Mode = RollMode.Normal,
    bool Hidden = false,
    RollAskKind? Kind = null,
    string? Name = null,
    bool Private = false,
    string? Character = null,
    string? Details = null,
    NotebookSection? Section = null,
    int Offset = 0,
    int Total = 0,
    AssistantTopic? Topic = null,
    long Ack = 0,
    int Members = 0);

/// <summary>The host's answer to a remote DM's command: why not, or the text (a notebook section, Claude's answer, a piece of the campaign), its whole length, and where a line went.</summary>
public sealed record LobbyDmResult(string? Error = null, string? Text = null, LobbyDiceRoll? Roll = null, IReadOnlyList<RuleReference>? Rules = null,
    int? Total = null, int? Index = null);

/// <summary>
/// What is new at the host for the remote DM: the table's lines from <see cref="From"/> (the line numbers of the host's copy),
/// the players' requests waiting for the DM (sheet changes, moves, level ups), characters that joined, the portraits the host
/// keeps (name to file and its version), and who plays whom. <see cref="More"/> when more lines wait for the next call.
/// </summary>
public sealed record RemoteDmSync(int From, IReadOnlyList<Campaigns.TableMessage> Messages, int Count, IReadOnlyList<RemoteDmEvent> Events,
    IReadOnlyList<Character> NewMembers, IReadOnlyDictionary<string, string> Portraits, string Players, bool More);

/// <summary>A player's request for the DM, numbered so the remote DM's app takes each once.</summary>
public sealed record RemoteDmEvent(long Seq, Campaigns.TableMessage Message);

/// <summary>The DM's own creatures and painted maps, kept in the campaign.</summary>
public sealed record RemoteDmLibrary(IReadOnlyList<Combat.Monster> Creatures, IReadOnlyList<Combat.SavedMap> Maps);

public sealed partial class LobbyHost
{
    /// <summary>The participant who runs the game from their own app, at a table a person runs; null when the host does.</summary>
    private string? _dmId;

    private LobbyDmView? _dmView;

    /// <summary>The longest piece of notebook text one command carries; the app sends a section in pieces.</summary>
    public const int NotebookPiece = 4000;

    /// <summary>How the host is called when they play from their own app while someone else runs the game.</summary>
    public const string HostPlayerName = "Anfitrión";

    /// <summary>Does what the remote DM asks on the host's app, which keeps the campaign. Set by the open campaign.</summary>
    public Func<LobbyDmCommand, CancellationToken, Task<LobbyDmResult>>? DmHandler { get; set; }

    /// <summary>The name of the participant who runs the game, or null when the host does.</summary>
    public string? RemoteDm
    {
        get
        {
            lock (_gate)
                return RemoteDmLocked()?.Name;
        }
    }

    /// <summary>The id of the participant who runs the game, or null.</summary>
    public string? RemoteDmId
    {
        get
        {
            lock (_gate)
                return RemoteDmLocked()?.Id;
        }
    }

    private Participant? RemoteDmLocked() =>
        _dmId is null || !IsHumanDmLocked ? null : _participants.FirstOrDefault(p => p.Id == _dmId);

    private bool IsDm(Participant p) => _dmId is not null && p.Id == _dmId && IsHumanDmLocked;

    /// <summary>
    /// At a table a person runs, gives the DM's role to a participant (who stops playing their character, which is left free)
    /// or, with null, takes it back for the host. Returns why not, or null.
    /// </summary>
    public string? SetRemoteDm(string? participantId)
    {
        lock (_gate)
        {
            if (!IsHumanDmLocked)
                return "Solo en una campaña con DM humano otro jugador puede dirigir.";
            if (participantId is null)
            {
                if (RemoteDmLocked() is not { } dm)
                    return null;
                _dmId = null;
                _dmView = null;
                _notes.Add($"{dm.Name} deja de dirigir: vuelve a dirigir el anfitrión.");
            }
            else
            {
                if (_participants.FirstOrDefault(p => p.Id == participantId) is not { } chosen || chosen.IsHostPlayer)
                    return "Ese jugador ya no está en la mesa.";
                if (chosen.Id == _dmId)
                    return null;
                var freed = chosen.Seat;
                chosen.Seat = null;
                _requests.RemoveAll(r => SameSeat(r.Seat, freed));
                _dmId = chosen.Id;
                _dmView = null;
                _notes.Add(freed is null ? $"{chosen.Name} dirige la partida desde ahora." : $"{chosen.Name} dirige la partida desde ahora; {freed} queda libre.");
            }
            Bump();
        }
        Changed?.Invoke();
        return null;
    }

    /// <summary>What the remote DM sees now; the host's app publishes it with every change while someone else runs the game.</summary>
    public void PublishDm(LobbyDmView? view)
    {
        lock (_gate)
        {
            _dmView = view;
            Bump();
        }
    }

    /// <summary>
    /// The host takes a place at their own table, as one more player, while someone else runs the game. Returns the token
    /// their own app uses (through <see cref="RelayRemoteLobby.Local"/>), or null when the table cannot take them.
    /// </summary>
    public string? JoinAsHostPlayer()
    {
        string token;
        lock (_gate)
        {
            if (_closed || !IsHumanDmLocked)
                return null;
            if (_participants.FirstOrDefault(p => p.IsHostPlayer) is { } already)
                return already.Token;
            var host = new Participant(NewId(8), HostPlayerName, null, NewId(32)) { LastSeen = _clock(), IsHostPlayer = true };
            _participants.Add(host);
            token = host.Token;
            Bump();
        }
        Changed?.Invoke();
        return token;
    }

    /// <summary>The host's own place at the table, while they play from their app; null when they do not.</summary>
    public string? HostPlayerId
    {
        get
        {
            lock (_gate)
                return _participants.FirstOrDefault(p => p.IsHostPlayer)?.Id;
        }
    }

    /// <summary>
    /// A command from the participant who runs the game. Only that participant may send them; what they write passes the
    /// same guard as every player's line, since Claude reads the table later. The host's app does the rest.
    /// </summary>
    public async Task<LobbyDmResult> DmCommandAsync(string? token, LobbyDmCommand? command, CancellationToken cancellationToken = default)
    {
        Func<LobbyDmCommand, CancellationToken, Task<LobbyDmResult>>? handler;
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(GoneError);
            if (!IsDm(participant))
                return new("No dirigís esta mesa.");
            if (command is null)
                return new("La app de este jugador es de otra versión. Actualicen los dos a la misma.");
            if (command.Action == "chunk")
            {
                // A command too big for one request comes in pieces; the last one makes it whole.
                if (TakeChunk(command, out var whole) is { } broken)
                    return new(broken);
                if (whole is null)
                    return new();
                command = whole;
            }
            if (command.Image is { } image && command.Action == "portrait" && !participant.Uploads.Contains(image))
                return new("Esa imagen no la subiste vos en esta sesión.");
            handler = DmHandler;
        }
        if (handler is null)
            return new("El anfitrión no tiene la campaña abierta ahora.");
        if (CheckDmText(command) is { } refused)
            return new(refused);
        return await handler(command, cancellationToken);
    }

    /// <summary>The longest piece of a command sent in pieces, and the longest command.</summary>
    public const int ChunkPiece = 10_000;

    public const int MaxChunked = 4_000_000;

    private System.Text.StringBuilder? _chunk;

    private string? TakeChunk(LobbyDmCommand piece, out LobbyDmCommand? whole)
    {
        whole = null;
        var text = piece.Text ?? "";
        if (piece.Offset == 0)
            _chunk = new System.Text.StringBuilder();
        if (_chunk is null || _chunk.Length != piece.Offset || piece.Total is <= 0 or > MaxChunked || text.Length > ChunkPiece
            || _chunk.Length + text.Length > piece.Total)
        {
            _chunk = null;
            return "Se cortó lo que mandaste. Probá de nuevo.";
        }
        _chunk.Append(text);
        if (_chunk.Length < piece.Total)
            return null;
        var json = _chunk.ToString();
        _chunk = null;
        try
        {
            whole = System.Text.Json.JsonSerializer.Deserialize<LobbyDmCommand>(json, LobbyRpc.Json);
        }
        catch (System.Text.Json.JsonException)
        {
            whole = null;
        }
        return whole is null or { Action: "chunk" } ? "Lo que mandaste llegó mal. Probá de nuevo." : null;
    }

    /// <summary>The actions whose text is JSON, checked field by field by the host's table.</summary>
    private static readonly HashSet<string> JsonActions = ["post", "fly", "board", "library", "region", "assist-raw", "sync", "campaign"];

    private static string? CheckDmText(LobbyDmCommand command)
    {
        if (JsonActions.Contains(command.Action))
            return null;
        var text = (command.Text ?? "").Replace("\r\n", "\n");
        var limit = command.Action == "notebook-write" ? NotebookPiece : command.Action == "draw" ? Images.ImageRequest.MaxPromptLength : MaxMessageLength;
        if (text.Length > limit)
            return $"El texto es demasiado largo (máximo {limit} caracteres).";
        if (text.Contains("```", StringComparison.Ordinal))
            return "El texto tiene caracteres que no van.";
        // The notebook is checked whole, once all its pieces arrived.
        if (command.Label is { Length: > 80 })
            return "El nombre es demasiado largo.";
        return null;
    }

    /// <summary>The players' list as everyone sees it: the remote DM is marked, and the host shows with their character.</summary>
    private string Listed(Participant p) =>
        IsDm(p) || IsCreator(p) ? $"{p.Name} (DM)" : p.Seat is null ? p.Name : $"{p.Name} ({p.Seat})";
}
