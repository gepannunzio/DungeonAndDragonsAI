using DndAi.Core.Dm;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;

namespace DndAi.Core.Speech;

/// <summary>One of Supertonic's voice styles; <paramref name="Sid"/> is its index in the model's voice table.</summary>
public sealed record SupertonicVoice(string Id, int Sid, string Name)
{
    public VoiceInfo Info => new("supertonic:" + Id, Name + " · natural", "es");
}

/// <summary>
/// Supertonic 3 (Supertone; code MIT, model OpenRAIL-M) is a neural voice that sounds far more natural than Piper and
/// reads Spanish without espeak. It runs on the player's CPU through sherpa-onnx (Apache-2.0), with no internet once
/// the model is there. The app ships only the engine; the model (about 130 MB) is downloaded the first time it speaks.
/// </summary>
public static class Supertonic
{
    /// <summary>sherpa-onnx's int8 build of the model, as a tar.bz2 release asset.</summary>
    public const string ModelUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2";

    public const int ModelSizeMb = 130;

    public const string DefaultVoiceId = "M2";

    /// <summary>The files the engine needs, by name; the archive has them in one folder.</summary>
    public static readonly IReadOnlyList<string> ModelFiles =
    [
        "duration_predictor.int8.onnx", "text_encoder.int8.onnx", "vector_estimator.int8.onnx", "vocoder.int8.onnx",
        "tts.json", "unicode_indexer.bin", "voice.bin", "LICENSE",
    ];

    /// <summary>The ten styles in the model, women first (F1-F5), then men (M1-M5). Names describe how they sound.</summary>
    public static readonly IReadOnlyList<SupertonicVoice> Voices =
    [
        new("M2", 6, "Hombre grave (M2)"),
        new("M5", 9, "Hombre muy grave (M5)"),
        new("M3", 7, "Hombre grave, suave (M3)"),
        new("M4", 8, "Hombre (M4)"),
        new("M1", 5, "Hombre, voz media (M1)"),
        new("F5", 4, "Mujer, voz grave (F5)"),
        new("F3", 2, "Mujer (F3)"),
        new("F1", 0, "Mujer (F1)"),
        new("F4", 3, "Mujer, voz aguda (F4)"),
        new("F2", 1, "Mujer, voz aguda (F2)"),
    ];

    /// <summary>The voice with that id (with or without the "supertonic:" prefix), or the default.</summary>
    public static SupertonicVoice VoiceById(string? id)
    {
        var bare = id?.StartsWith("supertonic:", StringComparison.Ordinal) == true ? id["supertonic:".Length..] : id;
        return Voices.FirstOrDefault(v => v.Id == bare) ?? Voices.First(v => v.Id == DefaultVoiceId);
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "supertonic");
}

