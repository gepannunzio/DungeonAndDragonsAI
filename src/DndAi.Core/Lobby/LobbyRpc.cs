using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DndAi.Core.Characters;

namespace DndAi.Core.Lobby;

/// <summary>What a player who joined from the app gets on each refresh: the same view as the web page, plus their character.</summary>
public sealed record RemoteState(LobbyView View, Character? Character);

/// <summary>
/// The requests a player's app sends to the host through the room server, and the host's answers. They mirror the web
/// page's API on <see cref="LobbyServer"/>: {"id": 1, "op": "join", ...} is answered with {"id": 1, "result": ...} or
/// {"id": 1, "error": "...", "gone": true}.
/// </summary>
public static class LobbyRpc
{
    /// <summary>How long a request for news waits for the table to change.</summary>
    public static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(20);

    /// <summary>The room server takes frames up to about 1 MB; older lines are left out of a view that would not fit.</summary>
    public const int MaxAnswerChars = 600_000;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private const string GoneError = "Tu lugar en la mesa ya no existe. Volvé a entrar.";

    /// <summary>Answers one request. Null for a request without an id, which nobody waits for.</summary>
    public static async Task<string?> HandleAsync(LobbyHost host, string request, CancellationToken cancellationToken = default)
    {
        Request? body;
        try
        {
            body = JsonSerializer.Deserialize<Request>(request, Json);
        }
        catch (JsonException)
        {
            return null;
        }
        if (body?.Id is not { } id)
            return null;
        try
        {
            return body.Op switch
            {
                "info" => Result(id, host.Info()),
                "join" => Join(id, host.Join(body.Name, body.Code, body.Seat)),
                "state" => await StateAsync(id, host, body, cancellationToken),
                "say" => Line(id, host.Say(body.Token, body.Text)),
                "roll" => Rolled(id, host.Roll(body.Token, body.Expression, body.Label, body.Mode ?? Dice.RollMode.Normal)),
                "leave" => Leave(id, host, body.Token),
                _ => Error(id, "La app de este jugador es de otra versión. Actualicen los dos a la misma."),
            };
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static string Join(int id, LobbyJoinResult result) =>
        result.Ok ? Result(id, new JoinAnswer(result.Token!)) : Error(id, result.Error);

    private static string Line(int id, LobbyResult result) =>
        result.Ok ? Result(id, new LineAnswer(result.Line)) : Error(id, result.Error, gone: result.Error == GoneError);

    private static string Rolled(int id, LobbyResult result) =>
        result.Ok ? Result(id, new RollAnswer(result.Line, result.Roll)) : Error(id, result.Error, gone: result.Error == GoneError);

    private static string Leave(int id, LobbyHost host, string? token)
    {
        host.Leave(token);
        return Result(id, new { });
    }

    private static async Task<string> StateAsync(int id, LobbyHost host, Request body, CancellationToken cancellationToken)
    {
        var view = body.Since is { } since
            ? await host.WaitAsync(body.Token, since, PollTimeout, cancellationToken)
            : host.View(body.Token);
        if (view is null)
            return Error(id, GoneError, gone: true);
        var state = new RemoteState(view, host.CharacterOf(body.Token));
        var answer = Result(id, state);
        // A long story may not fit in one frame: drop the oldest lines until it does. The host's app keeps them all.
        while (answer.Length > MaxAnswerChars && state.View.Entries.Count > 1)
        {
            state = state with { View = state.View with { Entries = state.View.Entries.Skip(state.View.Entries.Count / 2).ToList() } };
            answer = Result(id, state);
        }
        return answer;
    }

    private static string Result<T>(int id, T result) =>
        new JsonObject { ["id"] = id, ["result"] = JsonSerializer.SerializeToNode(result, Json) }.ToJsonString();

    private static string Error(int id, string? error, bool gone = false)
    {
        var answer = new JsonObject { ["id"] = id, ["error"] = error ?? "No se pudo." };
        if (gone)
            answer["gone"] = true;
        return answer.ToJsonString();
    }

    private sealed record Request(
        int? Id,
        string? Op,
        string? Token,
        string? Name,
        string? Code,
        string? Seat,
        string? Text,
        string? Expression,
        string? Label,
        long? Since,
        Dice.RollMode? Mode = null);

    private sealed record JoinAnswer(string Token);

    private sealed record LineAnswer(string? Line);

    private sealed record RollAnswer(string? Line, LobbyDiceRoll? Roll);
}

/// <summary>A table the player joined from the app. Every call can throw a <see cref="LobbyException"/> with the reason in Spanish.</summary>
public interface IRemoteLobby : IAsyncDisposable
{
    /// <summary>Raised, on any thread, when the connection to the table ends.</summary>
    event Action? Closed;

    Task<LobbyInfo> InfoAsync(CancellationToken cancellationToken = default);

    /// <summary>Takes a seat and returns the token that identifies the player from then on.</summary>
    Task<string> JoinAsync(string name, string code, string? seat, CancellationToken cancellationToken = default);

    /// <summary>The table now, or once it changes after <paramref name="since"/>.</summary>
    Task<RemoteState> StateAsync(string token, long? since, CancellationToken cancellationToken = default);

    Task SayAsync(string token, string text, CancellationToken cancellationToken = default);

    /// <summary>The host rolls; everyone at the table sees it, and it goes to the DM with this player's next message.</summary>
    Task<LobbyDiceRoll> RollAsync(string token, string expression, string? label, Dice.RollMode mode = Dice.RollMode.Normal,
        CancellationToken cancellationToken = default);

    Task LeaveAsync(string token, CancellationToken cancellationToken = default);
}

/// <summary>Connects to the table an invite points to.</summary>
public delegate Task<IRemoteLobby> RemoteLobbyConnector(string relay, string code, CancellationToken cancellationToken);

/// <summary><see cref="IRemoteLobby"/> over the room server.</summary>
public sealed class RelayRemoteLobby : IRemoteLobby
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(15);

    private readonly RelayClient _client;

    private RelayRemoteLobby(RelayClient client)
    {
        _client = client;
        _client.Closed += () => Closed?.Invoke();
    }

    public event Action? Closed;

    public static async Task<IRemoteLobby> ConnectAsync(string relay, string code, RelayConnector? connect = null, CancellationToken cancellationToken = default) =>
        new RelayRemoteLobby(await RelayClient.ConnectAsync(relay, code, connect, cancellationToken));

    public async Task<LobbyInfo> InfoAsync(CancellationToken cancellationToken = default) =>
        Read<LobbyInfo>(await _client.CallAsync(new JsonObject { ["op"] = "info" }, CallTimeout, cancellationToken));

    public async Task<string> JoinAsync(string name, string code, string? seat, CancellationToken cancellationToken = default)
    {
        var result = await _client.CallAsync(new JsonObject { ["op"] = "join", ["name"] = name, ["code"] = code, ["seat"] = seat }, CallTimeout, cancellationToken);
        return result?["token"]?.ToString() ?? throw Garbled();
    }

    public async Task<RemoteState> StateAsync(string token, long? since, CancellationToken cancellationToken = default)
    {
        var request = new JsonObject { ["op"] = "state", ["token"] = token };
        if (since is { } s)
            request["since"] = s;
        // A request for news is held by the host for up to the poll timeout.
        return Read<RemoteState>(await _client.CallAsync(request, LobbyRpc.PollTimeout + CallTimeout, cancellationToken));
    }

    public async Task SayAsync(string token, string text, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "say", ["token"] = token, ["text"] = text }, CallTimeout, cancellationToken);

    public async Task<LobbyDiceRoll> RollAsync(string token, string expression, string? label, Dice.RollMode mode = Dice.RollMode.Normal,
        CancellationToken cancellationToken = default)
    {
        var result = await _client.CallAsync(new JsonObject
        {
            ["op"] = "roll", ["token"] = token, ["expression"] = expression, ["label"] = label, ["mode"] = mode.ToString(),
        }, CallTimeout, cancellationToken);
        return Read<LobbyDiceRoll>(result?["roll"]);
    }

    public async Task LeaveAsync(string token, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "leave", ["token"] = token }, CallTimeout, cancellationToken);

    private static T Read<T>(JsonNode? result)
    {
        try
        {
            return result.Deserialize<T>(LobbyRpc.Json) ?? throw Garbled();
        }
        catch (JsonException ex)
        {
            throw new LobbyException("El anfitrión mandó algo que esta app no entiende. Actualicen los dos a la misma versión.", ex);
        }
    }

    private static LobbyException Garbled() => new("El anfitrión mandó algo que esta app no entiende. Actualicen los dos a la misma versión.");

    public ValueTask DisposeAsync() => _client.DisposeAsync();
}
