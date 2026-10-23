using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DndAi.Core.Lobby;

/// <summary>A problem with the online table, in Spanish for the player.</summary>
public sealed class LobbyException(string message, Exception? inner = null, bool gone = false) : Exception(message, inner)
{
    /// <summary>The player's place at the table no longer exists (kicked, or the table closed), so trying again will not help.</summary>
    public bool Gone { get; } = gone;
}

/// <summary>One connection to the room server: whole text messages in both directions.</summary>
public interface IRelaySocket : IAsyncDisposable
{
    Task SendAsync(string text, CancellationToken cancellationToken = default);

    /// <summary>The next message, or null once the connection is closed.</summary>
    Task<string?> ReceiveAsync(CancellationToken cancellationToken = default);
}

/// <summary>Opens a connection to the room server; the app uses <see cref="WebSocketRelaySocket.ConnectAsync"/>.</summary>
public delegate Task<IRelaySocket> RelayConnector(Uri uri, CancellationToken cancellationToken);

public sealed class WebSocketRelaySocket : IRelaySocket
{
    /// <summary>Bigger messages are dropped; a view of the table is far smaller.</summary>
    public const int MaxMessageBytes = 2 * 1024 * 1024;

    private readonly ClientWebSocket _socket;
    private readonly SemaphoreSlim _sending = new(1, 1);

    private WebSocketRelaySocket(ClientWebSocket socket)
    {
        _socket = socket;
    }

    public static async Task<IRelaySocket> ConnectAsync(Uri uri, CancellationToken cancellationToken)
    {
        var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await socket.ConnectAsync(uri, timeout.Token);
            return new WebSocketRelaySocket(socket);
        }
        catch (Exception ex) when (ex is WebSocketException or HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw new LobbyException("No pude conectarme con el servidor de salas. Revisá la conexión a internet y la dirección del servidor.", ex);
        }
    }

    public async Task SendAsync(string text, CancellationToken cancellationToken = default)
    {
        await _sending.WaitAsync(cancellationToken);
        try
        {
            await _socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, cancellationToken);
        }
        catch (WebSocketException ex)
        {
            throw new LobbyException("Se cortó la conexión con el servidor de salas.", ex);
        }
        finally
        {
            _sending.Release();
        }
    }

    public async Task<string?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        try
        {
            while (true)
            {
                var result = await _socket.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                    return null;
                message.Write(buffer, 0, result.Count);
                if (message.Length > MaxMessageBytes)
                    return null;
                if (result.EndOfMessage)
                    return result.MessageType == WebSocketMessageType.Text ? Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length) : "";
            }
        }
        catch (WebSocketException)
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "chau", timeout.Token);
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
        {
        }
        _socket.Dispose();
    }
}

/// <summary>
/// Addresses on the room server (relay/worker.js). An invite is "https://server/r/CODE": the app reads the server and the
/// table's code from it, so the friends who join need no setup.
/// </summary>
public static class RelayInvite
{
    public static string Make(string relayUrl, string code) => $"{Normalize(relayUrl)}/r/{code}";

