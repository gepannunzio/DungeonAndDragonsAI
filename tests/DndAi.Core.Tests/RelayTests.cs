using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>One end of an in-memory connection: what the other side sends lands in <see cref="Inbox"/>.</summary>
internal sealed class FakeRelaySocket(Action<string> send, Action closed) : IRelaySocket
{
    private readonly Channel<string?> _inbox = Channel.CreateUnbounded<string?>();
    private int _closed;

    public bool IsClosed => _closed != 0;

    public void Deliver(string text) => _inbox.Writer.TryWrite(text);

    /// <summary>The other side hung up: the next receive returns null.</summary>
    public void HangUp() => _inbox.Writer.TryComplete();

    public Task SendAsync(string text, CancellationToken cancellationToken = default)
    {
        if (IsClosed)
            throw new LobbyException("Se cortó la conexión con el servidor de salas.");
        send(text);
        return Task.CompletedTask;
    }

    public async Task<string?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _inbox.Reader.ReadAsync(cancellationToken);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) == 0)
        {
            HangUp();
            closed();
        }
        return ValueTask.CompletedTask;
    }
}

/// <summary>Does what relay/worker.js does, in memory: one host and several players per room, frames passed between them.</summary>
internal sealed class FakeRelayServer
{
    private sealed class Room
    {
        public string? Owner;
        public FakeRelaySocket? Host;
        public readonly ConcurrentDictionary<string, FakeRelaySocket> Players = new();
    }

    private readonly ConcurrentDictionary<string, Room> _rooms = new();
    private int _next;

    public List<Uri> Connections { get; } = [];

    /// <summary>Makes connecting fail, as with no internet.</summary>
    public bool Offline { get; set; }

    public Task<IRelaySocket> Connect(Uri uri, CancellationToken cancellationToken)
    {
        lock (Connections)
            Connections.Add(uri);
        if (Offline)
            throw new LobbyException("No pude conectarme con el servidor de salas.");
        var code = uri.AbsolutePath.Split('/')[^1];
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var room = _rooms.GetOrAdd(code, _ => new Room());
        FakeRelaySocket? socket = null;
        if (query["role"] == "host")
        {
            if (room.Owner is not null && room.Owner != query["secret"])
                return Task.FromResult<IRelaySocket>(Refused("Ese código ya lo usa otra mesa."));
            room.Owner = query["secret"];
            room.Host?.HangUp();
            socket = new FakeRelaySocket(text => FromHost(room, text), () => { });
            room.Host = socket;
            socket.Deliver("""{"event":"ready"}""");
            return Task.FromResult<IRelaySocket>(socket);
        }
        if (room.Host is null || room.Host.IsClosed)
            return Task.FromResult<IRelaySocket>(Refused("No hay ninguna mesa abierta con ese código."));
        var conn = "c" + Interlocked.Increment(ref _next);
        socket = new FakeRelaySocket(
            text => room.Host?.Deliver(new JsonObject { ["from"] = conn, ["data"] = text }.ToJsonString()),
            () =>
            {
                room.Players.TryRemove(conn, out _);
                room.Host?.Deliver(new JsonObject { ["event"] = "close", ["conn"] = conn }.ToJsonString());
            });
        room.Players[conn] = socket;
        socket.Deliver("""{"event":"ready"}""");
        room.Host.Deliver(new JsonObject { ["event"] = "open", ["conn"] = conn }.ToJsonString());
        return Task.FromResult<IRelaySocket>(socket);
    }

    /// <summary>The host's connection drops (its internet, the server restarting); its players are disconnected too.</summary>
    public void DropHost(string code)
    {
        var room = _rooms[code];
        room.Host?.HangUp();
        room.Host = null;
        foreach (var player in room.Players.Values)
            player.HangUp();
        room.Players.Clear();
    }

    public int PlayerCount(string code) => _rooms.TryGetValue(code, out var room) ? room.Players.Count : 0;

    private static FakeRelaySocket Refused(string error)
    {
        var socket = new FakeRelaySocket(_ => { }, () => { });
        socket.Deliver(new JsonObject { ["error"] = error }.ToJsonString());
        socket.HangUp();
        return socket;
    }

    private static void FromHost(Room room, string text)
    {
        var frame = JsonNode.Parse(text)!;
        var to = frame["to"]?.ToString();
        var data = frame["data"]?.ToString();
        if (to is not null && data is not null && room.Players.TryGetValue(to, out var player))
            player.Deliver(data);
    }
}

public class RelayInviteTests
{
    [Theory]
    [InlineData("https://dndai-relay.ana.workers.dev", "https://dndai-relay.ana.workers.dev")]
    [InlineData("dndai-relay.ana.workers.dev/", "https://dndai-relay.ana.workers.dev")]
    [InlineData("  https://dndai-relay.ana.workers.dev/r/K7QM2X ", "https://dndai-relay.ana.workers.dev")]
    [InlineData("http://localhost:8787", "http://localhost:8787")]
    [InlineData("http://dndai-relay.ana.workers.dev", null)]
    [InlineData("ftp://x", null)]
    [InlineData("", null)]
    public void Server_addresses_are_normalized(string input, string? expected) =>
        Assert.Equal(expected, RelayInvite.Normalize(input));

