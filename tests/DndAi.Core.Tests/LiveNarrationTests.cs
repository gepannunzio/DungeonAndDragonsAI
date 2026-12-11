using System.Threading.Channels;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The DM's reply shown and read while it is being written.</summary>
public sealed class LiveNarrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-live-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>Collects reports on the caller's thread, so tests can assert on them right away.</summary>
    private sealed class Reports : IProgress<string>
    {
        public List<string> Items { get; } = [];

        public void Report(string value) => Items.Add(value);
    }

    private static string Delta(string text) =>
        """{"type":"stream_event","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"""
        + System.Text.Json.JsonSerializer.Serialize(text) + "}}}";

    [Fact]
    public void The_stream_reader_reports_the_text_so_far_and_starts_over_after_a_lookup()
    {
        var reports = new Reports();
        var reader = new ClaudeStreamReader(reports);

        reader.Read("""{"type":"system","subtype":"init"}""");
        reader.Read("""{"type":"stream_event","event":{"type":"message_start","message":{"id":"m1"}}}""");
        reader.Read(Delta("Déjame ver "));
        reader.Read(Delta("la regla."));
        // The DM looks a rule up: what it wrote first is not the reply.
        reader.Read("""{"type":"stream_event","event":{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","name":"Read"}}}""");
        reader.Read("""{"type":"stream_event","event":{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{}"}}}""");
        reader.Read("""{"type":"stream_event","event":{"type":"message_start","message":{"id":"m2"}}}""");
        reader.Read(Delta("La puerta "));
        reader.Read("not json");
        reader.Read("""{"type":"something_new","x":1}""");
        reader.Read(Delta("cede."));
        // Whole messages come too, but the pieces already said it all.
        reader.Read("""{"type":"assistant","message":{"id":"m2","content":[{"type":"text","text":"La puerta cede."}]}}""");

        Assert.Equal(["Déjame ver ", "Déjame ver la regla.", "", "La puerta ", "La puerta cede."], reports.Items);
        Assert.Equal("La puerta cede.", reader.Text);
    }

    [Fact]
    public void Without_partial_messages_the_reader_uses_whole_ones()
    {
        var reports = new Reports();
        var reader = new ClaudeStreamReader(reports);

        reader.Read("""{"type":"assistant","message":{"id":"m1","content":[{"type":"tool_use","name":"Read"}]}}""");
        reader.Read("""{"type":"assistant","message":{"id":"m2","content":[{"type":"text","text":"Llueve."}]}}""");

        Assert.Equal(["Llueve."], reports.Items);
    }

    [Fact]
    public void The_result_line_is_found_at_the_end_of_the_stream()
    {
        var stream = FakeCliRunner.StreamLines(["Llueve ", "fuerte."]);

        var result = ClaudeStreamReader.ResultOf(stream + "\n");

        Assert.StartsWith("{\"type\":\"result\"", result);
        Assert.Contains("Llueve fuerte.", result);
        // Plain json output comes back as it is.
        Assert.Equal("{\"type\":\"result\"}", ClaudeStreamReader.ResultOf("{\"type\":\"result\"}"));
        Assert.Equal("no json", ClaudeStreamReader.ResultOf("no json"));
    }

    private ClaudeCodeDungeonMaster ClaudeCode(FakeCliRunner cli) =>
        new(cli, new InMemoryCampaignStore(), "claude", "claude-sonnet-5-5", Path.Combine(_root, "srd"), Path.Combine(_root, "work"));

    private static Campaign NewCampaign(DmEngine engine = DmEngine.ClaudeCode) => new()
    {
        Settings = new CampaignSettings { Name = "Niebla" },
        Engine = engine,
        SystemPrompt = "PROMPT",
    };

    [Fact]
    public async Task Claude_Code_streams_the_reply_and_stores_it_whole()
    {
        var cli = new FakeCliRunner().Stream("La niebla ", "sube.\n\nAlgo se mueve.");
        var campaign = NewCampaign();
        var reports = new Reports();

        var result = await ClaudeCode(cli).StartCampaignLiveAsync(campaign, reports);

        Assert.Equal("La niebla sube.\n\nAlgo se mueve.", result.Narration);
        Assert.Equal(["La niebla ", "La niebla sube.\n\nAlgo se mueve."], reports.Items);
        var args = cli.Requests[0].Arguments.ToList();
        Assert.Equal("stream-json", args[args.IndexOf("--output-format") + 1]);
        Assert.Contains("--verbose", args);
        Assert.Contains("--include-partial-messages", args);
        // The same locked-down call as always.
        Assert.Equal("Read,Grep,Glob", args[args.IndexOf("--tools") + 1]);
        Assert.Equal("dontAsk", args[args.IndexOf("--permission-mode") + 1]);
        Assert.Equal("La niebla sube.\n\nAlgo se mueve.", campaign.Transcript[^1].DisplayText);
        Assert.Equal(new DmUsage(3, 7, 100, 50), result.Usage);
    }

    [Fact]
    public async Task An_older_Claude_Code_without_streaming_answers_the_old_way()
    {
        var cli = new FakeCliRunner()
            .Fail(1, "", "error: unknown option '--include-partial-messages'")
            .Reply("Llueve.");
        var campaign = NewCampaign();
        var reports = new Reports();

        var result = await ClaudeCode(cli).StartCampaignLiveAsync(campaign, reports);

        Assert.Equal("Llueve.", result.Narration);
        Assert.Equal(2, cli.Requests.Count);
        var retry = cli.Requests[1].Arguments.ToList();
        Assert.Equal("json", retry[retry.IndexOf("--output-format") + 1]);
        Assert.DoesNotContain("--include-partial-messages", retry);
    }

    [Fact]
    public async Task The_API_engine_streams_each_call_after_what_the_turn_already_said()
    {
        var client = new FakeModelClient()
            .Then(_ => new DmModelResponse(
                [
                    StoredBlock.FromText("Reviso la regla."),
                    new StoredBlock
                    {
                        Kind = BlockKind.ToolUse, ToolUseId = "t1", ToolName = "lookup_srd",
                        ToolInput = System.Text.Json.JsonSerializer.SerializeToElement(new { query = "grapple" }),
                    },
                ], DmStopReason.ToolUse, FakeModelClient.Usage))
            .Reply("Lo agarrás.");
        var campaign = NewCampaign(DmEngine.Api);
        var reports = new Reports();

        var result = await TestData.Dm(client, new InMemoryCampaignStore()).StartCampaignLiveAsync(campaign, reports);

        Assert.Equal(2, client.LiveCalls);
        Assert.Equal("Reviso la regla.\n\nLo agarrás.", result.Narration);
        Assert.Equal("Reviso la regla.\n\nLo agarrás.", reports.Items[^1]);
        Assert.Contains("Reviso la regla.", reports.Items);
    }

    [Fact]
    public void Live_text_stops_before_the_blocks_and_at_the_last_finished_sentence()
    {
        Assert.Equal("La puerta se abre.", LiveNarration.Visible("La puerta se abre. Detrás hay"));
        Assert.Equal("", LiveNarration.Visible("La puerta se"));
        Assert.Equal("¿Qué hacés?", LiveNarration.Visible("¿Qué hacés?\n\n```board\n{\"tokens\":[]"));
        Assert.Equal("Uno.\n\nDos", LiveNarration.Visible("Uno.\n\nDos\nTr"));
        // "``" at the end may be the start of a block.
        Assert.Equal("Fin.\n\n", LiveNarration.Narration("Fin.\n\n``"));
        Assert.Equal("Fin.\n", LiveNarration.Narration("Fin.\r\n```sheet\r\n{}"));
    }

    [Fact]
    public void Paragraphs_are_finished_once_the_next_one_starts()
    {
        Assert.Equal([], LiveNarration.FinishedParagraphs("La niebla sube"));
        Assert.Equal([], LiveNarration.FinishedParagraphs("La niebla sube.\n"));
        Assert.Equal(["La niebla sube."], LiveNarration.FinishedParagraphs("La niebla sube.\n\n"));
        Assert.Equal(["La niebla sube."], LiveNarration.FinishedParagraphs("La niebla sube.\n\nAlgo se"));
        // A block closes the narration.
        Assert.Equal(["Uno.", "Dos."], LiveNarration.FinishedParagraphs("Uno.\n\nDos.\n```board"));
        // Numbered as the chat numbers them.
        Assert.Equal(ChatMarkup.Parse("Uno.\n\n\n  \nDos.\nTres.\n\nCuatro.").Count, LiveNarration.Paragraphs("Uno.\n\n\n  \nDos.\nTres.\n\nCuatro.").Count);
    }

    /// <summary>A speaker that records each line, and can hold the first one until told to go on.</summary>
    private sealed class LineSpeaker : ISpeaker
    {
        public List<(string Text, int Tag)> Lines { get; } = [];

        public TaskCompletionSource? Hold { get; set; }

        public IReadOnlyList<VoiceInfo> Voices => [];

        public Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public async Task SpeakLinesAsync(IAsyncEnumerable<SpeechLine> lines, double rate, Action<int>? onLine, CancellationToken cancellationToken = default)
        {
            await foreach (var line in lines.WithCancellation(cancellationToken))
            {
                onLine?.Invoke(line.Tag);
                lock (Lines)
                    Lines.Add((line.Text, line.Tag));
                if (Hold is { } hold)
                    await hold.Task.WaitAsync(cancellationToken);
            }
        }
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++)
            await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task The_narrator_reads_each_paragraph_once_it_is_finished_and_ends_on_the_entry()
    {
        var speaker = new LineSpeaker();
        var narrator = new NarratorViewModel(speaker, () => new AppSettings());
        var entry = new ChatEntry(ChatAuthor.DungeonMaster, "Uno.\n\nDos.\n\nTres.");

        narrator.BeginLive();
        narrator.LiveParagraphs(["Uno."]);
        await Until(() => speaker.Lines.Count == 1);
        Assert.Same(NarratorViewModel.LiveEntry, narrator.SpeakingEntry);
        narrator.LiveParagraphs(["Uno.", "Dos."]);
        await narrator.EndLiveAsync("Uno.\n\nDos.\n\nTres.", entry);
        await Until(() => !narrator.IsSpeaking && speaker.Lines.Count == 3);

        Assert.Equal([("Uno.", 0), ("Dos.", 1), ("Tres.", 2)], speaker.Lines);
    }

    [Fact]
    public async Task The_narrator_starts_over_when_the_reply_does_and_stops_when_it_fails()
    {
        var speaker = new LineSpeaker { Hold = new TaskCompletionSource() };
        var narrator = new NarratorViewModel(speaker, () => new AppSettings());

        narrator.BeginLive();
        narrator.LiveParagraphs(["Déjame ver."]);
        await Until(() => narrator.IsSpeaking);
        narrator.RestartLive();
        speaker.Hold = null;
        narrator.LiveParagraphs(["La puerta cede."]);
        await Until(() => speaker.Lines.Count == 2);
        Assert.Equal(("La puerta cede.", 0), speaker.Lines[1]);

        narrator.CancelLive();
        await Until(() => !narrator.IsSpeaking);
        narrator.LiveParagraphs(["Nunca."]);
        await Task.Delay(50);
        Assert.Equal(2, speaker.Lines.Count);
    }

    [Fact]
    public async Task Without_a_voice_nothing_is_read()
    {
        var speaker = new LineSpeaker();
        var narrator = new NarratorViewModel(speaker, () => new AppSettings { VoiceEnabled = false });

        narrator.BeginLive();
        narrator.LiveParagraphs(["Uno."]);
        await narrator.EndLiveAsync("Uno.", null);
        await Task.Delay(30);

        Assert.Empty(speaker.Lines);
    }

    /// <summary>A DM that writes its reply in pieces, waiting for the test between them.</summary>
    private sealed class StreamingDm : IDungeonMaster
    {
        public Channel<string> Pieces { get; } = Channel.CreateUnbounded<string>();

        public Exception? Error { get; set; }

        public int LiveTurns { get; private set; }

        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer(null);

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer(null);

        public Task<DmTurnResult> SendPlayerMessageLiveAsync(Campaign campaign, string text, string? appNote, IProgress<string> live,
            CancellationToken cancellationToken = default) => Answer(live);

        private async Task<DmTurnResult> Answer(IProgress<string>? live)
        {
            if (live is not null)
                LiveTurns++;
            var text = "";
            await foreach (var piece in Pieces.Reader.ReadAllAsync())
            {
                text += piece;
                live?.Report(text);
            }
            if (Error is not null)
                throw Error;
            return new DmTurnResult(text, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0));
        }
    }

    [Fact]
    public async Task The_chat_shows_the_reply_while_it_is_written_and_then_as_an_entry()
    {
        var dm = new StreamingDm();
        var chat = new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => dm));
        chat.Input = "Abro la puerta";

        var sending = chat.SendCommand.ExecuteAsync(null);
        Assert.Equal("El DM está pensando...", chat.Status);
        await dm.Pieces.Writer.WriteAsync("La puerta se abre. Det");
        await Until(() => chat.LiveText == "La puerta se abre.");
        Assert.Equal("El DM está contando...", chat.Status);
        Assert.True(chat.HasLiveText);
        await dm.Pieces.Writer.WriteAsync("rás, una escalera.\n```board\n{}\n```");
        await Until(() => chat.LiveText == "La puerta se abre. Detrás, una escalera.");
        dm.Pieces.Writer.Complete();
        await sending;

        Assert.Equal(1, dm.LiveTurns);
        Assert.Null(chat.LiveText);
        Assert.False(chat.HasLiveText);
        Assert.Null(chat.Status);
        Assert.Equal("La puerta se abre. Detrás, una escalera.", chat.Entries[^1].Text);
        // The reply was on screen already: its entry takes the live text's place without fading in, unlike the player's line.
        Assert.False(chat.Entries[^1].Appear);
        Assert.True(chat.Entries[^2].Appear);
    }

    [Fact]
    public async Task A_failed_reply_leaves_nothing_of_what_was_shown()
    {
        var dm = new StreamingDm { Error = new DmModelException("Se cortó la conexión.") };
        var chat = new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => dm));
        chat.Input = "Abro la puerta";

        var sending = chat.SendCommand.ExecuteAsync(null);
        await dm.Pieces.Writer.WriteAsync("La puerta se abre. ");
        await Until(() => chat.HasLiveText);
        dm.Pieces.Writer.Complete();
        await sending;

        Assert.Null(chat.LiveText);
        Assert.Equal("Se cortó la conexión.", chat.Status);
        Assert.True(chat.CanRetry);
        Assert.DoesNotContain(chat.Entries, e => e.Author == ChatAuthor.DungeonMaster);
    }

    [Fact]
    public async Task With_live_text_off_the_reply_comes_whole()
    {
        var dm = new StreamingDm();
        var chat = new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => dm), settings: () => new AppSettings { LiveNarration = false });
        chat.Input = "Abro la puerta";

        var sending = chat.SendCommand.ExecuteAsync(null);
        await dm.Pieces.Writer.WriteAsync("La puerta se abre. ");
        dm.Pieces.Writer.Complete();
        await sending;

        Assert.Equal(0, dm.LiveTurns);
        Assert.Equal("La puerta se abre.", chat.Entries[^1].Text);
        Assert.True(chat.Entries[^1].Appear);
    }

    [Fact]
    public async Task The_chat_reads_the_first_paragraph_before_the_reply_ends()
    {
        var dm = new StreamingDm();
        var speaker = new LineSpeaker();
        var narrator = new NarratorViewModel(speaker, () => new AppSettings());
        var chat = new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => dm), narrator: narrator);
        chat.Input = "Escucho";

        var sending = chat.SendCommand.ExecuteAsync(null);
        await dm.Pieces.Writer.WriteAsync("Un viento frío.\n\nLuego, pasos");
        await Until(() => speaker.Lines.Count == 1);
        Assert.False(sending.IsCompleted);
        await dm.Pieces.Writer.WriteAsync(" en la escalera.");
        dm.Pieces.Writer.Complete();
        await sending;
        await Until(() => speaker.Lines.Count == 2);

        Assert.Equal([("Un viento frío.", 0), ("Luego, pasos en la escalera.", 1)], speaker.Lines);
    }

    [Fact]
    public void Old_settings_keep_working_with_the_new_options_on()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"VoiceEnabled":false,"AmbienceVolume":0.5}""")!;

        Assert.True(settings.LiveNarration);
        Assert.True(settings.DuckMusicForVoice);
        Assert.True(settings.SoundEffectsEnabled);
        Assert.Equal(0.6, settings.SoundEffectsVolume);
        Assert.True(settings.AttentionAlerts);
        Assert.Equal(18, settings.ChatFontSize);
        Assert.False(settings.VoiceEnabled);
    }
}
