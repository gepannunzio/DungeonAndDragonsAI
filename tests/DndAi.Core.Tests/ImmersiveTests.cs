using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using DndAi.Core.Story;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The immersive mode (F11) and the chapter's cover when a campaign opens again.</summary>
public sealed class ImmersiveTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-immersive-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static Campaign Started(string name = "La cripta")
    {
        var campaign = TestData.NewCampaign(name);
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Transcript.Add(StoredMessage.UserText("kickoff", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("La niebla cubre el valle.")] });
        return campaign;
    }

    [Fact]
    public async Task F11_fills_the_screen_with_a_story_page_only_and_any_page_change_leaves_it()
    {
        var store = new InMemoryCampaignStore();
        var settings = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(settings, new ReverseProtector(), () => null);
        var main = new MainViewModel(store, new CampaignFactory(TestData.Content, settings, RulesFolders.Under(_root)), settings, keys,
            new FakeDmFactory(() => null), new FakeGenerators(), _ => "claude");
        await main.InitializeAsync();
        await store.SaveAsync(Started());
        await main.RefreshAsync();

        // The home page has no story to fill the screen with, and Esc keeps its other uses while the mode is off.
        Assert.False(main.CanBeImmersive);
        Assert.False(main.ToggleImmersiveCommand.CanExecute(null));
        Assert.False(main.ExitImmersiveCommand.CanExecute(null));

        await main.OpenCampaignCommand.ExecuteAsync(Assert.Single(main.Campaigns));
        var chat = Assert.IsType<ChatViewModel>(main.CurrentPage);
        Assert.True(main.CanBeImmersive);
        Assert.True(chat.Immersive.ShowsChrome);

        main.ToggleImmersiveCommand.Execute(null);
        Assert.True(main.IsImmersive);
        Assert.True(chat.Immersive.IsOn);
        Assert.False(chat.Immersive.ShowsChrome);
        Assert.True(main.ExitImmersiveCommand.CanExecute(null));

        // Esc, or F11 again, gives the window back.
        main.ExitImmersiveCommand.Execute(null);
        Assert.False(main.IsImmersive);
        Assert.False(chat.Immersive.IsOn);
        main.ToggleImmersiveCommand.Execute(null);
        main.ToggleImmersiveCommand.Execute(null);
        Assert.False(chat.Immersive.IsOn);

        // Leaving the page leaves the mode, and it is never saved.
        main.ToggleImmersiveCommand.Execute(null);
        main.ShowSettingsCommand.Execute(null);
        Assert.False(main.IsImmersive);
        Assert.False(chat.Immersive.IsOn);
        Assert.False(main.ToggleImmersiveCommand.CanExecute(null));
    }

    [Fact]
    public void The_dice_unfold_in_the_corner_when_a_roll_is_made_ready_while_immersive()
    {
        var dice = new DiceTrayViewModel(new DiceRoller(), _ => { }, _ => Task.CompletedTask);
        var immersive = new ImmersiveViewModel(dice);

        dice.Prepare("Percepción", DiceExpression.Parse("1d20+3"));
        Assert.False(immersive.IsTrayOpen);
        immersive.ToggleTrayCommand.Execute(null);
        Assert.False(immersive.IsTrayOpen);

        immersive.IsOn = true;
        dice.Prepare("Percepción", DiceExpression.Parse("1d20+3"));
        Assert.True(immersive.IsTrayOpen);
        immersive.ToggleTrayCommand.Execute(null);
        Assert.False(immersive.IsTrayOpen);
        immersive.ToggleTrayCommand.Execute(null);
        Assert.True(immersive.IsTrayOpen);

        // Back to the window, the tray folds again.
        immersive.IsOn = false;
        Assert.False(immersive.IsTrayOpen);
    }

    [Fact]
    public void The_session_log_counts_its_entries_by_their_top_headings()
    {
        Assert.Equal(0, PreviouslyOn.EntryCount(""));
        Assert.Equal(0, PreviouslyOn.EntryCount("  \n "));
        Assert.Equal(1, PreviouslyOn.EntryCount("Llegaron a Brezal y se quedaron en la posada."));
        Assert.Equal(2, PreviouslyOn.EntryCount("# Sesiones\r\n## Sesión 1\r\n- Llegaron.\r\n### Botín\r\n- 3 po\r\n## Sesión 2\r\n- El puente."));
        Assert.Equal(3, PreviouslyOn.EntryCount("# Sesión 1\nA\n# Sesión 2\nB\n## Detalle\n# Sesión 3\nC"));
    }

    [Fact]
    public async Task A_campaign_opened_again_shows_the_chapters_cover_and_then_the_voice_reads_previously_on()
    {
        var notebook = new NotebookStore(_root);
        var campaign = Started();
        notebook.AppendSession(campaign.Id, "## Sesión 1: El faro\n- Subieron la escalera.");
        notebook.AppendSession(campaign.Id, "## Sesión 2: La cripta\n- Abrieron la tumba.");
        var speaker = new RecordingSpeaker();
        var time = new TaskCompletionSource();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), notebook: notebook,
            delay: t => t == ChatViewModel.CoverDuration ? time.Task : Task.CompletedTask,
            narrator: new NarratorViewModel(speaker, () => new AppSettings { VoiceEnabled = true }));

        var cover = Assert.IsType<ChapterCover>(chat.Cover);
        Assert.True(chat.HasCover);
        Assert.Equal("La cripta", cover.Title);
        Assert.Equal("Sesión 3", cover.Chapter);
        Assert.Equal("La última vez: Sesión 2: La cripta", cover.Last);
        Assert.Null(cover.Scene);
        Assert.Empty(speaker.Texts);

        // The time runs out: the cover goes and the DM's voice reads the recap.
        time.SetResult();
        await WaitFor(() => speaker.Texts.Count > 0);
        Assert.False(chat.HasCover);
        Assert.StartsWith("Previamente en «La cripta».", speaker.Texts[0]);
    }

    [Fact]
    public async Task A_click_puts_the_cover_away_once_and_playing_puts_it_away_quietly()
    {
        var notebook = new NotebookStore(_root);
        var campaign = Started();
        notebook.Write(campaign.Id, NotebookSection.State, "# Estado\nEn la posada.");
        var speaker = new RecordingSpeaker();
        var time = new TaskCompletionSource();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), notebook: notebook,
            delay: t => t == ChatViewModel.CoverDuration ? time.Task : Task.CompletedTask,
            narrator: new NarratorViewModel(speaker, () => new AppSettings { VoiceEnabled = true }));

        // Before the first session entry: the story goes on, with nothing to say about last time.
        var cover = Assert.IsType<ChapterCover>(chat.Cover);
        Assert.Equal("La historia continúa", cover.Chapter);
        Assert.Null(cover.Last);

        await chat.CloseCoverCommand.ExecuteAsync(null);
        Assert.False(chat.HasCover);
        var read = speaker.Texts.Count;
        Assert.True(read > 0);
        Assert.StartsWith("Previamente en «La cripta».", speaker.Texts[0]);
        // The time running out later reads nothing again.
        time.SetResult();
        await Task.Delay(50);
        Assert.Equal(read, speaker.Texts.Count);

        // Sending a message puts a cover away without reading.
        var again = new ChatViewModel(campaign, new FakeDmFactory(() => null), notebook: notebook,
            delay: t => t == ChatViewModel.CoverDuration ? new TaskCompletionSource().Task : Task.CompletedTask,
            narrator: new NarratorViewModel(speaker, () => new AppSettings { VoiceEnabled = false }));
        Assert.True(again.HasCover);
        again.Input = "Seguimos.";
        await again.SendCommand.ExecuteAsync(null);
        Assert.False(again.HasCover);
    }

    [Fact]
    public void No_cover_for_a_new_campaign_without_a_notebook_or_with_the_effects_off()
    {
        var notebook = new NotebookStore(_root);
        Assert.False(new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => null), notebook: notebook).HasCover);
        Assert.False(new ChatViewModel(Started(), new FakeDmFactory(() => null)).HasCover);
        Assert.False(new ChatViewModel(Started(), new FakeDmFactory(() => null), notebook: notebook,
            settings: () => new AppSettings { VisualEffects = false }).HasCover);
        Assert.True(new ChatViewModel(Started(), new FakeDmFactory(() => null), notebook: notebook).HasCover);
    }

    private static async Task WaitFor(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++)
            await Task.Delay(25);
        Assert.True(done());
    }

    private sealed class RecordingSpeaker : ISpeaker
    {
        public List<string> Texts { get; } = [];

        public IReadOnlyList<VoiceInfo> Voices => [];

        public Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public async Task SpeakLinesAsync(IAsyncEnumerable<SpeechLine> lines, double rate, Action<int>? onLine, CancellationToken cancellationToken = default)
        {
            await foreach (var line in lines.WithCancellation(cancellationToken))
                Texts.Add(line.Text);
        }
    }
}