    [Fact]
    public void An_invite_carries_the_server_and_the_code()
    {
        var invite = RelayInvite.Make("dndai-relay.ana.workers.dev", "K7QM2X");
        Assert.Equal("https://dndai-relay.ana.workers.dev/r/K7QM2X", invite);

        Assert.True(RelayInvite.TryParse(invite, null, out var relay, out var code, out _));
        Assert.Equal("https://dndai-relay.ana.workers.dev", relay);
        Assert.Equal("K7QM2X", code);

        Assert.True(RelayInvite.TryParse("dndai-relay.ana.workers.dev/r/k7qm2x/", null, out _, out code, out _));
        Assert.Equal("K7QM2X", code);

        // A bare code works when this app knows a server.
        Assert.True(RelayInvite.TryParse("k7qm2x", "https://mine.workers.dev", out relay, out code, out _));
        Assert.Equal(("https://mine.workers.dev", "K7QM2X"), (relay, code));
        Assert.False(RelayInvite.TryParse("k7qm2x", "", out _, out _, out var error));
        Assert.StartsWith("Esa invitación no es válida", error);
        Assert.False(RelayInvite.TryParse("https://x.dev/r/<script>", null, out _, out _, out _));
        Assert.False(RelayInvite.TryParse("  ", null, out _, out _, out error));
        Assert.StartsWith("Pegá la invitación", error);
    }

    [Fact]
    public void Rooms_are_reached_over_websockets()
    {
        Assert.Equal("wss://r.workers.dev/room/K7QM2X?role=host&secret=abc", RelayInvite.RoomUri("https://r.workers.dev", "K7QM2X", host: true, "abc").ToString());
        Assert.Equal("ws://localhost:8787/room/K7QM2X?role=player", RelayInvite.RoomUri("http://localhost:8787", "K7QM2X", host: false).ToString());
    }
}

public class RelayTests
{
    private const string Relay = "https://dndai-relay.test.workers.dev";

    private static readonly Func<TimeSpan, CancellationToken, Task> NoWait = (_, _) => Task.CompletedTask;

    private static LobbyHost Host() =>
        new("La cripta", [new LobbySeat("Bram", "Humano · Guerrero 5"), new LobbySeat("Lira", "Elfa · Pícara 5")], code: "K7QM2X");