    /// <summary>The server's address as "https://name.workers.dev", or null when it is not a usable address.</summary>
    public static string? Normalize(string? relayUrl)
    {
        var text = relayUrl?.Trim() ?? "";
        if (text.Length == 0)
            return null;
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            return null;
        // Plain http only for a server on this PC, which is how it is tested.
        var local = uri.IsLoopback;
        if (uri.Scheme != Uri.UriSchemeHttps && !(local && uri.Scheme == Uri.UriSchemeHttp))
            return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>Reads an invite. A bare code works too when this app knows a server.</summary>
    public static bool TryParse(string? invite, string? knownRelay, out string relay, out string code, out string error)
    {
        relay = code = "";
        var text = invite?.Trim() ?? "";
        if (text.Length == 0)
        {
            error = "Pegá la invitación que te pasó el anfitrión.";
            return false;
        }
        var marker = text.LastIndexOf("/r/", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            if (Normalize(knownRelay) is not { } known || !IsCode(text))
            {
                error = "Esa invitación no es válida. Tiene que ser un link como https://…/r/K7QM2X.";
                return false;
            }
            relay = known;
            code = text.ToUpperInvariant();
            error = "";
            return true;
        }
        var server = Normalize(text[..marker]);
        var rest = text[(marker + 3)..].Trim('/', ' ');
        if (server is null || !IsCode(rest))
        {
            error = "Esa invitación no es válida. Tiene que ser un link como https://…/r/K7QM2X.";
            return false;
        }
        relay = server;
        code = rest.ToUpperInvariant();
        error = "";
        return true;
    }

    /// <summary>The WebSocket address of one table on the server.</summary>
    public static Uri RoomUri(string relay, string code, bool host, string? secret = null)
    {
        var builder = new UriBuilder(Normalize(relay) ?? throw new ArgumentException("Not a relay address.", nameof(relay)));
        builder.Scheme = builder.Scheme == Uri.UriSchemeHttp ? "ws" : "wss";
        builder.Path = $"/room/{Uri.EscapeDataString(code)}";
        builder.Query = host ? $"role=host&secret={Uri.EscapeDataString(secret ?? "")}" : "role=player";
        return builder.Uri;
    }

    private static bool IsCode(string text) => text.Length is >= 4 and <= 12 && text.All(char.IsAsciiLetterOrDigit);
}

/// <summary>Puts an open table on the room server, so players with the app can join from anywhere.</summary>
public interface ILobbyRelay : IAsyncDisposable
{
    /// <summary>Raised, on any thread, when the table is no longer reachable and the reconnects gave up.</summary>
    event Action? Dropped;