/// <summary>Downloads the Supertonic model into a folder, once, unpacking only the files the engine needs.</summary>
public sealed class SupertonicInstaller
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public SupertonicInstaller(string root, HttpClient http)
    {
        Root = root;
        _http = http;
    }

    public string Root { get; }

    public string ModelDirectory => Path.Combine(Root, "supertonic-3");

    public bool IsReady => Supertonic.ModelFiles.All(f => File.Exists(Path.Combine(ModelDirectory, f)));

    /// <summary>Gets the model if it is missing, reporting progress in Spanish for the chat's status line.</summary>
    public async Task EnsureAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (IsReady)
            return;
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (!IsReady)
                await DownloadAsync(progress, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Unpacks while it downloads. Each file is written under a temporary name and renamed only when the whole archive
    /// arrived, so a cut download is never taken for a finished model.
    /// </summary>
    private async Task DownloadAsync(IProgress<string>? progress, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(ModelDirectory);
        var wanted = Supertonic.ModelFiles.ToHashSet();
        var written = new List<string>();
        var message = $"Bajando la voz natural (unos {Supertonic.ModelSizeMb} MB, una sola vez)...";
        progress?.Report(message);
        try
        {
            using var response = await _http.GetAsync(Supertonic.ModelUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new SpeechException($"No pude bajar la voz natural ({(int)response.StatusCode}). Revisá la conexión y probá de nuevo.");
            var total = response.Content.Headers.ContentLength;
            await using var network = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var counted = new ProgressStream(network, read =>
            {
                if (total > 0)
                    progress?.Report($"{message} {read * 100 / total}%");
            });
            // The archive is read synchronously, so it runs off the caller's thread.
            await Task.Run(() =>
            {
                using var bzip = new BZip2InputStream(counted) { IsStreamOwner = false };
                using var tar = new TarInputStream(bzip, System.Text.Encoding.UTF8) { IsStreamOwner = false };
                while (tar.GetNextEntry() is { } entry)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    // Only known names, flattened: nothing in the archive picks where a file lands.
                    var name = Path.GetFileName(entry.Name);
                    if (entry.IsDirectory || !wanted.Contains(name))
                        continue;
                    var partial = Path.Combine(ModelDirectory, name + ".part");
                    written.Add(partial);
                    using var file = File.Create(partial);
                    tar.CopyEntryContents(file);
                }
            }, cancellationToken);
            var missing = wanted.Where(f => !written.Contains(Path.Combine(ModelDirectory, f + ".part"))).ToList();
            if (missing.Count > 0)
                throw new SpeechException("La voz natural se bajó, pero le faltan archivos: " + string.Join(", ", missing) + ".");
            foreach (var partial in written)
                File.Move(partial, partial[..^".part".Length], overwrite: true);
            written.Clear();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TarException or ICSharpCode.SharpZipLib.SharpZipBaseException)
        {
            throw new SpeechException("No pude bajar la voz natural. Revisá la conexión y probá de nuevo.", ex);
        }
        finally
        {
            foreach (var partial in written)
                TryDelete(partial);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Counts the bytes read and reports every 5%-ish step (every 4 MB).</summary>
    private sealed class ProgressStream(Stream inner, Action<long> report) : Stream
    {
        private long _read;
        private long _lastReport;

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken));

        private int Count(int n)
        {
            _read += n;
            if (_read - _lastReport >= 4 << 20)
            {
                _lastReport = _read;
                report(_read);
            }
            return n;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Mono audio as floats from -1 to 1.</summary>
public sealed record SpeechAudio(float[] Samples, int SampleRate);

/// <summary>Turns text into audio with a loaded model. The app uses sherpa-onnx; tests use a fake.</summary>
public interface ISpeechSynthesizer
{
    /// <param name="speed">1 is normal; higher is faster.</param>
    SpeechAudio Synthesize(string text, int sid, float speed);
}

/// <summary>Supertonic through sherpa-onnx, loaded once. One sentence at a time: the engine is not thread-safe.</summary>
public sealed class SherpaSupertonic : ISpeechSynthesizer, IDisposable
{
    /// <summary>Flow-matching steps: more is cleaner and slower. 8 sounded clean at about 4x real time on 4 cores.</summary>
    public const int Steps = 8;

    private readonly SherpaOnnx.OfflineTts _tts;
    private readonly object _lock = new();

    public SherpaSupertonic(string modelDirectory)
    {
        var config = new SherpaOnnx.OfflineTtsConfig();
        string File(string name) => Path.Combine(modelDirectory, name);
        config.Model.Supertonic.DurationPredictor = File("duration_predictor.int8.onnx");
        config.Model.Supertonic.TextEncoder = File("text_encoder.int8.onnx");
        config.Model.Supertonic.VectorEstimator = File("vector_estimator.int8.onnx");
        config.Model.Supertonic.Vocoder = File("vocoder.int8.onnx");
        config.Model.Supertonic.TtsJson = File("tts.json");
        config.Model.Supertonic.UnicodeIndexer = File("unicode_indexer.bin");
        config.Model.Supertonic.VoiceStyle = File("voice.bin");
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        _tts = new SherpaOnnx.OfflineTts(config);
    }

    public SpeechAudio Synthesize(string text, int sid, float speed)
    {
        lock (_lock)
        {
            var options = new SherpaOnnx.OfflineTtsGenerationConfig
            {
                Sid = sid,
                Speed = speed,
                NumSteps = Steps,
                Extra = new System.Collections.Hashtable { ["lang"] = "es" },
            };
            var audio = _tts.GenerateWithConfig(text, options, null);
            try
            {
                return new SpeechAudio(audio.Samples, audio.SampleRate);
            }
            finally
            {
                audio.Dispose();
            }
        }
    }

    public void Dispose() => _tts.Dispose();
}

/// <summary>
/// Speaks with Supertonic, one paragraph at a time: while a paragraph plays, the next one is being made.
/// The model is downloaded on first use and loaded once.
/// </summary>
public sealed class SupertonicSpeaker : ISpeaker, IReportsSpeechProgress
{
    private readonly SupertonicInstaller _installer;
    private readonly Func<string, ISpeechSynthesizer> _load;
    private readonly IAudioPlayer _player;
    private readonly string _workDir;
    private Task<ISpeechSynthesizer>? _engine;

    /// <param name="load">Loads the engine from the model folder; the app passes <see cref="SherpaSupertonic"/>.</param>
    public SupertonicSpeaker(SupertonicInstaller installer, Func<string, ISpeechSynthesizer> load, IAudioPlayer player, string workDir)
    {
        _installer = installer;
        _load = load;
        _player = player;
        _workDir = workDir;
    }

    public IReadOnlyList<VoiceInfo> Voices { get; } = Supertonic.Voices.Select(v => v.Info).ToList();

    public IProgress<string>? Progress { get; set; }

    public async Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default)
    {
        var parts = SpokenText.Spanish(text).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return;
        var voice = Supertonic.VoiceById(voiceId);
        var engine = await LoadAsync(cancellationToken);
        Directory.CreateDirectory(_workDir);
        var speed = (float)Math.Clamp(rate, 0.5, 2.0);

        var files = new List<string>();
        try
        {
            var next = SynthesizeAsync(engine, voice, parts[0], speed, files, cancellationToken);
            for (var i = 0; i < parts.Length; i++)
            {
                var wav = await next;
                next = i + 1 < parts.Length ? SynthesizeAsync(engine, voice, parts[i + 1], speed, files, cancellationToken) : null!;
                await _player.PlayAsync(wav, cancellationToken);
            }
        }
        finally
        {
            foreach (var file in files)
                TryDelete(file);
        }
    }

    /// <summary>
    /// Says lines as they come: while one plays, the next is being made (one ahead). Each line may have its own voice; an unknown
    /// one is the default voice.
    /// </summary>
    public async Task SpeakLinesAsync(IAsyncEnumerable<SpeechLine> lines, double rate, Action<int>? onLine, CancellationToken cancellationToken = default)
    {
        var engine = await LoadAsync(cancellationToken);
        Directory.CreateDirectory(_workDir);
        var speed = (float)Math.Clamp(rate, 0.5, 2.0);
        var files = new List<string>();
        var ready = System.Threading.Channels.Channel.CreateBounded<(int Tag, string Wav)>(1);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var maker = Task.Run(async () =>
        {
            try
            {
                await foreach (var line in lines.WithCancellation(stop.Token))
                {
                    var voice = Supertonic.VoiceById(line.VoiceId);
                    foreach (var part in SpokenText.Spanish(line.Text).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        await ready.Writer.WriteAsync((line.Tag, await SynthesizeAsync(engine, voice, part, speed, files, stop.Token)), stop.Token);
                }
                ready.Writer.Complete();
            }
            catch (Exception ex)
            {
                ready.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);
        try
        {
            int? current = null;
            await foreach (var (tag, wav) in ready.Reader.ReadAllAsync(cancellationToken))
            {
                if (tag != current)
                {
                    current = tag;
                    onLine?.Invoke(tag);
                }
                await _player.PlayAsync(wav, cancellationToken);
            }
            await maker;
        }
        finally
        {
            stop.Cancel();
            await maker.ContinueWith(_ => { }, TaskScheduler.Default);
            lock (files)
            {
                foreach (var file in files)
                    TryDelete(file);
            }
        }
    }

    /// <summary>Downloads the model if needed and loads it once; a failed load is tried again next time.</summary>
    private async Task<ISpeechSynthesizer> LoadAsync(CancellationToken cancellationToken)
    {
        await _installer.EnsureAsync(Progress, cancellationToken);
        var engine = _engine;
        if (engine is null || engine.IsFaulted)
        {
            Progress?.Report("Cargando la voz...");
            engine = _engine = Task.Run(() => _load(_installer.ModelDirectory), CancellationToken.None);
        }
        try
        {
            return await engine.WaitAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not SpeechException)
        {
            throw new SpeechException("No pude cargar la voz natural. Probá con una voz básica en Configuración.", ex);
        }
    }

    private async Task<string> SynthesizeAsync(ISpeechSynthesizer engine, SupertonicVoice voice, string text, float speed, List<string> files,
        CancellationToken cancellationToken)
    {
        var wav = Path.Combine(_workDir, $"{Guid.NewGuid():N}.wav");
        lock (files)
            files.Add(wav);
        SpeechAudio audio;
        try
        {
            audio = await Task.Run(() => engine.Synthesize(text, voice.Sid, speed), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new SpeechException("La voz natural falló con este texto.", ex);
        }
        if (audio.Samples.Length == 0)
            throw new SpeechException("La voz natural no pudo leer este texto.");
        WaveFile.Write(wav, audio);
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

/// <summary>Writes 16-bit PCM mono WAV files, which Windows plays without codecs.</summary>
public static class WaveFile
{
    public static void Write(string path, SpeechAudio audio)
    {
        using var file = File.Create(path);
        using var writer = new BinaryWriter(file);
        var dataBytes = audio.Samples.Length * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(audio.SampleRate);
        writer.Write(audio.SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        foreach (var sample in audio.Samples)
            writer.Write((short)Math.Round(Math.Clamp(sample, -1f, 1f) * short.MaxValue));
    }
}
