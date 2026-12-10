using System.IO.Compression;
using System.Net;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The DM's voice: what gets read, downloading Piper once, and reading new replies in the chat.</summary>
public sealed class VoiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-voice-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void The_narrator_reads_sentences_without_formatting_or_dice_lines()
    {
        var text = Narration.ToSpeech("""
            ## La posada

            El posadero te mira. **No hay cuartos**, dice, *salvo uno*.
            - Una jarra de cerveza
            - Un plato de guiso
            🎲 Bram, Percepción: d20+2 = 14 (12+2)

            ¿Qué hacés?
            """);

        Assert.Equal("La posada.\nEl posadero te mira. No hay cuartos, dice, salvo uno. Una jarra de cerveza. Un plato de guiso.\n¿Qué hacés?", text);
        Assert.Equal("", Narration.ToSpeech("🎲 Bram: d20 = 3"));
    }

    [Fact]
    public async Task Piper_and_the_voice_are_downloaded_once()
    {
        var http = new FakeHttp();
        var installer = new PiperInstaller(_root, new HttpClient(http));
        var voice = Piper.VoiceById(null);
        Assert.Equal("es_AR-daniela-high", voice.Id);
        Assert.Equal("https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/es/es_AR/daniela/high/es_AR-daniela-high.onnx", voice.ModelUrl);
        var messages = new List<string>();

        await installer.EnsureAsync(voice, new SyncProgress(messages.Add));
        await installer.EnsureAsync(voice);

        Assert.True(installer.IsReady(voice));
        Assert.Equal(3, http.Requests.Count);
        Assert.Equal(Piper.EngineUrl, http.Requests[0]);
        Assert.StartsWith("Bajando el motor de voz", messages[0]);
        Assert.StartsWith("Bajando la voz Daniela (Argentina)", messages[1]);
        Assert.False(File.Exists(Path.Combine(_root, "piper.zip")));

        http.Fail = true;
        var other = Piper.VoiceById("piper:es_MX-claude-high");
        var error = await Assert.ThrowsAsync<SpeechException>(() => installer.EnsureAsync(other));
        Assert.Contains("404", error.Message);
        Assert.False(File.Exists(installer.ModelPath(other) + ".json.part"));
    }

    [Fact]
    public async Task Piper_speaks_paragraph_by_paragraph_at_the_chosen_speed()
    {
        var http = new FakeHttp();
        var installer = new PiperInstaller(_root, new HttpClient(http));
        var runner = new FakeCliRunner();
        for (var i = 0; i < 2; i++)
        {
            runner.Then(request =>
            {
                File.WriteAllText(request.Arguments[3], "RIFF");
                return new ClaudeCliResult(0, "", "");
            });
        }
        var player = new FakePlayer();
        var speaker = new PiperSpeaker(installer, runner, player, Path.Combine(_root, "tmp"));

        await speaker.SpeakAsync("Primera parte.\nSegunda parte.", "piper:es_ES-davefx-medium", 1.25);

        Assert.Equal(["Primera parte.", "Segunda parte."], runner.Requests.Select(r => r.Stdin));
        Assert.Equal(installer.Executable, runner.Requests[0].Executable);
        Assert.Equal(["--model", installer.ModelPath(Piper.VoiceById("es_ES-davefx-medium")), "--output_file", runner.Requests[0].Arguments[3], "--length_scale", "0.80"],
            runner.Requests[0].Arguments);
        Assert.Equal(2, player.Played.Count);
        // The temporary WAV files are gone once read.
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "tmp")));

        runner.Fail(1, "", "error: bad model");
        var error = await Assert.ThrowsAsync<SpeechException>(() => speaker.SpeakAsync("Hola.", null, 1));
        Assert.Contains("bad model", error.Message);
    }

    [Fact]
    public async Task The_chat_reads_new_replies_but_not_old_ones_and_can_be_stopped()
    {
        var campaign = TestData.NewCampaign();
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("Una vieja escena.")] });
        var speaker = new FakeSpeaker();
        var settings = new AppSettings { VoiceRate = 1.5, VoiceId = "piper:es_MX-ald-medium" };
        var narrator = new NarratorViewModel(speaker, () => settings);
        var dm = new ReplyDm("**Se abre** la puerta.\n```sheet\n{\"name\":\"Bram\",\"hp\":3}\n```");
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), narrator: narrator);
        Assert.Empty(speaker.Spoken);
        Assert.True(chat.Narrator.IsAvailable);

        chat.Input = "Abro la puerta";
        await chat.SendCommand.ExecuteAsync(null);

        // The voice was ready for the reply while it was written, and reads it on its own thread.
        for (var i = 0; i < 200 && (speaker.Spoken.Count == 0 || !narrator.IsSpeaking); i++)
            await Task.Delay(10);
        Assert.Equal([("Se abre la puerta.", "piper:es_MX-ald-medium", 1.5)], speaker.Spoken);
        Assert.True(narrator.IsSpeaking);
        Assert.Same(chat.Entries[^1], narrator.SpeakingEntry);
        Assert.Equal(0, narrator.SpeakingParagraph);
        narrator.StopCommand.Execute(null);
        // The cancelled speech ends on another thread when there is no UI thread.
        for (var i = 0; i < 100 && narrator.IsSpeaking; i++)
            await Task.Delay(10);
        Assert.False(narrator.IsSpeaking);

        await narrator.ReadEntryCommand.ExecuteAsync(chat.Entries[0]);
        Assert.Equal("Una vieja escena.", speaker.Spoken[^1].Text);

        settings = settings with { VoiceEnabled = false };
        await narrator.ReadNewAsync("Silencio.");
        Assert.Equal(2, speaker.Spoken.Count);

        speaker.Error = new SpeechException("No pude bajar la voz del DM.");
        await narrator.ReadEntryCommand.ExecuteAsync(chat.Entries[0]);
        Assert.Equal("No pude bajar la voz del DM.", narrator.Status);
        Assert.False(new ChatViewModel(campaign, new FakeDmFactory(() => null)).Narrator.IsAvailable);
    }

    [Fact]
    public void Settings_keep_the_voice_choice()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        Assert.True(new AppSettings().VoiceEnabled);
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null, speaker: new FakeSpeaker());
        Assert.Equal("piper:es_AR-daniela-high", vm.Voice!.Id);

        vm.VoiceEnabled = false;
        vm.Voice = vm.Voices[1];
        vm.VoiceRate = 0.8;
        vm.SaveCommand.Execute(null);

        var saved = store.Load();
        Assert.False(saved.VoiceEnabled);
        Assert.Equal("piper:es_MX-claude-high", saved.VoiceId);
        Assert.Equal(0.8, saved.VoiceRate);
        Assert.Equal("0.8x", vm.VoiceRateText);
        Assert.False(new SettingsViewModel(store, keys, () => { }, _ => null).HasVoice);
    }

    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    private sealed class FakeHttp : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public bool Fail { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add(url);
            if (Fail)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            byte[] body;
            if (url == Piper.EngineUrl)
            {
                using var zip = new MemoryStream();
                using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
                {
                    using var entry = new StreamWriter(archive.CreateEntry("piper/piper.exe").Open());
                    entry.Write("exe");
                }
                body = zip.ToArray();
            }
            else
            {
                body = [1, 2, 3];
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
        }
    }

    private sealed class FakePlayer : IAudioPlayer
    {
        public List<string> Played { get; } = [];

        public Task PlayAsync(string wavPath, CancellationToken cancellationToken = default)
        {
            Played.Add(File.ReadAllText(wavPath));
            return Task.CompletedTask;
        }
    }

    /// <summary>Speaks until cancelled, so the test can see the narrator talking and stop it.</summary>
    private sealed class FakeSpeaker : ISpeaker
    {
        public List<(string Text, string? Voice, double Rate)> Spoken { get; } = [];

        public SpeechException? Error { get; set; }

        public IReadOnlyList<VoiceInfo> Voices => Piper.Voices.Select(v => v.Info).ToList();

        public async Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default)
        {
            if (Error is not null)
                throw Error;
            Spoken.Add((text, voiceId, rate));
            if (Spoken.Count == 1)
                await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    private sealed class ReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
