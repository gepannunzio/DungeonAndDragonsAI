using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DndAi.Core.Lobby;

/// <summary>A problem opening the lobby to the internet, in Spanish for the host. The lobby keeps working on the local network.</summary>
public sealed class LobbyException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Gives the lobby a public address, so players outside the host's network can join.</summary>
public interface ILobbyTunnel : IAsyncDisposable
{
    /// <summary>Raised, on any thread, when the public address stops working after it was opened.</summary>
    event Action? Dropped;

    /// <summary>Opens a public address that forwards to the lobby on this port, such as "https://palabras-al-azar.trycloudflare.com".</summary>
    Task<string> OpenAsync(int port, IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}

public delegate ILobbyTunnel LobbyTunnelFactory();

/// <summary>A long-running child process whose output arrives line by line.</summary>
public interface IBackgroundProcess : IDisposable
{
    /// <summary>Each line it writes to stdout or stderr, on any thread.</summary>
    event Action<string>? Line;

    /// <summary>Completes when the process ends.</summary>
    Task Exited { get; }

    void Kill();
}

public interface IProcessStarter
{
    IBackgroundProcess Start(string executable, IReadOnlyList<string> arguments);
}

public sealed class ProcessStarter : IProcessStarter
{
    public IBackgroundProcess Start(string executable, IReadOnlyList<string> arguments) => new Running(executable, arguments);

    private sealed class Running : IBackgroundProcess
    {
        private readonly Process _process;
        private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Running(string executable, IReadOnlyList<string> arguments)
        {
            var startInfo = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);
            _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            _process.OutputDataReceived += (_, e) => OnLine(e.Data);
            _process.ErrorDataReceived += (_, e) => OnLine(e.Data);
            _process.Exited += (_, _) => _exited.TrySetResult();
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }

        public event Action<string>? Line;

        public Task Exited => _exited.Task;

        private void OnLine(string? line)
        {
            if (line is not null)
                Line?.Invoke(line);
        }

        public void Kill()
        {
            try
            {
                if (!_process.HasExited)
                    _process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }

        public void Dispose()
        {
            Kill();
            _process.Dispose();
        }
    }
}

/// <summary>
/// cloudflared (Apache-2.0, cloudflare/cloudflared) opens a free "quick tunnel": a random https://….trycloudflare.com address
/// that forwards to the lobby, with no Cloudflare account and nothing to set up on the router. Only outgoing connections are
/// used, so the firewall does not ask. Nothing is shipped with the app: the exe is downloaded the first time.
/// </summary>
public static partial class Cloudflared
{
    public const string Version = "2026.9.1";

    public const string DownloadUrl = $"https://github.com/cloudflare/cloudflared/releases/download/{Version}/cloudflared-windows-amd64.exe";

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "cloudflared");

    [GeneratedRegex(@"https://[a-z0-9-]+\.trycloudflare\.com", RegexOptions.IgnoreCase)]
    private static partial Regex QuickTunnelUrl();

    /// <summary>The public address in a line of cloudflared's log, if the line has it.</summary>
    public static string? FindUrl(string line)
    {
        // The log also names api.trycloudflare.com, which is where it asks for the tunnel, not the tunnel itself.
        foreach (Match match in QuickTunnelUrl().Matches(line))
        {
            if (!match.Value.StartsWith("https://api.", StringComparison.OrdinalIgnoreCase))
                return match.Value.ToLowerInvariant();
        }
        return null;
    }

    /// <summary>The arguments for a quick tunnel to the lobby on this port.</summary>
    public static IReadOnlyList<string> Arguments(int port) =>
        ["tunnel", "--no-autoupdate", "--url", $"http://127.0.0.1:{port}"];
}

