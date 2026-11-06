using System.Text.Json.Serialization;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;

namespace DndAi.Core.Lobby;

/// <summary>Something waiting for the DM's approval, as the remote DM's app lists it: a sheet change or a level up.</summary>
public sealed record LobbyDmRequest(string Character, string Title, string Details)
{
    /// <summary>The same as <see cref="Details"/>, under the name the sheet changes use in the host's view.</summary>
    [JsonIgnore]
    public string Description => Details;
}

/// <summary>
/// What the participant who runs the game from their own app sees, besides the table every player sees: every line, the
/// hidden ones too (<see cref="LobbyEntry.Hidden"/>), every sheet, and what waits for the DM's approval. Only that
/// participant gets it.
/// </summary>
public sealed record LobbyDmView(
    IReadOnlyList<LobbyEntry> Entries,
    IReadOnlyList<string> Channels,
    IReadOnlyDictionary<string, Character> Characters,
    IReadOnlyList<LobbyDmRequest> SheetRequests,
    IReadOnlyList<LobbyDmRequest> LevelUps,
    IReadOnlyList<string> Seated);

/// <summary>
/// What the remote DM asks the host's app to do. <see cref="Action"/> is one of: "say" (<see cref="Text"/> to
/// <see cref="Channel"/>, null for everyone, with an optional <see cref="Image"/> the DM brought), "roll"
/// (<see cref="Expression"/>, <see cref="Label"/>, <see cref="Hidden"/>), "ask-roll" (<see cref="Kind"/> and
/// <see cref="Name"/> of a <see cref="RollAsk"/>, <see cref="Private"/>), "approve-sheet"/"reject-sheet" and
/// "approve-level"/"reject-level" (<see cref="Character"/>, and the change's <see cref="Details"/>), "notebook-read"
/// (<see cref="Section"/>), "notebook-write" (a piece of the section's text at <see cref="Offset"/> of
/// <see cref="Total"/> characters) and "assist" (<see cref="Topic"/> and the question in <see cref="Text"/>).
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
    AssistantTopic? Topic = null);

/// <summary>The host's answer to a remote DM's command: why not, or the text (a notebook section, Claude's answer) and the roll made.</summary>
public sealed record LobbyDmResult(string? Error = null, string? Text = null, LobbyDiceRoll? Roll = null, IReadOnlyList<RuleReference>? Rules = null);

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
            if (command.Image is { } image && !participant.Uploads.Contains(image))
                return new("Esa imagen no la subiste vos en esta sesión.");
            handler = DmHandler;
        }
        if (handler is null)
            return new("El anfitrión no tiene la campaña abierta ahora.");
        if (CheckDmText(command) is { } refused)
            return new(refused);
        return await handler(command, cancellationToken);
    }

    private static string? CheckDmText(LobbyDmCommand command)
    {
        var text = (command.Text ?? "").Replace("\r\n", "\n");
        var limit = command.Action == "notebook-write" ? NotebookPiece : MaxMessageLength;
        if (text.Length > limit)
            return $"El texto es demasiado largo (máximo {limit} caracteres).";
        if (text.Contains("```", StringComparison.Ordinal))
            return "El texto tiene caracteres que no van.";
        if (command.Action == "say" && text.Contains("🎲", StringComparison.Ordinal))
            return TypedRollError;
        // The notebook is checked whole, once all its pieces arrived; everything else here, as a player's line.
        if (command.Action is "say" or "assist" && text.Trim().Length > 0 && PlayerInputGuard.Check(text.Trim()) is { Allowed: false } verdict)
            return verdict.Notice;
        if (command.Label is { Length: > 80 })
            return "El nombre de la tirada es demasiado largo.";
        return null;
    }

    /// <summary>The players' list as everyone sees it: the remote DM is marked, and the host shows with their character.</summary>
    private string Listed(Participant p) =>
        IsDm(p) ? $"{p.Name} (DM)" : p.Seat is null ? p.Name : $"{p.Name} ({p.Seat})";
}
