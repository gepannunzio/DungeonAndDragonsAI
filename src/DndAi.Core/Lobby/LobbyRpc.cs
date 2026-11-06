using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DndAi.Core.Characters;
using DndAi.Core.Dm;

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

    /// <summary>The room server drops a player's frame over 32 KB; a request is checked against this before it goes.</summary>
    public const int MaxRequestChars = 30_000;

    /// <summary>How long a player waits for Claude to make their character on the host's PC.</summary>
    public static readonly TimeSpan GenerateTimeout = TimeSpan.FromMinutes(5);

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
                "say" => Line(id, host.Say(body.Token, body.Text, body.Private ?? false, body.Whisper, body.Image)),
                "upload" => Uploaded(id, host.Upload(body.Token, body.Purpose, body.Offset ?? 0, body.Total ?? 0, body.Data)),
                "image" => Image(id, host.ImageChunk(body.Token, body.Text, body.Offset ?? 0)),
                "roll" => Rolled(id, host.Roll(body.Token, body.Expression, body.Label, body.Mode ?? Dice.RollMode.Normal, body.Private ?? false, body.RequestId)),
                "leave" => Leave(id, host, body.Token),
                "seat" => Line(id, host.ChooseSeat(body.Token, body.Seat)),
                "character" => Line(id, host.SubmitCharacter(body.Token, body.Character)),
                "generate" => Generated(id, await host.GenerateAsync(body.Token, body.Text, cancellationToken)),
                "sheet" => Line(id, host.EditSheet(body.Token, body.Sheet)),
                "move" => Line(id, host.Move(body.Token, body.Square)),
                "levelup" => Line(id, host.RequestLevelUp(body.Token, body.LevelUp)),
                "ask" => Answered(id, await host.AskAsync(body.Token, body.Topic ?? AssistantTopic.Rules, body.Text, cancellationToken)),
                "gear" => Gear(id, await host.SuggestGearAsync(body.Token, body.Text, body.Character, cancellationToken)),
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

    private static string Generated(int id, LobbyGenerated result) =>
        result.Character is { } character ? Result(id, character) : Error(id, result.Error, gone: result.Error == GoneError);

    private static string Answered(int id, LobbyAnswer result) =>
        result.Answer is { } answer ? Result(id, new AnswerText(answer)) : Error(id, result.Error, gone: result.Error == GoneError);

    private static string Image(int id, LobbyImageChunk? chunk) =>
        chunk is not null ? Result(id, chunk) : Error(id, "Esa imagen ya no está en la PC del DM.");

    private static string Uploaded(int id, LobbyUpload result) =>
        result.Ok ? Result(id, new UploadAnswer(result.Key)) : Error(id, result.Error, gone: result.Error == GoneError);

    private static string Gear(int id, LobbyGear result) =>
        result.Gear is { } gear ? Result(id, gear) : Error(id, result.Error, gone: result.Error == GoneError);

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
        Dice.RollMode? Mode = null,
        Character? Character = null,
        bool? Private = null,
        long? RequestId = null,
        SheetChange? Sheet = null,
        string? Square = null,
        AssistantTopic? Topic = null,
        LevelUpChoice? LevelUp = null,
        string? Whisper = null,
        int? Offset = null,
        string? Image = null,
        string? Purpose = null,
        int? Total = null,
        string? Data = null);

    private sealed record UploadAnswer(string? Key);

    private sealed record AnswerText(string Answer);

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

    /// <param name="toDm">At a table a person runs: only the DM reads it.</param>
    /// <param name="image">A picture this player brought with <see cref="UploadAsync"/>, to go with the line.</param>
    Task SayAsync(string token, string text, bool toDm = false, CancellationToken cancellationToken = default, string? image = null);

    /// <summary>
    /// Brings a picture from this PC to the host in pieces: "portrait" for this player's character, or "chat" to send in a
    /// line (returns its name for <see cref="SayAsync"/>).
    /// </summary>
    Task<string?> UploadAsync(string token, string purpose, byte[] picture, CancellationToken cancellationToken = default);

    /// <summary>
    /// The host rolls; everyone at the table sees it, and it goes to the DM with this player's next message. At a table a person
    /// runs, <paramref name="toDm"/> shows it only to the DM, and <paramref name="request"/> answers a roll the DM asked for.
    /// </summary>
    Task<LobbyDiceRoll> RollAsync(string token, string expression, string? label, Dice.RollMode mode = Dice.RollMode.Normal,
        bool toDm = false, long? request = null, CancellationToken cancellationToken = default);

    Task LeaveAsync(string token, CancellationToken cancellationToken = default);

    /// <summary>At a table a person runs, changes this player's own sheet; the DM sees the change in their channel.</summary>
    Task EditSheetAsync(string token, SheetChange change, CancellationToken cancellationToken = default);

    /// <summary>At a table a person runs, moves this player's token to a square ("C4") if the rules allow it.</summary>
    Task MoveAsync(string token, string square, CancellationToken cancellationToken = default);

    /// <summary>At a table a person runs, asks Claude on the host's PC about the rules or how to play the character. It can take a minute.</summary>
    Task<string> AskAsync(string token, AssistantTopic topic, string question, CancellationToken cancellationToken = default);

    /// <summary>At a table a person runs, asks the DM to go up a level.</summary>
    Task RequestLevelUpAsync(string token, LevelUpChoice? choice, CancellationToken cancellationToken = default);

    /// <summary>A whisper to another player's character at a table a person runs; the DM reads it too.</summary>
    Task WhisperAsync(string token, string text, string to, CancellationToken cancellationToken = default);

    /// <summary>A picture the DM shared (a file name the view gave), in pieces as the room server's frames allow; null when it is gone.</summary>
    Task<byte[]?> ImageAsync(string token, string key, CancellationToken cancellationToken = default);

    /// <summary>In a room, plays one of the free characters of the campaign the host opened.</summary>
    Task ChooseSeatAsync(string token, string seat, CancellationToken cancellationToken = default);

    /// <summary>In a room, sends the character this player made, for a new campaign or to join a saved one.</summary>
    Task SubmitCharacterAsync(string token, Character character, CancellationToken cancellationToken = default);

    /// <summary>In a room, has Claude make a character on the host's PC from this player's idea. It can take minutes.</summary>
    Task<Character> GenerateAsync(string token, string concept, CancellationToken cancellationToken = default);

    /// <summary>In a room, has Claude suggest equipment and spells on the host's PC for the character this player is making.</summary>
    Task<GearSuggestion> SuggestGearAsync(string token, string concept, Character draft, CancellationToken cancellationToken = default);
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

    public async Task SayAsync(string token, string text, bool toDm = false, CancellationToken cancellationToken = default, string? image = null)
    {
        var request = new JsonObject { ["op"] = "say", ["token"] = token, ["text"] = text };
        if (toDm)
            request["private"] = true;
        if (image is not null)
            request["image"] = image;
        await _client.CallAsync(request, CallTimeout, cancellationToken);
    }

    public async Task<string?> UploadAsync(string token, string purpose, byte[] picture, CancellationToken cancellationToken = default)
    {
        JsonNode? result = null;
        for (var offset = 0; offset < picture.Length; offset += LobbyHost.UploadChunkBytes)
        {
            var piece = Convert.ToBase64String(picture, offset, Math.Min(LobbyHost.UploadChunkBytes, picture.Length - offset));
            result = await _client.CallAsync(new JsonObject
            {
                ["op"] = "upload", ["token"] = token, ["purpose"] = purpose, ["offset"] = offset, ["total"] = picture.Length,
                ["data"] = piece,
            }, CallTimeout, cancellationToken);
        }
        return result?["key"]?.GetValue<string>();
    }

    public async Task<LobbyDiceRoll> RollAsync(string token, string expression, string? label, Dice.RollMode mode = Dice.RollMode.Normal,
        bool toDm = false, long? request = null, CancellationToken cancellationToken = default)
    {
        var call = new JsonObject
        {
            ["op"] = "roll", ["token"] = token, ["expression"] = expression, ["label"] = label, ["mode"] = mode.ToString(),
        };
        if (toDm)
            call["private"] = true;
        if (request is { } asked)
            call["requestId"] = asked;
        var result = await _client.CallAsync(call, CallTimeout, cancellationToken);
        return Read<LobbyDiceRoll>(result?["roll"]);
    }

    public async Task LeaveAsync(string token, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "leave", ["token"] = token }, CallTimeout, cancellationToken);

    public async Task EditSheetAsync(string token, SheetChange change, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "sheet", ["token"] = token, ["sheet"] = JsonSerializer.SerializeToNode(change, LobbyRpc.Json) },
            CallTimeout, cancellationToken);

    public async Task MoveAsync(string token, string square, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "move", ["token"] = token, ["square"] = square }, CallTimeout, cancellationToken);

    public async Task<string> AskAsync(string token, AssistantTopic topic, string question, CancellationToken cancellationToken = default) =>
        (await _client.CallAsync(new JsonObject { ["op"] = "ask", ["token"] = token, ["topic"] = topic.ToString(), ["text"] = question },
            LobbyRpc.GenerateTimeout, cancellationToken))?["answer"]?.GetValue<string>() ?? throw Garbled();

    public async Task RequestLevelUpAsync(string token, LevelUpChoice? choice, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "levelup", ["token"] = token, ["levelUp"] = JsonSerializer.SerializeToNode(choice, LobbyRpc.Json) },
            CallTimeout, cancellationToken);

    public async Task WhisperAsync(string token, string text, string to, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "say", ["token"] = token, ["text"] = text, ["whisper"] = to }, CallTimeout, cancellationToken);

    public async Task<byte[]?> ImageAsync(string token, string key, CancellationToken cancellationToken = default)
    {
        using var file = new MemoryStream();
        while (true)
        {
            JsonNode? result;
            try
            {
                result = await _client.CallAsync(new JsonObject { ["op"] = "image", ["token"] = token, ["text"] = key, ["offset"] = (int)file.Length },
                    CallTimeout, cancellationToken);
            }
            catch (LobbyException ex) when (!ex.Gone)
            {
                return null;
            }
            var chunk = Read<LobbyImageChunk>(result);
            var bytes = Convert.FromBase64String(chunk.Data);
            file.Write(bytes);
            if (bytes.Length == 0 || file.Length >= chunk.Total)
                return file.ToArray();
        }
    }

    public async Task ChooseSeatAsync(string token, string seat, CancellationToken cancellationToken = default) =>
        await _client.CallAsync(new JsonObject { ["op"] = "seat", ["token"] = token, ["seat"] = seat }, CallTimeout, cancellationToken);

    public async Task SubmitCharacterAsync(string token, Character character, CancellationToken cancellationToken = default)
    {
        var request = new JsonObject { ["op"] = "character", ["token"] = token, ["character"] = JsonSerializer.SerializeToNode(character, LobbyRpc.Json) };
        if (request.ToJsonString().Length > LobbyRpc.MaxRequestChars)
            throw new LobbyException("El personaje tiene demasiado texto para mandarlo. Acortá la historia o los rasgos.");
        await _client.CallAsync(request, CallTimeout, cancellationToken);
    }

    public async Task<Character> GenerateAsync(string token, string concept, CancellationToken cancellationToken = default) =>
        Read<Character>(await _client.CallAsync(new JsonObject { ["op"] = "generate", ["token"] = token, ["text"] = concept },
            LobbyRpc.GenerateTimeout, cancellationToken));

    public async Task<GearSuggestion> SuggestGearAsync(string token, string concept, Character draft, CancellationToken cancellationToken = default)
    {
        var request = new JsonObject
        {
            ["op"] = "gear", ["token"] = token, ["text"] = concept, ["character"] = JsonSerializer.SerializeToNode(draft, LobbyRpc.Json),
        };
        if (request.ToJsonString().Length > LobbyRpc.MaxRequestChars)
            throw new LobbyException("El personaje tiene demasiado texto para mandarlo. Acortá la historia o los rasgos.");
        return Read<GearSuggestion>(await _client.CallAsync(request, LobbyRpc.GenerateTimeout, cancellationToken));
    }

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