    private static LobbySnapshot Snapshot(params string[] narration) => new(
        narration.Select(n => new LobbyEntry("dm", n)).ToList(),
        new Dictionary<string, LobbySheet>(),
        false,
        null,
        new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase) { ["Lira"] = CharacterTests.Bram() with { Name = "Lira", CurrentHitPoints = 7 } });

    private static async Task<(FakeRelayServer Server, LobbyHost Host, RelayHost Relay, string Invite)> Open()
    {
        var server = new FakeRelayServer();
        var host = Host();
        host.Publish(Snapshot("La niebla cubre el valle."));
        var relay = new RelayHost(Relay, server.Connect, NoWait);
        var invite = await relay.OpenAsync(host);
        return (server, host, relay, invite);
    }

    private static Task<IRemoteLobby> Join(FakeRelayServer server, string code = "K7QM2X") =>
        RelayRemoteLobby.ConnectAsync(Relay, code, server.Connect);

    [Fact]
    public async Task A_player_with_the_app_joins_sees_the_table_and_talks_to_the_host()
    {
        var (server, host, relay, invite) = await Open();
        Assert.Equal($"{Relay}/r/K7QM2X", invite);
        Assert.StartsWith("wss://dndai-relay.test.workers.dev/room/K7QM2X?role=host&secret=", server.Connections[0].ToString());

        await using var lobby = await Join(server);
        var info = await lobby.InfoAsync();
        Assert.Equal("La cripta", info.Title);
        Assert.Equal(["Bram", "Lira"], info.Seats.Select(s => s.Name));

        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        Assert.Equal("Ana", Assert.Single(host.Participants).Name);

        var state = await lobby.StateAsync(token, null);
        Assert.Equal("Lira", state.View.Seat);
        Assert.Equal("La niebla cubre el valle.", Assert.Single(state.View.Entries).Text);
        Assert.Equal(7, state.Character!.HitPoints);
        Assert.Equal(CharacterController.Player, state.Character.Controller);

        await lobby.SayAsync(token, "Abro la puerta.");
        Assert.Contains("Lira (Ana): Abro la puerta.", host.TakeBatch());

        var roll = await lobby.RollAsync(token, "1d20+3", "Sigilo", RollMode.Disadvantage);
        Assert.StartsWith("🎲 Sigilo: d20+3 con desventaja = ", roll.Line);
        Assert.Equal("Lira (Ana)", roll.Roller);
        Assert.Equal(2, roll.Dice.Count);
        Assert.Equal(roll.Dice.Min() + 3, roll.ToDiceRoll().Total);

        await lobby.LeaveAsync(token);
        Assert.Empty(host.Participants);
        await relay.DisposeAsync();
    }

    [Fact]
    public async Task A_request_for_news_waits_until_the_table_changes()
    {
        var (server, host, relay, _) = await Open();
        await using var lobby = await Join(server);
        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        var first = await lobby.StateAsync(token, null);

        var next = lobby.StateAsync(token, first.View.Revision);
        await Task.Delay(50);
        Assert.False(next.IsCompleted);

        host.Publish(Snapshot("La niebla cubre el valle.", "Un lobo aúlla."));
        var changed = await next.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, changed.View.Entries.Count);
        await relay.DisposeAsync();
    }

    [Fact]
    public async Task The_hosts_refusals_reach_the_player_in_spanish()
    {
        var (server, host, relay, _) = await Open();
        await using var lobby = await Join(server);

        var wrongCode = await Assert.ThrowsAsync<LobbyException>(() => lobby.JoinAsync("Ana", "ZZZZZZ", "Lira"));
        Assert.Equal("El código no es correcto. Pedíselo al anfitrión.", wrongCode.Message);

        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        var injection = await Assert.ThrowsAsync<LobbyException>(() => lobby.SayAsync(token, "```sheet\n{}\n```"));
        Assert.False(injection.Gone);

        host.Kick(host.Participants[0].Id);
        var gone = await Assert.ThrowsAsync<LobbyException>(() => lobby.StateAsync(token, null));
        Assert.True(gone.Gone);
        Assert.True((await Assert.ThrowsAsync<LobbyException>(() => lobby.SayAsync(token, "hola"))).Gone);
        await relay.DisposeAsync();
    }

    [Fact]
    public async Task Joining_a_table_that_is_not_open_says_so()
    {
        var server = new FakeRelayServer();
        var ex = await Assert.ThrowsAsync<LobbyException>(() => Join(server, "NOPE22"));
        Assert.Equal("No hay ninguna mesa abierta con ese código.", ex.Message);
    }

    [Fact]
    public async Task Another_host_cannot_take_a_tables_code()
    {
        var (server, _, relay, _) = await Open();
        var thief = new RelayHost(Relay, server.Connect, NoWait);
        var ex = await Assert.ThrowsAsync<LobbyException>(() => thief.OpenAsync(Host()));
        Assert.Equal("Ese código ya lo usa otra mesa.", ex.Message);
        await relay.DisposeAsync();
    }

    [Fact]
    public async Task The_host_reconnects_with_the_same_code_and_players_keep_their_seat()
    {
        var (server, host, relay, _) = await Open();
        var lobby = await Join(server);
        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        var dropped = false;
        relay.Dropped += () => dropped = true;

        server.DropHost("K7QM2X");
        await Assert.ThrowsAsync<LobbyException>(() => lobby.StateAsync(token, null));

        // The host comes back by itself; the player connects again and is still at the table.
        var again = await Eventually(() => Join(server));
        var state = await again.StateAsync(token, null);
        Assert.Equal("Lira", state.View.Seat);
        Assert.False(dropped);
        Assert.Equal(2, server.Connections.Count(c => c.Query.Contains("role=host")));
        await again.DisposeAsync();
        await relay.DisposeAsync();
    }

    [Fact]
    public async Task A_host_that_cannot_reconnect_is_dropped()
    {
        var (server, _, relay, _) = await Open();
        var dropped = new TaskCompletionSource();
        relay.Dropped += () => dropped.TrySetResult();

        server.Offline = true;
        server.DropHost("K7QM2X");

        await dropped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await relay.DisposeAsync();
    }

    [Fact]
    public async Task Closing_the_relay_disconnects_the_players()
    {
        var (server, _, relay, _) = await Open();
        var lobby = await Join(server);
        var closed = new TaskCompletionSource();
        lobby.Closed += () => closed.TrySetResult();

        await relay.DisposeAsync();
        server.DropHost("K7QM2X");

        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<LobbyException>(() => lobby.InfoAsync());
    }

    private static async Task<T> Eventually<T>(Func<Task<T>> attempt)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                return await attempt();
            }
            catch (LobbyException) when (i < 100)
            {
                await Task.Delay(20);
            }
        }
    }
}

public class LobbyRpcTests
{
    private static LobbyHost Host() => new("La cripta", [new LobbySeat("Lira", "Elfa")], code: "K7QM2X");

    [Fact]
    public async Task Requests_without_an_id_or_in_garbage_get_no_answer_and_unknown_ones_are_explained()
    {
        Assert.Null(await LobbyRpc.HandleAsync(Host(), "no es json"));
        Assert.Null(await LobbyRpc.HandleAsync(Host(), """{"op":"info"}"""));
        var answer = JsonNode.Parse((await LobbyRpc.HandleAsync(Host(), """{"id":4,"op":"borrar_todo"}"""))!)!;
        Assert.Equal(4, answer["id"]!.GetValue<int>());
        Assert.StartsWith("La app de este jugador es de otra versión", answer["error"]!.ToString());
    }

    [Fact]
    public async Task A_view_too_big_for_one_frame_drops_the_oldest_lines()
    {
        var host = Host();
        var token = host.Join("Ana", "K7QM2X", "Lira").Token;
        var long_ = new string('x', 10_000);
        host.Publish(new LobbySnapshot(Enumerable.Range(0, 200).Select(i => new LobbyEntry("dm", $"{i} {long_}")).ToList(),
            new Dictionary<string, LobbySheet>(), false, null));

        var answer = (await LobbyRpc.HandleAsync(host, $$"""{"id":1,"op":"state","token":"{{token}}"}"""))!;

        Assert.True(answer.Length <= LobbyRpc.MaxAnswerChars);
        var entries = JsonNode.Parse(answer)!["result"]!["view"]!["entries"]!.AsArray();
        Assert.InRange(entries.Count, 1, 199);
        Assert.StartsWith("199 ", entries[^1]!["text"]!.ToString());
    }
}

