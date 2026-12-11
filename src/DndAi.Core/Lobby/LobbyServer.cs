using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DndAi.Core.Lobby;

/// <summary>Serves a lobby to the participants' browsers.</summary>
public interface ILobbyServer : IAsyncDisposable
{
    /// <summary>The port it listens on, once started.</summary>
    int Port { get; }

    Task StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync();
}

public delegate ILobbyServer LobbyServerFactory(LobbyHost host, int port);

/// <summary>
/// A small web server on the host's PC. Participants on the same network open http://host-ip:port, join with the code, and get
/// one page with the chat, their sheet and dice. The page asks for news with a long poll, so nothing has to stay open.
/// </summary>
public sealed class LobbyServer : ILobbyServer
{
    public const int DefaultPort = 5180;

    /// <summary>How long a page's request for news waits before it is answered with no change.</summary>
    public static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(20);

    private const string TokenHeader = "X-Lobby-Token";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private readonly LobbyHost _host;
    private readonly int _requestedPort;
    private readonly IPAddress _address;
    private WebApplication? _app;

    /// <param name="address">Where to listen; every network interface by default, so other devices can reach it.</param>
    public LobbyServer(LobbyHost host, int port = DefaultPort, IPAddress? address = null)
    {
        _host = host;
        _requestedPort = port;
        _address = address ?? IPAddress.Any;
    }

    public int Port { get; private set; }

    /// <summary>Starts listening. When the port is taken it falls back to any free one.</summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _app = Build(_requestedPort);
            await _app.StartAsync(cancellationToken);
        }
        catch (IOException) when (_requestedPort != 0)
        {
            if (_app is not null)
                await _app.DisposeAsync();
            _app = Build(0);
            await _app.StartAsync(cancellationToken);
        }
        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        Port = int.Parse(address[(address.LastIndexOf(':') + 1)..].TrimEnd('/'), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task StopAsync()
    {
        if (_app is null)
            return;
        var app = _app;
        _app = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await app.StopAsync(timeout.Token);
        await app.DisposeAsync();
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    private WebApplication Build(int port)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ApplicationName = typeof(LobbyServer).Assembly.GetName().Name });
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(options =>
        {
            options.Listen(_address, port);
            options.Limits.MaxRequestBodySize = 16 * 1024;
            options.AddServerHeader = false;
        });
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next();
        });

        app.MapGet("/", async context =>
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers["Content-Security-Policy"] =
                "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; img-src 'self' data:; base-uri 'none'; form-action 'none'";
            await context.Response.WriteAsync(Page);
        });
        app.MapGet("/api/lobby", () => Results.Json(_host.Info(), Json));
        app.MapPost("/api/join", async (HttpContext context) =>
        {
            var body = await Read<JoinBody>(context);
            var result = _host.Join(body?.Name, body?.Code, body?.Seat);
            return result.Ok ? Results.Json(new { token = result.Token }, Json) : Problem(result.Error, StatusCodes.Status400BadRequest);
        });
        app.MapGet("/api/state", async (HttpContext context, long? since) =>
        {
            var token = context.Request.Headers[TokenHeader].ToString();
            var view = since is { } s
                ? await _host.WaitAsync(token, s, PollTimeout, context.RequestAborted)
                : _host.View(token);
            return view is null ? Problem("Tu lugar en la mesa ya no existe. Volvé a entrar.", StatusCodes.Status401Unauthorized) : Results.Json(view, Json);
        });
        app.MapPost("/api/say", async (HttpContext context) =>
        {
            var body = await Read<SayBody>(context);
            return Answer(_host.Say(context.Request.Headers[TokenHeader].ToString(), body?.Text));
        });
        // Starts or stops «… está escribiendo…» for the others.
        app.MapPost("/api/typing", async (HttpContext context) =>
        {
            var body = await Read<TypingBody>(context);
            return Answer(_host.Typing(context.Request.Headers[TokenHeader].ToString(), body?.On ?? false));
        });
        app.MapPost("/api/roll", async (HttpContext context) =>
        {
            var body = await Read<RollBody>(context);
            return Answer(_host.Roll(context.Request.Headers[TokenHeader].ToString(), body?.Expression, body?.Label, body?.Mode ?? Dice.RollMode.Normal));
        });
        // At a table Claude runs, a level that is due goes up with the app's suggestion (the host's app checks it and tells the DM).
        app.MapPost("/api/levelup", (HttpContext context) =>
            Answer(_host.RequestLevelUp(context.Request.Headers[TokenHeader].ToString())));
        app.MapPost("/api/leave", (HttpContext context) =>
        {
            _host.Leave(context.Request.Headers[TokenHeader].ToString());
            return Results.NoContent();
        });
        return app;
    }

    private static IResult Answer(LobbyResult result) =>
        result.Ok ? Results.Json(new { line = result.Line }, Json) : Problem(result.Error, StatusCodes.Status400BadRequest);

    private static IResult Problem(string? error, int status) => Results.Json(new { error }, Json, statusCode: status);

    private static async Task<T?> Read<T>(HttpContext context) where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(context.Request.Body, Json, context.RequestAborted);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record JoinBody(string? Name, string? Code, string? Seat);

    private sealed record SayBody(string? Text);

    private sealed record TypingBody(bool? On);

    private sealed record RollBody(string? Expression, string? Label, Dice.RollMode? Mode = null);

    private static readonly Lazy<string> PageText = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DndAi.Content.Lobby.index.html")
            ?? throw new InvalidOperationException("The lobby page is missing from the assembly.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    /// <summary>The participants' page: one self-contained HTML file.</summary>
    public static string Page => PageText.Value;

    /// <summary>
    /// The addresses other devices on the network can use to reach this PC, private networks first
    /// ("http://192.168.0.12:5180"). Falls back to localhost when the PC has no network.
    /// </summary>
    public static IReadOnlyList<string> LocalUrls(int port)
    {
        var addresses = new List<IPAddress>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                addresses.AddRange(nic.GetIPProperties().UnicastAddresses
                    .Select(a => a.Address)
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)));
            }
        }
        catch (NetworkInformationException)
        {
        }
        return OrderUrls(addresses, port);
    }

    internal static IReadOnlyList<string> OrderUrls(IEnumerable<IPAddress> addresses, int port)
    {
        var urls = addresses
            .Distinct()
            // Link-local (169.254.x.x) addresses mean the interface got no address, so nobody can reach them.
            .Where(a => a.GetAddressBytes() is not [169, 254, ..])
            .OrderBy(a => IsPrivate(a) ? 0 : 1)
            .Select(a => $"http://{a}:{port}")
            .ToList();
        return urls.Count > 0 ? urls : [$"http://localhost:{port}"];
    }

    private static bool IsPrivate(IPAddress address) => address.GetAddressBytes() switch
    {
        [10, ..] => true,
        [192, 168, ..] => true,
        [172, var b, ..] => b is >= 16 and <= 31,
        _ => false,
    };
}