/// <summary>Downloads cloudflared into a folder, once.</summary>
public sealed class CloudflaredInstaller
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public CloudflaredInstaller(string root, HttpClient http)
    {
        Root = root;
        _http = http;
    }

    public string Root { get; }

    /// <summary>The version is in the name, so a newer pinned version is downloaded next to the old one.</summary>
    public string Executable => Path.Combine(Root, $"cloudflared-{Cloudflared.Version}.exe");

    public async Task EnsureAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (File.Exists(Executable))
            return;
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(Executable))
                return;
            progress?.Report("Bajando cloudflared para el link a distancia (unos 55 MB, una sola vez)...");
            Directory.CreateDirectory(Root);
            // Written under a temporary name first, so a cut download is never taken for a finished file.
            var partial = Executable + ".part";
            try
            {
                using var response = await _http.GetAsync(Cloudflared.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!response.IsSuccessStatusCode)
                    throw new LobbyException($"No pude bajar cloudflared ({(int)response.StatusCode}). Revisá la conexión y probá de nuevo.");
                await using (var file = File.Create(partial))
                    await response.Content.CopyToAsync(file, cancellationToken);
                File.Move(partial, Executable, overwrite: true);
            }
            catch (HttpRequestException ex)
            {
                throw new LobbyException("No pude bajar cloudflared. Revisá la conexión a internet y probá de nuevo.", ex);
            }
            finally
            {
                if (File.Exists(partial))
                    File.Delete(partial);
            }
        }
        finally
        {
            _lock.Release();
        }
    }
}

/// <summary>A cloudflared quick tunnel for one lobby. Disposing it closes the public address.</summary>
public sealed class CloudflareTunnel : ILobbyTunnel
{
    /// <summary>How long to wait for cloudflared to hand out the address.</summary>
    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(45);

    private readonly Func<IProgress<string>?, CancellationToken, Task<string>> _executable;
    private readonly IProcessStarter _starter;
    private readonly TimeSpan _timeout;
    private IBackgroundProcess? _process;
    private bool _closing;

    public CloudflareTunnel(CloudflaredInstaller installer, IProcessStarter starter, TimeSpan? timeout = null)
        : this(async (progress, ct) =>
        {
            await installer.EnsureAsync(progress, ct);
            return installer.Executable;
        }, starter, timeout)
    {
    }

    /// <param name="executable">Gets cloudflared ready and says where it is.</param>
    public CloudflareTunnel(Func<IProgress<string>?, CancellationToken, Task<string>> executable, IProcessStarter starter, TimeSpan? timeout = null)
    {
        _executable = executable;
        _starter = starter;
        _timeout = timeout ?? StartTimeout;
    }

    public event Action? Dropped;

    public async Task<string> OpenAsync(int port, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_process is not null)
            throw new InvalidOperationException("The tunnel is already open.");
        var executable = await _executable(progress, cancellationToken);
        progress?.Report("Abriendo el link a distancia...");

        var url = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new List<string>();
        IBackgroundProcess process;
        try
        {
            process = _starter.Start(executable, Cloudflared.Arguments(port));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            throw new LobbyException($"No pude abrir cloudflared: {ex.Message}", ex);
        }
        _process = process;
        process.Line += line =>
        {
            lock (log)
            {
                if (log.Count < 50)
                    log.Add(line);
            }
            if (Cloudflared.FindUrl(line) is { } found)
                url.TrySetResult(found);
        };

        var ended = process.Exited;
        var first = await Task.WhenAny(url.Task, ended, Task.Delay(_timeout, cancellationToken));
        if (first != url.Task)
        {
            Close();
            cancellationToken.ThrowIfCancellationRequested();
            throw new LobbyException(first == ended
                ? "cloudflared se cerró sin dar un link. Revisá la conexión a internet y probá de nuevo."
                : "Cloudflare tardó demasiado en dar el link. Probá de nuevo en un rato.");
        }
        // From here on, cloudflared ending means the link is gone.
        _ = ended.ContinueWith(_ =>
        {
            if (!_closing)
                Dropped?.Invoke();
        }, TaskScheduler.Default);
        return url.Task.Result;
    }

    private void Close()
    {
        _closing = true;
        _process?.Dispose();
        _process = null;
    }

    public ValueTask DisposeAsync()
    {
        Close();
        return ValueTask.CompletedTask;
    }
}