/// <summary>A table the test drives directly: each call is answered by a real <see cref="LobbyHost"/>.</summary>
internal sealed class FakeRemoteLobby(LobbyHost host) : IRemoteLobby
{
    public LobbyHost Host { get; } = host;

    public bool Broken { get; set; }

    public bool Disposed { get; private set; }

    public event Action? Closed;

    public void Close() => Closed?.Invoke();

    private void Check()
    {
        if (Broken)
            throw new LobbyException("Se cortó la conexión con la mesa.");
    }

    public Task<LobbyInfo> InfoAsync(CancellationToken cancellationToken = default)
    {
        Check();
        return Task.FromResult(Host.Info());
    }

    public Task<string> JoinAsync(string name, string code, string? seat, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.Join(name, code, seat);
        return result.Ok ? Task.FromResult(result.Token!) : throw new LobbyException(result.Error!);
    }

    public async Task<RemoteState> StateAsync(string token, long? since, CancellationToken cancellationToken = default)
    {
        Check();
        var view = since is { } s ? await Host.WaitAsync(token, s, TimeSpan.FromSeconds(20), cancellationToken) : Host.View(token);
        Check();
        return view is null ? throw new LobbyException("Tu lugar en la mesa ya no existe.", gone: true) : new RemoteState(view, Host.CharacterOf(token));
    }

