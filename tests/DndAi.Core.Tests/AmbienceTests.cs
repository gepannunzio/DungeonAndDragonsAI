using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using DndAi.Core.Ambience;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The scene's music: the block the DM writes, the library, downloading each track once, and playing it at the table.</summary>
public sealed class AmbienceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-ambience-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static AmbienceMood M(string id) => AmbienceLibrary.Mood(id)!;

    [Fact]
    public void The_example_in_the_DM_rules_is_a_mood_the_app_reads_and_every_mood_listed_exists()
    {
        var rules = DmGuardrails.AmbienceRules;
        // Windows checks the prompt files out with CRLF.
        Assert.Equal("tavern", AmbienceBlock.Extract(rules.Replace("\n", "\r\n")).Mood?.Id);
        var listed = Regex.Matches(rules, @"^- `(?<id>[a-z]+)`:", RegexOptions.Multiline).Select(m => m.Groups["id"].Value).ToList();
        Assert.Equal(AmbienceLibrary.Moods.Select(m => m.Id), listed);

        // Sent with every request, after the picture rules and before the guardrails, so existing campaigns get it.
        var prompt = DmGuardrails.Apply("CAMPAIGN");
        Assert.True(prompt.IndexOf("# Pictures", StringComparison.Ordinal) < prompt.IndexOf("# Background music", StringComparison.Ordinal));
        Assert.True(prompt.IndexOf("# Background music", StringComparison.Ordinal) < prompt.IndexOf("# Scope of this conversation", StringComparison.Ordinal));
        Assert.EndsWith(DmGuardrails.Text.Trim() + "\n", prompt);
    }

    [Fact]
    public void The_block_is_taken_out_of_the_narration_and_the_last_good_mood_wins()
    {
        var reply = "Entran a la taberna.\r\n\r\n```ambience\r\n{\"mood\":\"tavern\"}\r\n```\r\n\r\nSuena una pelea.\n```ambience\n{\"mood\":\"COMBAT\"}\n```\n```ambience\n{\"mood\":\"disco\"}\n```";

        var (narration, mood) = AmbienceBlock.Extract(reply);

        Assert.Equal("Entran a la taberna.\n\nSuena una pelea.", narration);
        Assert.Equal("combat", mood?.Id);
        Assert.Equal("calm", AmbienceBlock.Parse("\"calm\"")?.Id);
        Assert.Equal("boss", AmbienceBlock.Parse("boss")?.Id);
        Assert.Null(AmbienceBlock.Parse("{\"mood\": 3}"));
        Assert.Null(AmbienceBlock.Extract("Nada que ver.").Mood);
    }

    [Fact]
    public void Every_mood_but_silence_has_music_the_app_can_play()
    {
        foreach (var mood in AmbienceLibrary.Moods)
        {
            Assert.Equal(mood.Id == AmbienceLibrary.Silence, AmbienceLibrary.ForMood(mood.Id).Count == 0);
            Assert.Equal(mood.Id == AmbienceLibrary.Silence, AmbienceLibrary.YouTubeUrl(mood) is null);
        }
        Assert.All(AmbienceLibrary.Tracks, t =>
        {
            Assert.NotNull(AmbienceLibrary.Mood(t.Mood));
            Assert.StartsWith("https://opengameart.org/sites/default/files/", t.Url);
            // Windows' media player plays mp3 and wav, not ogg.
            Assert.Contains(Path.GetExtension(t.FileName), new[] { ".mp3", ".wav" });
            Assert.DoesNotContain(' ', t.FileName);
        });
        Assert.Equal(AmbienceLibrary.Tracks.Count, AmbienceLibrary.Tracks.Select(t => t.FileName).Distinct().Count());
        Assert.Equal("https://www.youtube.com/results?search_query=medieval%20tavern%20music%20ambience", AmbienceLibrary.YouTubeUrl(M("tavern")));
    }

    [Fact]
    public async Task The_installer_downloads_each_track_once_and_only_the_library_s()
    {
        var http = new FakeHttp();
        var installer = new AmbienceInstaller(_root, new HttpClient(http));
        var track = AmbienceLibrary.ForMood("boss")[0];
        var messages = new List<string>();

        var path = await installer.EnsureAsync(track, new SyncProgress(messages.Add));
        Assert.Equal(await installer.EnsureAsync(track), path);

        Assert.Equal(Path.Combine(_root, "Juhani_Junkala_-_Epic_Boss_Battle_[Seamlessly_Looping].wav"), path);
        Assert.Equal([track.Url], http.Requests);
        Assert.Equal(["Bajando «Epic Boss Battle» (una sola vez)..."], messages);
        await Assert.ThrowsAsync<AmbienceException>(() => installer.EnsureAsync(track with { Url = "https://evil.test/x.mp3" }));
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task A_failed_or_tiny_download_leaves_nothing_behind()
    {
        var http = new FakeHttp { Status = HttpStatusCode.NotFound };
        var installer = new AmbienceInstaller(_root, new HttpClient(http));
        var track = AmbienceLibrary.ForMood("tavern")[0];

        var missing = await Assert.ThrowsAsync<AmbienceException>(() => installer.EnsureAsync(track));
        Assert.Contains("(404)", missing.Message);
        http.Status = HttpStatusCode.OK;
        http.Size = 500;
        await Assert.ThrowsAsync<AmbienceException>(() => installer.EnsureAsync(track));
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task A_mood_plays_one_of_its_tracks_on_a_loop_and_silence_stops_it()
    {
        var (music, player, _) = Music();

        await music.SetMoodAsync(M("tavern"));
        var first = Assert.Single(player.Played);
        Assert.Equal("tavern", music.Track!.Mood);
        Assert.Equal((true, 0.3), (first.Loop, first.Volume));
        Assert.Equal("🎵 Taberna", music.MoodText);
        Assert.Equal($"{music.Track.Title} · {music.Track.Author}", music.TrackText);
        Assert.StartsWith("https://www.youtube.com/results?", music.YouTubeUrl);

        // The same mood again keeps the track going.
        await music.SetMoodAsync(M("tavern"));
        Assert.Single(player.Played);

        await music.NextTrackCommand.ExecuteAsync(null);
        Assert.NotEqual(first.Path, player.Played[^1].Path);

        await music.SetMoodAsync(M("victory"));
        Assert.False(player.Played[^1].Loop);

        await music.SetMoodAsync(M("silence"));
        Assert.True(player.Stopped);
        Assert.False(music.HasMood);
        Assert.Null(music.YouTubeUrl);
    }

    [Fact]
    public async Task Muted_or_turned_off_it_shows_the_mood_and_the_link_but_plays_nothing()
    {
        var (music, player, settings) = Music(new AppSettings { AmbienceEnabled = false });

        await music.SetMoodAsync(M("dungeon"));
        Assert.Empty(player.Played);
        Assert.Equal("🎵 Mazmorra", music.MoodText);
        Assert.NotNull(music.YouTubeUrl);

        settings.Current = new AppSettings();
        await music.ToggleMuteCommand.ExecuteAsync(null);
        Assert.Empty(player.Played);
        Assert.Equal("Activar música", music.MuteText);
        await music.ToggleMuteCommand.ExecuteAsync(null);
        Assert.Single(player.Played);
    }

    [Fact]
    public async Task The_volume_changes_at_once_and_is_kept_when_leaving()
    {
        var (music, player, settings) = Music();
        await music.SetMoodAsync(M("calm"));

        music.Volume = 0.8;
        Assert.Equal(0.8, player.Volume);
        Assert.Equal(0.3, settings.Current.AmbienceVolume);
        music.Stop();

        Assert.Equal(0.8, settings.Current.AmbienceVolume);
        Assert.True(player.Stopped);
    }

    [Fact]
    public async Task A_track_that_arrives_after_the_mood_changed_is_not_played()
    {
        var source = new SlowSource();
        var player = new FakeMusic();
        var music = new AmbienceViewModel(source, player, new InMemorySettingsStore());

        var tavern = music.SetMoodAsync(M("tavern"));
        await music.SetMoodAsync(M("silence"));
        source.Release.SetResult();
        await tavern;

        Assert.Empty(player.Played);
    }

    [Fact]
    public async Task A_download_problem_shows_in_the_bar()
    {
        var music = new AmbienceViewModel(new FailingSource(), new FakeMusic(), new InMemorySettingsStore());

        await music.SetMoodAsync(M("combat"));

        Assert.Equal("Sin conexión.", music.Status);
    }

    [Fact]
    public async Task The_chat_plays_the_mood_the_game_was_left_in_and_follows_new_replies()
    {
        var campaign = TestData.NewCampaign();
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("La posada.\n```ambience\n{\"mood\":\"tavern\"}\n```")] });
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("El camino.\n```ambience\n{\"mood\":\"travel\"}\n```")] });
        var (music, player, _) = Music();
        var dm = new ReplyDm("¡Emboscada!\n```ambience\n{\"mood\":\"combat\"}\n```");

        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), ambience: music);

        Assert.Equal(["La posada.", "El camino."], chat.Entries.Select(e => e.Text));
        Assert.Equal("travel", Assert.Single(player.Played).Track.Mood);

        chat.Input = "Sigo caminando";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.Equal("¡Emboscada!", chat.Entries[^1].Text);
        Assert.Equal("combat", player.Played[^1].Track.Mood);
        Assert.Equal(new LobbyAmbience("combat", "Combate", AmbienceLibrary.YouTubeUrl(M("combat"))), LobbySnapshot.From(chat).Ambience);

        await chat.LeaveAsync();
        Assert.True(player.Stopped);
    }

    [Fact]
    public void The_players_at_the_table_get_the_mood_and_old_settings_keep_the_music_on()
    {
        var host = new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa · Pícara 5")], code: "K7QM");
        var ana = host.Join("Ana", "K7QM", "Lira").Token!;
        host.Publish(new LobbySnapshot([], new Dictionary<string, LobbySheet>(), false, null, Ambience: LobbyAmbience.From(M("mystery"))));

        var view = host.View(ana)!;
        Assert.Equal("mystery", view.Ambience?.Mood);
        var wire = JsonSerializer.Serialize(view, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"ambience\":{\"mood\":\"mystery\",\"name\":\"Misterio\",\"youTube\":\"https://www.youtube.com/results?", wire);

        var old = JsonSerializer.Deserialize<AppSettings>("{\"VoiceEnabled\":false}")!;
        Assert.True(old.AmbienceEnabled);
        Assert.Equal(0.3, old.AmbienceVolume);
    }

    private (AmbienceViewModel Music, FakeMusic Player, InMemorySettingsStore Settings) Music(AppSettings? settings = null)
    {
        var store = new InMemorySettingsStore { Current = settings ?? new AppSettings() };
        var player = new FakeMusic();
        return (new AmbienceViewModel(new FakeSource(), player, store, new Random(7)), player, store);
    }

    private sealed class SyncProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    private sealed class FakeHttp : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public int Size { get; set; } = 200_000;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new ByteArrayContent(new byte[Size]) });
        }
    }

    /// <summary>Hands back a path named after the track, as if it were already on disk.</summary>
    private sealed class FakeSource : IAmbienceSource
    {
        public Task<string> EnsureAsync(AmbienceTrack track, IProgress<string>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(track.FileName);
    }

    private sealed class SlowSource : IAmbienceSource
    {
        public TaskCompletionSource Release { get; } = new();

        public async Task<string> EnsureAsync(AmbienceTrack track, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
        {
            await Release.Task;
            return track.FileName;
        }
    }

    private sealed class FailingSource : IAmbienceSource
    {
        public Task<string> EnsureAsync(AmbienceTrack track, IProgress<string>? progress = null, CancellationToken cancellationToken = default) =>
            throw new AmbienceException("Sin conexión.");
    }

    private sealed class FakeMusic : IMusicPlayer
    {
        public List<(string Path, bool Loop, double Volume, AmbienceTrack Track)> Played { get; } = [];

        public double Volume { get; private set; }

        public bool Stopped { get; private set; }

        public void Play(string path, bool loop, double volume)
        {
            Played.Add((path, loop, volume, AmbienceLibrary.Tracks.Single(t => t.FileName == path)));
            Volume = volume;
            Stopped = false;
        }

        public void SetVolume(double volume) => Volume = volume;

        public void Stop() => Stopped = true;
    }

    private sealed class ReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