    /// <summary>Connects the table and returns the invite for the others ("https://…/r/K7QM2X").</summary>
    Task<string> OpenAsync(LobbyHost host, CancellationToken cancellationToken = default);
}

/// <summary>Makes a relay for the server set in Ajustes, or null when none is set.</summary>
public delegate ILobbyRelay? LobbyRelayFactory();

/// <summary>
/// The host's connection to the room server. The server passes each player's request here as {"from": id, "data": ...};
/// <see cref="LobbyRpc"/> answers it against the <see cref="LobbyHost"/> and the answer goes back as {"to": id, "data": ...}.
/// When the connection drops it reconnects with the same secret, which keeps the table's code.
/// </summary>
public sealed class RelayHost : ILobbyRelay
{
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15)];

    private readonly string _relay;
    private readonly RelayConnector _connect;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly string _secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private readonly CancellationTokenSource _stop = new();
    private IRelaySocket? _socket;
    private LobbyHost? _host;
    private Task _loop = Task.CompletedTask;

    public RelayHost(string relay, RelayConnector? connect = null, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _relay = RelayInvite.Normalize(relay) ?? throw new ArgumentException("Not a relay address.", nameof(relay));
        _connect = connect ?? WebSocketRelaySocket.ConnectAsync;
        _delay = delay ?? Task.Delay;
    }

    public event Action? Dropped;

    public async Task<string> OpenAsync(LobbyHost host, CancellationToken cancellationToken = default)
    {
        if (_host is not null)
            throw new InvalidOperationException("The relay is already open.");
        _socket = await ConnectAsync(host.Code, cancellationToken);
        _host = host;
        _loop = Task.Run(() => RunAsync(host, _stop.Token));
        return RelayInvite.Make(_relay, host.Code);
    }

    private async Task<IRelaySocket> ConnectAsync(string code, CancellationToken cancellationToken)
    {
        var socket = await _connect(RelayInvite.RoomUri(_relay, code, host: true, _secret), cancellationToken);
        await RelayClient.WaitReadyAsync(socket, cancellationToken);
        return socket;
    }

    private async Task RunAsync(LobbyHost host, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var socket = _socket!;
            string? frame;
            while ((frame = await Receive(socket, stop)) is not null)
                Handle(host, socket, frame, stop);
            if (stop.IsCancellationRequested)
                return;
            await socket.DisposeAsync();
            if (await ReconnectAsync(host.Code, stop) is not { } again)
            {
                if (!stop.IsCancellationRequested)
                    Dropped?.Invoke();
                return;
            }
            _socket = again;
        }
    }

    private static async Task<string?> Receive(IRelaySocket socket, CancellationToken stop)
    {
        try
        {
            return await socket.ReceiveAsync(stop);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private async Task<IRelaySocket?> ReconnectAsync(string code, CancellationToken stop)
    {
        foreach (var wait in Backoff)
        {
            try
            {
                await _delay(wait, stop);
                return await ConnectAsync(code, stop);
            }
            catch (LobbyException)
            {
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
        return null;
    }

    private void Handle(LobbyHost host, IRelaySocket socket, string frame, CancellationToken stop)
    {
        string? from, data;
        try
        {
            var node = JsonNode.Parse(frame);
            from = node?["from"]?.GetValue<string>();
            data = node?["data"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return;
        }
        if (from is null || data is null)
            return;
        // Each request runs on its own, since a request for news waits until the table changes.
        _ = Task.Run(async () =>
        {
            var answer = await LobbyRpc.HandleAsync(host, data, stop);
            if (answer is null || stop.IsCancellationRequested)
                return;
            try
            {
                await socket.SendAsync(new JsonObject { ["to"] = from, ["data"] = answer }.ToJsonString(), stop);
            }
            catch (Exception ex) when (ex is LobbyException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
                // The connection dropped; the player asks again once it is back.
            }
        });
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        if (_socket is { } socket)
            await socket.DisposeAsync();
        try
        {
            await _loop;
        }
        catch (OperationCanceledException)
        {
        }
    }
}

/// <summary>A player's connection to a table on the room server: requests with an id, answered by the host.</summary>
public sealed class RelayClient : IAsyncDisposable
{
    private readonly IRelaySocket _socket;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pending = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private int _nextId;
    private volatile bool _closed;

    private RelayClient(IRelaySocket socket)
    {
        _socket = socket;
        _loop = Task.Run(RunAsync);
    }

    /// <summary>Raised, on any thread, when the connection to the table ends without <see cref="DisposeAsync"/>.</summary>
    public event Action? Closed;

    public bool IsConnected => !_closed;

    public static async Task<RelayClient> ConnectAsync(string relay, string code, RelayConnector? connect = null, CancellationToken cancellationToken = default)
    {
        var socket = await (connect ?? WebSocketRelaySocket.ConnectAsync)(RelayInvite.RoomUri(relay, code, host: false), cancellationToken);
        try
        {
            await WaitReadyAsync(socket, cancellationToken);
        }
        catch
        {
            await socket.DisposeAsync();
            throw;
        }
        return new RelayClient(socket);
    }

    /// <summary>The server's first message says the connection was accepted, or why not.</summary>
    internal static async Task WaitReadyAsync(IRelaySocket socket, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        string? first;
        try
        {
            first = await socket.ReceiveAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            first = null;
        }
        JsonNode? node = null;
        try
        {
            node = first is null ? null : JsonNode.Parse(first);
        }
        catch (JsonException)
        {
        }
        if (node?["event"]?.ToString() == "ready")
            return;
        throw new LobbyException(node?["error"]?.ToString() ?? "El servidor de salas no respondió. Revisá la dirección del servidor.");
    }

    /// <summary>Sends one request to the host and waits for its answer, the "result" of a reply without "error".</summary>
    public async Task<JsonNode?> CallAsync(JsonObject request, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (_closed)
            throw Disconnected();
        var id = Interlocked.Increment(ref _nextId);
        request["id"] = id;
        var reply = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = reply;
        try
        {
            await _socket.SendAsync(request.ToJsonString(), cancellationToken);
            var answer = await reply.Task.WaitAsync(timeout, cancellationToken);
            if (answer?["error"]?.ToString() is { } error)
                throw new LobbyException(error, gone: answer["gone"]?.GetValue<bool>() == true);
            return answer?["result"];
        }
        catch (TimeoutException ex)
        {
            throw new LobbyException("El anfitrión no responde. Puede que se le haya cortado internet.", ex);
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    private async Task RunAsync()
    {
        string? frame;
        while ((frame = await ReceiveAsync()) is not null)
        {
            try
            {
                if (JsonNode.Parse(frame) is JsonObject answer && answer["id"]?.GetValue<int>() is { } id && _pending.TryGetValue(id, out var reply))
                    reply.TrySetResult(answer);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
            }
        }
        _closed = true;
        foreach (var reply in _pending.Values)
            reply.TrySetException(Disconnected());
        if (!_stop.IsCancellationRequested)
            Closed?.Invoke();
    }

    private async Task<string?> ReceiveAsync()
    {
        try
        {
            return await _socket.ReceiveAsync(_stop.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private static LobbyException Disconnected() => new("Se cortó la conexión con la mesa.");

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        await _socket.DisposeAsync();
        await _loop;
    }
}