    public Task SayAsync(string token, string text, bool toDm = false, CancellationToken cancellationToken = default, string? image = null)
    {
        Check();
        var result = Host.Say(token, text, toDm, image: image);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public async Task<LobbyCreationResult> CreationAsync(string token, LobbyCreationCommand command, CancellationToken cancellationToken = default)
    {
        Check();
        var sent = System.Text.Json.JsonSerializer.Deserialize<LobbyCreationCommand>(System.Text.Json.JsonSerializer.Serialize(command, LobbyRpc.Json), LobbyRpc.Json);
        var result = await Host.CreationCommandAsync(token, sent, cancellationToken);
        return result.Error is { } error ? throw new LobbyException(error, gone: error.StartsWith("Tu lugar", StringComparison.Ordinal)) : result;
    }

    public async Task<LobbyDmResult> DmAsync(string token, LobbyDmCommand command, CancellationToken cancellationToken = default)
    {
        Check();
        // Through the JSON the room server carries, as the app sends it.
        var sent = System.Text.Json.JsonSerializer.Deserialize<LobbyDmCommand>(System.Text.Json.JsonSerializer.Serialize(command, LobbyRpc.Json), LobbyRpc.Json);
        var result = await Host.DmCommandAsync(token, sent, cancellationToken);
        return result.Error is { } error ? throw new LobbyException(error, gone: error.StartsWith("Tu lugar", StringComparison.Ordinal)) : result;
    }

    public Task<string?> UploadAsync(string token, string purpose, byte[] picture, CancellationToken cancellationToken = default)
    {
        Check();
        // In pieces, as the room server carries them.
        LobbyUpload? result = null;
        for (var offset = 0; offset < picture.Length; offset += LobbyHost.UploadChunkBytes)
        {
            var piece = picture.AsSpan(offset, Math.Min(LobbyHost.UploadChunkBytes, picture.Length - offset)).ToArray();
            result = Host.Upload(token, purpose, offset, picture.Length, Convert.ToBase64String(piece));
            if (!result.Ok)
                throw new LobbyException(result.Error!);
        }
        return Task.FromResult(result?.Key);
    }

    public Task<LobbyDiceRoll> RollAsync(string token, string expression, string? label, RollMode mode = RollMode.Normal,
        bool toDm = false, long? request = null, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.Roll(token, expression, label, mode, toDm, request);
        return result.Ok ? Task.FromResult(result.Roll!) : throw new LobbyException(result.Error!);
    }

    public Task LeaveAsync(string token, CancellationToken cancellationToken = default)
    {
        Check();
        Host.Leave(token);
        return Task.CompletedTask;
    }

    public Task EditSheetAsync(string token, SheetChange change, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.EditSheet(token, change);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public Task MoveAsync(string token, string square, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.Move(token, square);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public async Task<string> AskAsync(string token, AssistantTopic topic, string question, CancellationToken cancellationToken = default)
    {
        Check();
        var result = await Host.AskAsync(token, topic, question, cancellationToken);
        return result.Answer ?? throw new LobbyException(result.Error!);
    }

    public Task RequestLevelUpAsync(string token, LevelUpChoice? choice, CancellationToken cancellationToken = default)
    {
        Check();
        // Through JSON, as the relay carries it.
        var sent = choice is null ? null : System.Text.Json.JsonSerializer.Deserialize<LevelUpChoice>(System.Text.Json.JsonSerializer.Serialize(choice, LobbyRpc.Json), LobbyRpc.Json);
        var result = Host.RequestLevelUp(token, sent);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public Task WhisperAsync(string token, string text, string to, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.Say(token, text, whisperTo: to);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    /// <summary>Every "writing" signal the app sent, in order.</summary>
    public List<(bool On, string? Channel)> TypingSent { get; } = [];

    public Task TypingAsync(string token, bool on, string? channel = null, CancellationToken cancellationToken = default)
    {
        Check();
        TypingSent.Add((on, channel));
        var result = Host.Typing(token, on, channel);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public Task<byte[]?> ImageAsync(string token, string key, CancellationToken cancellationToken = default)
    {
        Check();
        // In pieces, as the room server carries them.
        using var file = new MemoryStream();
        while (Host.ImageChunk(token, key, (int)file.Length) is { } chunk)
        {
            var bytes = Convert.FromBase64String(chunk.Data);
            file.Write(bytes);
            if (bytes.Length == 0 || file.Length >= chunk.Total)
                return Task.FromResult<byte[]?>(file.ToArray());
        }
        return Task.FromResult<byte[]?>(null);
    }

    public Task ChooseSeatAsync(string token, string seat, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.ChooseSeat(token, seat);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public Task SubmitCharacterAsync(string token, Character character, CancellationToken cancellationToken = default)
    {
        Check();
        var result = Host.SubmitCharacter(token, character);
        return result.Ok ? Task.CompletedTask : throw new LobbyException(result.Error!);
    }

    public async Task<Character> GenerateAsync(string token, string concept, CancellationToken cancellationToken = default)
    {
        Check();
        var result = await Host.GenerateAsync(token, concept, cancellationToken);
        return result.Character ?? throw new LobbyException(result.Error!);
    }

    public async Task<GearSuggestion> SuggestGearAsync(string token, string concept, Character draft, CancellationToken cancellationToken = default)
    {
        Check();
        var result = await Host.SuggestGearAsync(token, concept, draft, cancellationToken);
        return result.Gear ?? throw new LobbyException(result.Error!);
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

public class RemoteTableTests
{
    private static LobbyHost NewHost()
    {
        var host = new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa · Pícara 5")], code: "K7QM2X");
        host.Publish(Snapshot("La niebla cubre el valle."));
        return host;
    }

    private static LobbySnapshot Snapshot(params string[] narration) => new(
        narration.Select(n => new LobbyEntry("dm", n)).ToList(), new Dictionary<string, LobbySheet>(), false, null,
        new Dictionary<string, Character> { ["Lira"] = CharacterTests.Bram() with { Name = "Lira", CurrentHitPoints = 9 } });

    private static async Task<(RemoteTableViewModel Table, FakeRemoteLobby Lobby, List<FakeRemoteLobby> Reconnects)> Table(
        LobbyHost? host = null, Func<FakeRemoteLobby>? reconnect = null)
    {
        var lobby = new FakeRemoteLobby(host ?? NewHost());
        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        var first = await lobby.StateAsync(token, null);
        var reconnects = new List<FakeRemoteLobby>();
        var table = new RemoteTableViewModel(lobby, token, first, _ =>
        {
            var fresh = reconnect?.Invoke() ?? throw new LobbyException("Sin internet.");
            reconnects.Add(fresh);
            return Task.FromResult<IRemoteLobby>(fresh);
        }, delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        return (table, lobby, reconnects);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 250 && !condition(); i++)
            await Task.Delay(20);
        Assert.True(condition());
    }

    [Fact]
    public async Task The_table_shows_the_hosts_chat_and_this_players_sheet()
    {
        var (table, lobby, _) = await Table();

        Assert.Equal("La cripta", table.Title);
        Assert.Equal("Lira", table.Seat);
        Assert.Equal("Qué hace Lira", table.InputPrompt);
        Assert.Equal(new ChatEntry(ChatAuthor.DungeonMaster, "La niebla cubre el valle."), Assert.Single(table.Entries));
        Assert.Equal(9, table.Sheet!.HitPoints);
        Assert.Equal("Anfitrión · Ana (Lira)", table.Players);

        table.Start();
        var sheet = table.Sheet;
        lobby.Host.Publish(Snapshot("La niebla cubre el valle.", "Un lobo aúlla.") with
        {
            Characters = new Dictionary<string, Character> { ["Lira"] = CharacterTests.Bram() with { Name = "Lira", CurrentHitPoints = 4 } },
        });
        await Until(() => table.Entries.Count == 2);
        Assert.Equal("Un lobo aúlla.", table.Entries[1].Text);
        Assert.Same(sheet, table.Sheet);
        Assert.Equal(4, table.Sheet!.HitPoints);
        await table.DisposeAsync();
    }

    [Fact]
    public async Task The_joined_player_sees_the_board_and_moves_only_their_character_on_its_turn()
    {
        var host = NewHost();
        var (table, lobby, _) = await Table(host);
        Assert.False(table.Board.IsActive);
        var state = new BoardState
        {
            Width = 6, Height = 5, Turn = "lira",
            Terrain = new Dictionary<GridPos, TerrainKind> { [new GridPos(3, 2)] = TerrainKind.Wall },
            Tokens =
            [
                new BoardToken { Id = "lira", Name = "Lira", Side = TokenSide.Party, Pos = new GridPos(1, 1), Speed = 30 },
                new BoardToken { Id = "bram", Name = "Bram", Side = TokenSide.Party, Pos = new GridPos(0, 0) },
                new BoardToken { Id = "goblin 1", Name = "Goblin 1", Side = TokenSide.Enemy, Pos = new GridPos(4, 4) },
            ],
        };
        table.Start();
        host.Publish(Snapshot("La niebla cubre el valle.") with { Board = LobbyBoard.From(state) });
        await Until(() => table.Board.IsActive);

        var lira = table.Board.Tokens.Single(t => t.Name == "Lira");
        Assert.True(lira.CanMove);
        Assert.False(table.Board.Tokens.Single(t => t.Name == "Bram").IsPlayers);
        Assert.False(table.Board.TryMove(lira, 3, 2));
        Assert.True(table.Board.TryMove(lira, 2, 3));
        Assert.Equal("🗺 Lira: B2 → C4 (10 pies)", table.Input);

        // Another change at the table does not undo the drag; the DM thinking locks the board.
        host.Publish(Snapshot("La niebla cubre el valle.", "Un lobo aúlla.") with { Board = LobbyBoard.From(state), DmBusy = true });
        await Until(() => table.Entries.Count == 2);
        Assert.Equal(new GridPos(2, 3), table.Board.Tokens.Single(t => t.Name == "Lira").Pos);
        Assert.False(table.Board.Tokens.Single(t => t.Name == "Lira").CanMove);

        await table.SendCommand.ExecuteAsync(null);
        Assert.Contains("Lira (Ana): 🗺 Lira: B2 → C4 (10 pies)", host.TakeBatch());

        host.Publish(Snapshot("La niebla cubre el valle.", "Un lobo aúlla.", "Fin del combate."));
        await Until(() => !table.Board.IsActive);
        await table.DisposeAsync();
    }

    [Fact]
    public async Task Messages_and_rolls_go_to_the_host()
    {
        var (table, lobby, _) = await Table();

        Assert.False(table.SendCommand.CanExecute(null));
        await table.RollFromSheetCommand.ExecuteAsync(table.Sheet!.Skills[0]);
        // The click only sets the tray up; «Tirar» rolls.
        Assert.Null(table.Dice.LastResult);
        Assert.Equal(table.Sheet.Skills[0].Label, table.Dice.Label);
        await table.Dice.RollCommand.ExecuteAsync(null);
        Assert.StartsWith("🎲 ", table.Dice.LastResult);
        // The roll is the host's: it is not put in the box, where it could be changed.
        Assert.Equal("", table.Input);
        // The same tray as the host's: two d20 with advantage is not a thing, one d20 is.
        Assert.False(table.Dice.AllowsManual);
        table.Dice.Mode = table.Dice.ModeOptions[1];
        await table.Dice.RollCommand.ExecuteAsync(null);
        Assert.Equal(2, lobby.Host.Rolls.Count);
        Assert.Equal(RollMode.Advantage, lobby.Host.Rolls[^1].Mode);
        Assert.Equal(2, lobby.Host.Rolls[^1].Dice.Count);
        Assert.Equal(lobby.Host.Rolls[^1].Dice.Max().ToString(), table.Dice.Face);
        Assert.All(lobby.Host.Rolls, r => Assert.Equal("Lira (Ana)", r.Roller));

        table.Start();
        await Until(() => table.HasPendingRolls && table.PendingRolls.Count == 2);
        table.Input = "Me escondo detrás del carro.";
        await table.SendCommand.ExecuteAsync(null);
        Assert.Equal("", table.Input);
        var batch = lobby.Host.TakeBatch();
        Assert.Contains("Lira (Ana): Me escondo detrás del carro.\n🎲 ", batch);
        Assert.Equal(3, batch!.Split('\n').Count(l => l.Length > 0 && !l.StartsWith('[')));

        table.Input = "🎲 d20 = 20";
        await table.SendCommand.ExecuteAsync(null);
        Assert.Equal(LobbyHost.TypedRollError, table.Notice);
        await table.DisposeAsync();

        table.Input = "```board\n{}\n```";
        await table.SendCommand.ExecuteAsync(null);
        Assert.NotNull(table.Notice);
        Assert.Equal("```board\n{}\n```", table.Input);
    }

    [Fact]
    public async Task Being_kicked_or_the_lobby_closing_ends_the_table()
    {
        var (table, lobby, _) = await Table();
        table.Start();

        lobby.Host.Kick(lobby.Host.Participants[0].Id);

        await Until(() => table.IsEnded);
        Assert.StartsWith("Ya no estás en la mesa", table.Notice);
        Assert.False(table.SendCommand.CanExecute(null));

        var (closing, other, _) = await Table();
        closing.Start();
        other.Host.Close();
        await Until(() => closing.IsEnded);
        Assert.NotNull(closing.Notice);
    }

    [Fact]
    public async Task A_dropped_connection_reconnects_and_keeps_the_seat()
    {
        var host = NewHost();
        var (table, lobby, reconnects) = await Table(host, () => new FakeRemoteLobby(host));
        table.Start();

        lobby.Broken = true;
        host.Publish(Snapshot("La niebla cubre el valle.", "Llueve."));

        await Until(() => table.Entries.Count == 2);
        Assert.Single(reconnects);
        Assert.True(lobby.Disposed);
        Assert.Null(table.Notice);
        await table.DisposeAsync();
    }

    [Fact]
    public async Task Giving_up_on_the_connection_says_how_to_come_back()
    {
        var (table, lobby, _) = await Table();
        table.Start();

        lobby.Broken = true;
        lobby.Host.Publish(Snapshot("Llueve."));

        await Until(() => table.IsEnded);
        Assert.StartsWith("Se perdió la conexión con la mesa", table.Notice);
    }

    [Fact]
    public async Task Leaving_gives_the_character_back()
    {
        var (table, lobby, _) = await Table();
        var left = false;
        table.Left += () => left = true;

        await table.LeaveCommand.ExecuteAsync(null);

        Assert.True(left);
        Assert.Empty(lobby.Host.Participants);
        Assert.True(lobby.Disposed);
    }
}

public class JoinGameTests
{
    private static (JoinGameViewModel Join, InMemorySettingsStore Settings, List<(string Relay, string Code)> Calls, LobbyHost Host) Page(AppSettings? saved = null)
    {
        var host = new LobbyHost("La cripta", [new LobbySeat("Bram", "Humano"), new LobbySeat("Lira", "Elfa")], code: "K7QM2X");
        var settings = new InMemorySettingsStore { Current = saved ?? new AppSettings() };
        var calls = new List<(string, string)>();
        var join = new JoinGameViewModel((relay, code, _) =>
        {
            calls.Add((relay, code));
            return Task.FromResult<IRemoteLobby>(new FakeRemoteLobby(host));
        }, settings);
        return (join, settings, calls, host);
    }

    [Fact]
    public async Task Pasting_the_invite_finds_the_table_and_its_characters()
    {
        var (join, _, calls, host) = Page();
        host.Join("Caro", "K7QM2X", "Bram");
        Assert.False(join.FindCommand.CanExecute(null));

        join.Invite = "https://dndai-relay.ana.workers.dev/r/K7QM2X";
        await join.FindCommand.ExecuteAsync(null);

        Assert.Equal(("https://dndai-relay.ana.workers.dev", "K7QM2X"), Assert.Single(calls));
        Assert.Equal("La cripta", join.TableTitle);
        Assert.Equal(["Bram", "Lira"], join.Seats.Select(s => s.Name));
        Assert.Equal("Humano · lo juega Caro", join.Seats[0].Detail);
        Assert.Equal("Lira", join.SelectedSeat!.Name);
        Assert.False(join.JoinCommand.CanExecute(null));
    }

    [Fact]
    public async Task Joining_opens_the_table_and_remembers_the_name_and_invite()
    {
        var (join, settings, _, host) = Page();
        RemoteTableViewModel? table = null;
        join.Joined += t => table = t;
        join.Invite = "https://dndai-relay.ana.workers.dev/r/K7QM2X";
        await join.FindCommand.ExecuteAsync(null);
        join.Name = "Ana";

        await join.JoinCommand.ExecuteAsync(null);

        Assert.NotNull(table);
        Assert.Equal("Bram", table!.Seat);
        Assert.Equal("Ana", Assert.Single(host.Participants).Name);
        Assert.Equal("Ana", settings.Current.PlayerName);
        Assert.Equal("https://dndai-relay.ana.workers.dev/r/K7QM2X", settings.Current.LastInvite);

        var (again, _, _, _) = Page(settings.Current);
        Assert.Equal("Ana", again.Name);
        Assert.Equal("https://dndai-relay.ana.workers.dev/r/K7QM2X", again.Invite);
    }

    [Fact]
    public async Task Problems_are_explained()
    {
        var (join, _, calls, host) = Page();
        join.Invite = "hola";
        await join.FindCommand.ExecuteAsync(null);
        Assert.StartsWith("Esa invitación no es válida", join.Error);
        Assert.Empty(calls);

        join.Invite = "https://dndai-relay.ana.workers.dev/r/K7QM2X";
        await join.FindCommand.ExecuteAsync(null);
        host.Join("Caro", "K7QM2X", "Lira");
        join.Name = "Caro";
        await join.JoinCommand.ExecuteAsync(null);
        Assert.Equal("Ya hay alguien con ese nombre en la mesa.", join.Error);

        var offline = new JoinGameViewModel((_, _, _) => throw new LobbyException("No pude conectarme con el servidor de salas."), new InMemorySettingsStore())
        {
            Invite = "https://x.workers.dev/r/K7QM2X",
        };
        await offline.FindCommand.ExecuteAsync(null);
        Assert.Equal("No pude conectarme con el servidor de salas.", offline.Error);
        Assert.False(offline.IsFound);
    }
}

/// <summary>Stands in for the room server on the host's side.</summary>
internal sealed class FakeLobbyRelay : ILobbyRelay
{
    public LobbyException? FailWith { get; set; }

    public LobbyHost? Opened { get; private set; }

    public bool Disposed { get; private set; }

    public event Action? Dropped;

    public void Drop() => Dropped?.Invoke();

    public Task<string> OpenAsync(LobbyHost host, CancellationToken cancellationToken = default)
    {
        if (FailWith is not null)
            throw FailWith;
        Opened = host;
        return Task.FromResult(RelayInvite.Make("https://dndai-relay.ana.workers.dev", host.Code));
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

public class LobbyOnlineTests
{
    private static LobbyViewModel Lobby(Func<ILobbyRelay?>? relays) =>
        new(_ => new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa")], code: "K7QM2X"), (_, _) => new FakeLobbyServer(),
            urls: _ => ["http://192.168.0.12:5180"], relays: relays is null ? null : () => relays());

    [Fact]
    public async Task Opening_online_gives_an_invite_and_no_local_address()
    {
        var relay = new FakeLobbyRelay();
        var lobby = Lobby(() => relay);
        Assert.True(lobby.CanShareOnline);
        lobby.IsOnlineMode = true;

        await lobby.OpenCommand.ExecuteAsync(null);

        Assert.True(lobby.IsOpen);
        Assert.Same(lobby.Host, relay.Opened);
        Assert.Equal("https://dndai-relay.ana.workers.dev/r/K7QM2X", lobby.OnlineLink);
        Assert.Equal("", lobby.Link);
        Assert.True(lobby.ShowOnline);
        Assert.False(lobby.ShowLan);
        Assert.False(lobby.GoOnlineCommand.CanExecute(null));

        await lobby.CloseCommand.ExecuteAsync(null);
        Assert.True(relay.Disposed);
        Assert.False(lobby.IsOnline);
    }

    [Fact]
    public async Task Opening_on_the_local_network_does_not_touch_the_room_server()
    {
        var relay = new FakeLobbyRelay();
        var lobby = Lobby(() => relay);

        await lobby.OpenCommand.ExecuteAsync(null);

        Assert.Null(relay.Opened);
        Assert.Equal("http://192.168.0.12:5180/?c=K7QM2X", lobby.Link);
        Assert.True(lobby.ShowLan);
        Assert.False(lobby.ShowOnline);
        Assert.False(lobby.GoOnlineCommand.CanExecute(null));
    }

    [Fact]
    public async Task Without_a_server_in_settings_the_table_stays_closed_and_says_where_to_set_it()
    {
        var lobby = Lobby(() => null);
        lobby.IsOnlineMode = true;

        await lobby.OpenCommand.ExecuteAsync(null);

        Assert.False(lobby.IsOpen);
        Assert.True(lobby.IsPanelOpen);
        Assert.Contains("Falta el servidor de salas", lobby.Error);
        Assert.False(Lobby(null).CanShareOnline);
    }

    [Fact]
    public async Task A_dropped_or_failed_connection_is_explained()
    {
        var relay = new FakeLobbyRelay();
        var lobby = Lobby(() => relay);
        lobby.IsOnlineMode = true;
        await lobby.OpenCommand.ExecuteAsync(null);

        relay.Drop();
        Assert.False(lobby.IsOnline);
        Assert.True(lobby.IsOpen);
        Assert.StartsWith("Se cortó la conexión con el servidor de salas", lobby.OnlineStatus);

        // Reconnecting gets a new invite while the table stays as it was.
        var host = lobby.Host;
        relay = new FakeLobbyRelay();
        Assert.True(lobby.GoOnlineCommand.CanExecute(null));
        await lobby.GoOnlineCommand.ExecuteAsync(null);
        Assert.Same(host, relay.Opened);
        Assert.True(lobby.IsOnline);

        var failing = new FakeLobbyRelay { FailWith = new LobbyException("Ese código ya lo usa otra mesa.") };
        var other = Lobby(() => failing);
        other.IsOnlineMode = true;
        await other.OpenCommand.ExecuteAsync(null);
        Assert.Equal("No pude abrir la mesa a distancia. Ese código ya lo usa otra mesa.", other.Error);
        Assert.True(failing.Disposed);
        Assert.False(other.IsOpen);
        Assert.Null(other.Host);
    }

    [Fact]
    public void Old_settings_without_the_server_still_load()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dndai-settings-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{ "Engine": "ClaudeCode", "Theme": "pergamino" }""");
        try
        {
            var settings = new JsonSettingsStore(path).Load();
            Assert.Equal("", settings.RelayUrl);
            Assert.Equal("", settings.PlayerName);
            Assert.Equal("", settings.LastInvite);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_main_window_opens_the_join_page_and_the_table()
    {
        var settings = new InMemorySettingsStore();
        var host = new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa")], code: "K7QM2X");
        var main = new MainViewModel(new InMemoryCampaignStore(), new CampaignFactory(TestData.Content, settings, RulesFolders.Under("data")), settings,
            new ApiKeyProvider(settings, new ReverseProtector(), () => null), new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude",
            remoteLobbies: (_, _, _) => Task.FromResult<IRemoteLobby>(new FakeRemoteLobby(host)));

        main.JoinGameCommand.Execute(null);

        var join = Assert.IsType<JoinGameViewModel>(main.CurrentPage);
        join.Invite = "https://x.workers.dev/r/K7QM2X";
        join.FindCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        join.Name = "Ana";
        join.JoinCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var table = Assert.IsType<RemoteTableViewModel>(main.CurrentPage);

        main.GoHomeCommand.Execute(null);

        Assert.Null(main.CurrentPage);
        Assert.Empty(host.Participants);
        Assert.True(table.IsEnded);
    }
}

public class RemoteDiceTrayTests
{
    [Fact]
    public async Task A_tray_that_rolls_on_the_host_lands_on_its_answer_or_says_why_not()
    {
        var results = new List<string>();
        var answer = new DiceRoll(new DiceExpression(1, 20, 4), [11], [11]);
        var tray = new DiceTrayViewModel(new DiceRoller(_ => 2), results.Add, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(answer));

        await tray.RollForAsync("Lira, Sigilo", new DiceExpression(1, 20, 4));

        Assert.Equal("11", tray.Face);
        Assert.Equal("🎲 Lira, Sigilo: d20+4 = 15 (11+4)", tray.LastResult);
        Assert.Single(results);
        tray.ManualResult = "12";
        Assert.False(tray.UseManualResultCommand.CanExecute(null));

        var failing = new DiceTrayViewModel(new DiceRoller(_ => 2), results.Add, _ => Task.CompletedTask,
            (_, _, _) => Task.FromException<DiceRoll>(new LobbyException("Se cortó la conexión con la mesa.")));
        await failing.RollCommand.ExecuteAsync(null);
        Assert.Equal("Se cortó la conexión con la mesa.", failing.Error);
        Assert.Null(failing.LastResult);
        Assert.False(failing.IsRolling);
    }
}
