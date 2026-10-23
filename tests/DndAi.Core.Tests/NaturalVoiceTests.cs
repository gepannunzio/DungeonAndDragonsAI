using System.Net;
using System.Text;
using System.Text.Json;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;

namespace DndAi.Core.Tests;

/// <summary>The natural voices (Supertonic): spoken Spanish, downloading the model once, speaking, and picking the engine.</summary>
public sealed class NaturalVoiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-natural-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Theory]
    [InlineData("Tirá 1d20+5 contra CA 15.", "Tirá un dado de veinte más cinco contra clase de armadura quince.")]
    [InlineData("El orco hace 2d6 - 1 de daño y te quedan 12 PG.", "El orco hace dos dados de seis menos uno de daño y te quedan doce puntos de golpe.")]
    [InlineData("Tirá d20, CD 13.", "Tirá un dado de veinte, clase de dificultad trece.")]
    [InlineData("Ganás 150 po y 1.200 PX.", "Ganás ciento cincuenta monedas de oro y mil doscientos puntos de experiencia.")]
    [InlineData("Tenés +3 a atacar y -1 a Sigilo.", "Tenés más tres a atacar y menos uno a Sigilo.")]
    [InlineData("Te queda 1 flecha de 21. Nivel 1.", "Te queda un flecha de veintiuno. Nivel uno.")]
    [InlineData("21 goblins, 31 ratas, 100 monedas, 101 velas.", "veintiún goblins, treinta y un ratas, cien monedas, ciento un velas.")]
    [InlineData("Un 50% de probabilidad.", "Un cincuenta por ciento de probabilidad.")]
    [InlineData("En 1492 llegaron 2500 enanos y 3,5 kilos de oro.", "En mil cuatrocientos noventa y dos llegaron dos mil quinientos enanos y 3,5 kilos de oro.")]
    [InlineData("Cadena\r\nde texto", "Cadena\nde texto")]
    [InlineData("El Capitán y la PGA no cambian, ni d20s raros como Dd20x.", "El Capitán y la PGA no cambian, ni d20s raros como Dd20x.")]
    public void Dice_abbreviations_and_numbers_are_spoken_in_Spanish(string text, string spoken) =>
        Assert.Equal(spoken, SpokenText.Spanish(text));

    [Theory]
    [InlineData(0, "cero")]
    [InlineData(16, "dieciséis")]
    [InlineData(22, "veintidós")]
    [InlineData(99, "noventa y nueve")]
    [InlineData(500, "quinientos")]
    [InlineData(1000, "mil")]
    [InlineData(2001, "dos mil uno")]
    [InlineData(21000, "veintiún mil")]
    [InlineData(1_000_000, "un millón")]
    [InlineData(3_400_000, "tres millones cuatrocientos mil")]
    public void Numbers_become_words(long n, string words) => Assert.Equal(words, SpokenText.Words(n));

    [Fact]
    public async Task The_model_is_downloaded_once_and_only_its_files_are_unpacked()
    {
        var http = new FakeModelHttp(ModelArchive(Supertonic.ModelFiles, extra: ["../escape.txt", "folder/README.md"]));
        var installer = new SupertonicInstaller(_root, new HttpClient(http));
        var messages = new List<string>();

        await installer.EnsureAsync(new SyncProgress(messages.Add));
        await installer.EnsureAsync();

        Assert.True(installer.IsReady);
        Assert.Equal([Supertonic.ModelUrl], http.Requests);
        Assert.StartsWith("Bajando la voz natural (unos 130 MB", messages[0]);
        Assert.Equal("voice.bin", File.ReadAllText(Path.Combine(installer.ModelDirectory, "voice.bin")));
        Assert.Equal(Supertonic.ModelFiles.Order(), Directory.GetFiles(installer.ModelDirectory).Select(Path.GetFileName).Order());
        Assert.False(File.Exists(Path.Combine(_root, "escape.txt")));
    }

    [Fact]
    public async Task A_bad_or_cut_download_leaves_nothing_behind()
    {
        var incomplete = new SupertonicInstaller(_root, new HttpClient(new FakeModelHttp(ModelArchive(Supertonic.ModelFiles.Skip(1)))));
        var error = await Assert.ThrowsAsync<SpeechException>(() => incomplete.EnsureAsync());
        Assert.Contains("duration_predictor.int8.onnx", error.Message);
        Assert.Empty(Directory.GetFiles(incomplete.ModelDirectory));

        var cut = ModelArchive(Supertonic.ModelFiles);
        var broken = new SupertonicInstaller(_root, new HttpClient(new FakeModelHttp(cut[..(cut.Length / 2)])));
        await Assert.ThrowsAsync<SpeechException>(() => broken.EnsureAsync());
        Assert.False(broken.IsReady);
        Assert.Empty(Directory.GetFiles(broken.ModelDirectory));

        var missing = new SupertonicInstaller(_root, new HttpClient(new FakeModelHttp(null)));
        error = await Assert.ThrowsAsync<SpeechException>(() => missing.EnsureAsync());
        Assert.Contains("404", error.Message);
    }

    [Fact]
    public async Task Supertonic_speaks_paragraph_by_paragraph_with_the_chosen_voice_and_speed()
    {
        var installer = new SupertonicInstaller(_root, new HttpClient(new FakeModelHttp(ModelArchive(Supertonic.ModelFiles))));
        var engine = new FakeSynthesizer();
        var loads = new List<string>();
        var player = new WavReader();
        var speaker = new SupertonicSpeaker(installer, dir => { loads.Add(dir); return engine; }, player, Path.Combine(_root, "tmp"));

        await speaker.SpeakAsync("Tirá 1d20.\nSegunda parte.", "supertonic:F3", 1.25);
        await speaker.SpeakAsync("Otra vez.", "desconocida", 9);

        Assert.Equal([installer.ModelDirectory], loads);
        Assert.Equal([("Tirá un dado de veinte.", 2, 1.25f), ("Segunda parte.", 2, 1.25f), ("Otra vez.", 6, 2f)], engine.Calls);
        Assert.Equal([(24000, 3), (24000, 3), (24000, 3)], player.Played);
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "tmp")));

        engine.Fail = true;
        var error = await Assert.ThrowsAsync<SpeechException>(() => speaker.SpeakAsync("Hola.", null, 1));
        Assert.Equal("La voz natural falló con este texto.", error.Message);
    }

    [Fact]
    public async Task A_model_that_does_not_load_is_reported_and_tried_again()
    {
        var installer = new SupertonicInstaller(_root, new HttpClient(new FakeModelHttp(ModelArchive(Supertonic.ModelFiles))));
        var attempts = 0;
        var speaker = new SupertonicSpeaker(installer, _ => ++attempts == 1 ? throw new DllNotFoundException("sherpa") : new FakeSynthesizer(),
            new WavReader(), Path.Combine(_root, "tmp"));

        var error = await Assert.ThrowsAsync<SpeechException>(() => speaker.SpeakAsync("Hola.", null, 1));
        Assert.Contains("voz básica", error.Message);
        await speaker.SpeakAsync("Hola.", null, 1);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task The_router_lists_natural_voices_first_and_picks_the_engine_by_id()
    {
        var natural = new ListSpeaker(Supertonic.Voices.Select(v => v.Info).ToList());
        var basic = new ListSpeaker(Piper.Voices.Select(v => v.Info).ToList());
        var router = new VoiceRouter(natural, basic);
        var progress = new SyncProgress(_ => { });

        router.Progress = progress;
        await router.SpeakAsync("a", "piper:es_MX-ald-medium", 1);
        await router.SpeakAsync("b", "supertonic:F1", 1);
        await router.SpeakAsync("c", "windows:Sabina", 1);

        Assert.Equal("supertonic:M2", router.Voices[0].Id);
        Assert.Equal("Hombre grave (M2) · natural", router.Voices[0].Name);
        Assert.Equal("Ald (México, voz grave) · básica", router.Voices.First(v => v.Id == "piper:es_MX-ald-medium").Name);
        Assert.Equal([("a", "piper:es_MX-ald-medium")], basic.Spoken);
        Assert.Equal([("b", "supertonic:F1"), ("c", null)], natural.Spoken);
        Assert.Same(progress, natural.Progress);
        Assert.Same(progress, basic.Progress);
        Assert.Equal(10, Supertonic.Voices.Select(v => v.Sid).Distinct().Count());
    }

    [Fact]
    public void New_settings_use_a_natural_voice_and_saved_ones_keep_theirs()
    {
        Assert.Equal("supertonic:M2", new AppSettings().VoiceId);
        var old = JsonSerializer.Deserialize<AppSettings>("""{"VoiceEnabled":true,"VoiceId":"piper:es_AR-daniela-high","VoiceRate":1.0}""")!;
        Assert.Equal("piper:es_AR-daniela-high", old.VoiceId);
    }

    [Fact]
    public void Wave_files_are_16_bit_mono_pcm()
    {
        var path = Path.Combine(Directory.CreateDirectory(_root).FullName, "a.wav");
        WaveFile.Write(path, new SpeechAudio([0f, 1f, -1f, 2f], 44100));

        var bytes = File.ReadAllBytes(path);
        Assert.Equal(44 + 8, bytes.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(44 + 8 - 8, BitConverter.ToInt32(bytes, 4));
        Assert.Equal(44100, BitConverter.ToInt32(bytes, 24));
        Assert.Equal(16, BitConverter.ToInt16(bytes, 34));
        Assert.Equal([0, short.MaxValue, -short.MaxValue, short.MaxValue],
            Enumerable.Range(0, 4).Select(i => (int)BitConverter.ToInt16(bytes, 44 + i * 2)));
    }

    /// <summary>A tar.bz2 shaped like sherpa-onnx's: every file in one folder, each holding its own name.</summary>
    private static byte[] ModelArchive(IEnumerable<string> files, IEnumerable<string>? extra = null)
    {
        using var output = new MemoryStream();
        using (var bzip = new BZip2OutputStream(output) { IsStreamOwner = false })
        using (var tar = new TarOutputStream(bzip, Encoding.UTF8))
        {
            foreach (var name in files.Select(f => "sherpa-onnx-supertonic-3-tts-int8-2026-05-11/" + f).Concat(extra ?? []))
            {
                var content = Encoding.UTF8.GetBytes(Path.GetFileName(name));
                var entry = TarEntry.CreateTarEntry(name);
                entry.Size = content.Length;
                tar.PutNextEntry(entry);
                tar.Write(content);
                tar.CloseEntry();
            }
        }
        return output.ToArray();
    }

    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    /// <summary>Serves the archive, or 404 when there is none.</summary>
    private sealed class FakeModelHttp(byte[]? archive) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.ToString());
            return Task.FromResult(archive is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
        }
    }

    private sealed class FakeSynthesizer : ISpeechSynthesizer
    {
        public List<(string Text, int Sid, float Speed)> Calls { get; } = [];

        public bool Fail { get; set; }

        public SpeechAudio Synthesize(string text, int sid, float speed)
        {
            if (Fail)
                throw new InvalidOperationException("onnx");
            lock (Calls)
                Calls.Add((text, sid, speed));
            return new SpeechAudio([0.1f, 0.2f, 0.3f], 24000);
        }
    }

    /// <summary>Reads back the sample rate and sample count of each WAV it is given.</summary>
    private sealed class WavReader : IAudioPlayer
    {
        public List<(int Rate, int Samples)> Played { get; } = [];

        public Task PlayAsync(string wavPath, CancellationToken cancellationToken = default)
        {
            var bytes = File.ReadAllBytes(wavPath);
            Played.Add((BitConverter.ToInt32(bytes, 24), BitConverter.ToInt32(bytes, 40) / 2));
            return Task.CompletedTask;
        }
    }

    private sealed class ListSpeaker(IReadOnlyList<VoiceInfo> voices) : ISpeaker, IReportsSpeechProgress
    {
        public List<(string Text, string? Voice)> Spoken { get; } = [];

        public IReadOnlyList<VoiceInfo> Voices => voices;

        public IProgress<string>? Progress { get; set; }

        public Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default)
        {
            Spoken.Add((text, voiceId));
            return Task.CompletedTask;
        }
    }
}
