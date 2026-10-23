using System.Diagnostics;
using System.Text;

namespace DndAi.Core.Dm;

public sealed record ClaudeCliRequest(string Executable, IReadOnlyList<string> Arguments, string Stdin, string WorkingDirectory);

public sealed record ClaudeCliResult(int ExitCode, string Stdout, string Stderr);

/// <summary>Runs the Claude Code CLI as a child process. Kept behind an interface so the DM can be tested without it.</summary>
public interface IClaudeCliRunner
{
    Task<ClaudeCliResult> RunAsync(ClaudeCliRequest request, CancellationToken cancellationToken = default);
}

public sealed class ClaudeCliRunner : IClaudeCliRunner
{
    /// <summary>A turn that reads several SRD sections can take a while; past this the call is abandoned.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    public async Task<ClaudeCliResult> RunAsync(ClaudeCliRequest request, CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo(request.Executable)
        {
            WorkingDirectory = request.WorkingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        foreach (var argument in request.Arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new DmModelException("No se pudo ejecutar Claude Code. Revisá que esté instalado (ver Configuración).", ex);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            // The prompt goes through stdin: Windows caps a command line at about 32K characters.
            await process.StandardInput.WriteAsync(request.Stdin.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            return new ClaudeCliResult(process.ExitCode, await stdout, await stderr);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            TryKill(process);
            throw new DmModelException("Claude Code tardó demasiado en responder. Reintentá.", retryable: true);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited.
        }
    }
}

/// <summary>Finds the <c>claude</c> executable: a configured path, then PATH, then the usual install folders.</summary>
public static class ClaudeCliLocator
{
    public static string? Find(string? configuredPath = null, Func<string, string?>? environment = null, Func<string, bool>? fileExists = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        fileExists ??= File.Exists;

        if (!string.IsNullOrWhiteSpace(configuredPath))
            return fileExists(configuredPath) ? configuredPath : null;

        var names = OperatingSystem.IsWindows() ? new[] { "claude.exe", "claude.cmd" } : new[] { "claude" };
        var folders = (environment("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        // Where the native installer and npm put it, in case PATH was not refreshed.
        if (environment("USERPROFILE") is { Length: > 0 } profile)
            folders.Add(Path.Combine(profile, ".local", "bin"));
        if (environment("HOME") is { Length: > 0 } home)
            folders.Add(Path.Combine(home, ".local", "bin"));
        if (environment("APPDATA") is { Length: > 0 } appData)
            folders.Add(Path.Combine(appData, "npm"));

        foreach (var folder in folders)
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(folder, name);
                if (fileExists(candidate))
                    return candidate;
            }
        }
        return null;
    }
}
