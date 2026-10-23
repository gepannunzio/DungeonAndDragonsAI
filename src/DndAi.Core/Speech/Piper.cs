using System.IO.Compression;
using DndAi.Core.Dm;

namespace DndAi.Core.Speech;

/// <summary>A Piper voice: an ONNX model and its config, downloaded from the rhasspy/piper-voices repository.</summary>
/// <param name="Path">The voice's folder in that repository, such as "es/es_AR/daniela/high".</param>
public sealed record PiperVoice(string Id, string Name, string Language, string Path, int SizeMb)
{
    public VoiceInfo Info => new("piper:" + Id, Name + " · básica", Language);

    public string ModelUrl => $"{Piper.VoicesUrl}/{Path}/{Id}.onnx";

    public string ConfigUrl => ModelUrl + ".json";
}

/// <summary>
/// Piper (MIT, rhasspy/piper) turns text into speech on the player's PC, with no internet once its files are there.
/// Nothing is shipped with the app: the engine and the voice are downloaded the first time the DM speaks.
/// Each voice has its own license, on its model card in the voices repository.
/// </summary>
public static class Piper
{
    public const string EngineUrl = "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";

    public const string VoicesUrl = "https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0";

    public const string DefaultVoiceId = "es_AR-daniela-high";

    public static readonly IReadOnlyList<PiperVoice> Voices =
    [
        new("es_AR-daniela-high", "Daniela (Argentina)", "es-AR", "es/es_AR/daniela/high", 110),
        new("es_MX-claude-high", "Claude (México)", "es-MX", "es/es_MX/claude/high", 110),
        new("es_MX-ald-medium", "Ald (México, voz grave)", "es-MX", "es/es_MX/ald/medium", 60),
        new("es_ES-davefx-medium", "Davefx (España)", "es-ES", "es/es_ES/davefx/medium", 60),
        new("es_ES-sharvard-medium", "Sharvard (España)", "es-ES", "es/es_ES/sharvard/medium", 75),
    ];

    /// <summary>The voice with that id (with or without the "piper:" prefix), or the default.</summary>
    public static PiperVoice VoiceById(string? id)
    {
        var bare = id?.StartsWith("piper:", StringComparison.Ordinal) == true ? id[6..] : id;
        return Voices.FirstOrDefault(v => v.Id == bare) ?? Voices.First(v => v.Id == DefaultVoiceId);
    }

    public static string DefaultDirectory =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "piper");
}

/// <summary>Downloads Piper and its voices into a folder, once.</summary>
public sealed class PiperInstaller
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public PiperInstaller(string root, HttpClient http)
    {
        Root = root;
        _http = http;
    }

    public string Root { get; }

    /// <summary>The release zip has a "piper" folder with piper.exe and the espeak-ng data next to it.</summary>
    public string Executable => Path.Combine(Root, "piper", "piper.exe");

    public string ModelPath(PiperVoice voice) => Path.Combine(Root, "voices", voice.Id + ".onnx");

    public bool IsReady(PiperVoice voice) => File.Exists(Executable) && File.Exists(ModelPath(voice)) && File.Exists(ModelPath(voice) + ".json");

    /// <summary>Gets whatever is missing for this voice. Reports what it is doing, in Spanish, for the chat's status line.</summary>
    public async Task EnsureAsync(PiperVoice voice, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (IsReady(voice))
            return;
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(Executable))
            {
                progress?.Report("Bajando el motor de voz (unos 20 MB, una sola vez)...");
                var zip = Path.Combine(Root, "piper.zip");
                await DownloadAsync(Piper.EngineUrl, zip, cancellationToken);
                ZipFile.ExtractToDirectory(zip, Root, overwriteFiles: true);
                File.Delete(zip);
                if (!File.Exists(Executable))
                    throw new SpeechException("El motor de voz se bajó, pero no encontré piper.exe adentro.");
            }
            var model = ModelPath(voice);
            if (!File.Exists(model) || !File.Exists(model + ".json"))
            {
                progress?.Report($"Bajando la voz {voice.Name} (unos {voice.SizeMb} MB, una sola vez)...");
                await DownloadAsync(voice.ConfigUrl, model + ".json", cancellationToken);
                await DownloadAsync(voice.ModelUrl, model, cancellationToken);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Writes to a temporary name first, so a cut download is never taken for a finished file.</summary>
    private async Task DownloadAsync(string url, string path, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var partial = path + ".part";
        try
        {
            using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new SpeechException($"No pude bajar {Path.GetFileName(path)} ({(int)response.StatusCode}). Revisá la conexión y probá de nuevo.");
            await using (var file = File.Create(partial))
                await response.Content.CopyToAsync(file, cancellationToken);
            File.Move(partial, path, overwrite: true);
        }
        catch (HttpRequestException ex)
        {
            throw new SpeechException("No pude bajar la voz del DM. Revisá la conexión y probá de nuevo.", ex);
        }
        finally
        {
            if (File.Exists(partial))
                File.Delete(partial);
        }
    }
}

/// <summary>Plays a WAV file and finishes when it ends or is cancelled. The WPF app plays through Windows; tests use a fake.</summary>
public interface IAudioPlayer
{
    Task PlayAsync(string wavPath, CancellationToken cancellationToken = default);
}

/// <summary>A problem with the voice, in Spanish for the player. It never stops the game: the text is still in the chat.</summary>
public sealed class SpeechException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Speaks with Piper, one paragraph at a time: while a paragraph plays, the next one is being made, so the DM starts
/// talking quickly even after a long reply.
/// </summary>
public sealed class PiperSpeaker : ISpeaker, IReportsSpeechProgress
{
    private readonly PiperInstaller _installer;
    private readonly IClaudeCliRunner _runner;
    private readonly IAudioPlayer _player;
    private readonly string _workDir;

    /// <param name="runner">Runs piper.exe; the same process runner the DM engine uses.</param>
    public PiperSpeaker(PiperInstaller installer, IClaudeCliRunner runner, IAudioPlayer player, string workDir)
    {
        _installer = installer;
        _runner = runner;
        _player = player;
        _workDir = workDir;
    }

    public IReadOnlyList<VoiceInfo> Voices { get; } = Piper.Voices.Select(v => v.Info).ToList();

    /// <summary>Shows what the speaker is doing when it has to wait, such as a first download.</summary>
    public IProgress<string>? Progress { get; set; }

    public async Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default)
    {
        var parts = SpokenText.Spanish(text).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return;
        var voice = Piper.VoiceById(voiceId);
        await _installer.EnsureAsync(voice, Progress, cancellationToken);
        Directory.CreateDirectory(_workDir);

        var files = new List<string>();
        try
        {
            var next = SynthesizeAsync(voice, parts[0], rate, files, cancellationToken);
            for (var i = 0; i < parts.Length; i++)
            {
                var wav = await next;
                next = i + 1 < parts.Length ? SynthesizeAsync(voice, parts[i + 1], rate, files, cancellationToken) : null!;
                await _player.PlayAsync(wav, cancellationToken);
            }
        }
        finally
        {
            foreach (var file in files)
                TryDelete(file);
        }
    }

    /// <summary>Piper reads the text from stdin and writes a WAV. A higher rate is a shorter length scale.</summary>
    private async Task<string> SynthesizeAsync(PiperVoice voice, string text, double rate, List<string> files, CancellationToken cancellationToken)
    {
        var wav = Path.Combine(_workDir, $"{Guid.NewGuid():N}.wav");
        lock (files)
            files.Add(wav);
        var lengthScale = (1 / Math.Clamp(rate, 0.5, 2.0)).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        ClaudeCliResult result;
        try
        {
            result = await _runner.RunAsync(new ClaudeCliRequest(_installer.Executable,
                ["--model", _installer.ModelPath(voice), "--output_file", wav, "--length_scale", lengthScale], text, _workDir), cancellationToken);
        }
        catch (DmModelException ex)
        {
            throw new SpeechException("No pude hacer hablar al DM: el motor de voz no arrancó.", ex);
        }
        if (result.ExitCode != 0 || !File.Exists(wav))
            throw new SpeechException("El motor de voz falló con este texto." + (result.Stderr.Length > 0 ? " " + result.Stderr.Trim().Split('\n')[^1] : ""));
        return wav;
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Still playing or locked; the temp folder is cleaned next time.
        }
    }
}
