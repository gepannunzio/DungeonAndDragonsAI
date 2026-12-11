using System.Collections.ObjectModel;
using DndAi.Core.Ambience;
using DndAi.Core.Audio;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>Sounds, dice with their shapes, the music under the voice, the roll history, the transcript and its search.</summary>
public sealed class TableFeelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dndai-feel-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    // --- Sounds -------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(SoundEffect.DiceRoll)]
    [InlineData(SoundEffect.Critical)]
    [InlineData(SoundEffect.Fumble)]
    [InlineData(SoundEffect.Page)]
    [InlineData(SoundEffect.CombatStart)]
    [InlineData(SoundEffect.LevelUp)]
    [InlineData(SoundEffect.Letter)]
    [InlineData(SoundEffect.Attention)]
    [InlineData(SoundEffect.Heartbeat)]
    [InlineData(SoundEffect.Hit)]
    [InlineData(SoundEffect.Heal)]
    public void Every_sound_is_made_short_clean_and_the_same_each_time(SoundEffect effect)
    {
        var sound = SoundSynth.Make(effect);

        Assert.Equal(SoundSynth.SampleRate, sound.SampleRate);
        Assert.InRange(sound.Samples.Length, SoundSynth.SampleRate / 10, SoundSynth.SampleRate * 4);
        Assert.All(sound.Samples, s => Assert.InRange(s, -1f, 1f));
        Assert.True(sound.Samples.Max(Math.Abs) > 0.5f);
        // It fades in and out, so it never clicks.
        Assert.True(Math.Abs(sound.Samples[0]) < 0.01f && Math.Abs(sound.Samples[^1]) < 0.01f);
        Assert.Equal(sound.Samples, SoundSynth.Make(effect).Samples);
    }

    [Fact]
    public void Dice_sound_different_on_each_throw()
    {
        var throws = Enumerable.Range(0, SoundSynth.DiceVariants).Select(v => SoundSynth.Make(SoundEffect.DiceRoll, v).Samples).ToList();

        Assert.NotEqual(throws[0], throws[1]);
        Assert.NotEqual(throws[1], throws[2]);
    }

    [Fact]
    public void The_library_writes_each_sound_once_as_a_wav()
    {
        var library = new SoundEffectsLibrary(_root);

        var path = library.PathOf(SoundEffect.Critical);
        var written = File.GetLastWriteTimeUtc(path);
        var again = library.PathOf(SoundEffect.Critical);

        Assert.Equal(path, again);
        Assert.Equal(written, File.GetLastWriteTimeUtc(again));
        Assert.EndsWith($"-v{SoundSynth.Version}.wav", path);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(bytes, 8, 4));
        Assert.NotEqual(library.PathOf(SoundEffect.DiceRoll, 0), library.PathOf(SoundEffect.DiceRoll, 1));
        Assert.Empty(Directory.GetFiles(_root, "*.part"));
    }

    [Fact]
    public void A_blow_or_a_healing_on_the_board_sounds_only_when_it_happens_now()
    {
        var sounds = new RecordingSounds();
        var previous = Sfx.Player;
        Sfx.Player = sounds;
        try
        {
            static BoardUpdate Fight(int hp) => BoardBlock.Parse(
                $$"""{"map": {"width": 6, "height": 4}, "tokens": [{"id": "bram", "name": "Bram", "side": "party", "pos": "B2", "hp": {{hp}}, "max_hp": 24}]}""", null)!;
            var board = new CombatBoardViewModel(_ => false, (_, _) => { });
            board.Apply(Fight(20));
            board.Apply(Fight(12), live: true);
            Assert.Contains(SoundEffect.Hit, sounds.Played);
            board.Apply(Fight(18), live: true);
            Assert.Contains(SoundEffect.Heal, sounds.Played);
        }
        finally
        {
            Sfx.Player = previous;
        }
    }

    private sealed class RecordingSounds : ISoundEffectsPlayer
    {
        public List<SoundEffect> Played { get; } = [];

        public void Play(SoundEffect effect)
        {
            lock (Played)
                Played.Add(effect);
        }
    }

    // --- Dice ---------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(4, "d4")]
    [InlineData(6, "d6")]
    [InlineData(8, "d8")]
    [InlineData(10, "d10")]
    [InlineData(100, "d10")]
    [InlineData(12, "d12")]
    [InlineData(20, "d20")]
    [InlineData(3, "d20")]
    public void Each_die_has_its_shape(int sides, string shape) => Assert.Equal(shape, new DieFace(sides, "1").Shape);

    [Fact]
    public void Landed_dice_show_what_fell_the_dropped_ones_faint_and_a_natural_20_marked()
    {
        var advantage = new DiceRoll(new DiceExpression(1, 20, 3), [7, 20], [20], RollMode.Advantage);
        Assert.Equal([new DieFace(20, "7", Kept: false), new DieFace(20, "20", Outcome: DieOutcome.Critical)], DieFace.Of(advantage));

        var fumble = new DiceRoll(new DiceExpression(1, 20), [1], [1]);
        Assert.True(DieFace.Of(fumble).Single().IsFumble);

        // A 20 on one of several d20s is just a 20.
        var several = new DiceRoll(new DiceExpression(2, 20), [20, 5], [20, 5]);
        Assert.All(DieFace.Of(several), f => Assert.Equal(DieOutcome.Plain, f.Outcome));

        var keep = new DiceRoll(new DiceExpression(4, 6, 0, 3), [1, 6, 4, 2], [6, 4, 2]);
        Assert.Equal([false, true, true, true], DieFace.Of(keep).Select(f => f.Kept));

        var manual = DiceRoller.Manual(new DiceExpression(1, 20, 2), 14);
        Assert.Equal([new DieFace(20, "12")], DieFace.Of(manual));

        var pile = new DiceRoll(new DiceExpression(14, 6), Enumerable.Repeat(3, 14).ToList(), Enumerable.Repeat(3, 14).ToList());
        Assert.Equal(10, DieFace.Of(pile, 10).Count);
    }

    [Fact]
    public async Task The_tray_shows_every_die_marks_a_natural_20_and_plays_its_sounds()
    {
        var sounds = new RecordingSounds();
        var previous = Sfx.Player;
        Sfx.Player = sounds;
        try
        {
            var queue = new Queue<int>(Enumerable.Repeat(9, DiceTrayViewModel.AnimationFrames).Concat([20]));
            var tray = new DiceTrayViewModel(new DiceRoller(_ => queue.Dequeue()), _ => { }, _ => Task.CompletedTask);
            tray.SelectDieCommand.Execute(6);
            tray.AddDieCommand.Execute(null);
            tray.AddDieCommand.Execute(null);
            Assert.Equal(3, tray.Faces.Count);
            Assert.All(tray.Faces, f => Assert.Equal("d6", f.Shape));

            tray.SelectDieCommand.Execute(20);
            tray.RemoveDieCommand.Execute(null);
            tray.RemoveDieCommand.Execute(null);
            await tray.RollCommand.ExecuteAsync(null);

            Assert.Equal(DieOutcome.Critical, tray.Outcome);
            Assert.Equal([new DieFace(20, "20", Outcome: DieOutcome.Critical)], tray.Faces);
            lock (sounds.Played)
            {
                Assert.Contains(SoundEffect.DiceRoll, sounds.Played);
                Assert.Contains(SoundEffect.Critical, sounds.Played);
            }

            // Setting up the next roll puts the dice back.
            tray.Prepare("Bram, Sigilo", new DiceExpression(1, 20, 3));
            Assert.Equal(DieOutcome.Plain, tray.Outcome);
            Assert.Equal([new DieFace(20, "20")], tray.Faces);
        }
        finally
        {
            Sfx.Player = previous;
        }
    }

    [Fact]
    public async Task A_fight_starting_and_a_letter_arriving_sound_in_the_chat()
    {
        var sounds = new RecordingSounds();
        var previous = Sfx.Player;
        Sfx.Player = sounds;
        try
        {
            var campaign = TestData.NewCampaign();
            campaign.Party.Add(CharacterTests.Bram());
            const string reply = "¡Emboscada!\n```board\n{\"turn\":\"bram\",\"tokens\":[{\"id\":\"bram\",\"name\":\"Bram\",\"side\":\"party\",\"pos\":\"C3\"}]}\n```\n"
                + "```handout\n{\"to\": \"Bram\", \"title\": \"Carta\", \"text\": \"Vení solo.\"}\n```";
            var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new ReplyDm(reply)));
            chat.Input = "Sigo el camino";
            await chat.SendCommand.ExecuteAsync(null);

            Assert.True(chat.Board.IsActive);
            lock (sounds.Played)
            {
                Assert.Contains(SoundEffect.CombatStart, sounds.Played);
                Assert.Contains(SoundEffect.Letter, sounds.Played);
            }
        }
        finally
        {
            Sfx.Player = previous;
        }
    }

    [Fact]
    public async Task The_joined_player_hears_a_fight_start_and_a_letter_arrive()
    {
        var sounds = new RecordingSounds();
        var previous = Sfx.Player;
        Sfx.Player = sounds;
        try
        {
            var lira = CharacterTests.Bram() with { Name = "Lira" };
            LobbySnapshot Snapshot(LobbyBoard? board, params Handout[] handouts)
            {
                var sheet = new CharacterSheetViewModel(lira);
                foreach (var handout in handouts)
                    sheet.AddHandout(handout);
                return new LobbySnapshot([new LobbyEntry("dm", "La niebla cubre el valle.")],
                    new Dictionary<string, LobbySheet> { ["Lira"] = LobbySheet.From(sheet) }, false, null,
                    new Dictionary<string, Character> { ["Lira"] = lira }, board);
            }
            var host = new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa · Pícara 5")], code: "K7QM2X");
            host.Publish(Snapshot(null));
            var lobby = new FakeRemoteLobby(host);
            var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
            var table = new RemoteTableViewModel(lobby, token, await lobby.StateAsync(token, null),
                _ => Task.FromException<IRemoteLobby>(new LobbyException("Sin internet.")), delay: (_, _) => Task.CompletedTask,
                trayDelay: _ => Task.CompletedTask);
            table.Start();

            var state = new BoardState { Turn = "lira", Tokens = [new BoardToken { Id = "lira", Name = "Lira", Side = TokenSide.Party, Pos = new GridPos(1, 1) }] };
            host.Publish(Snapshot(LobbyBoard.From(state), new Handout("Carta", "Vení solo.", "Lira")));
            for (var i = 0; i < 250 && !(table.Board.IsActive && table.Sheet!.Handouts.Count == 1); i++)
                await Task.Delay(20);

            Assert.True(table.Board.IsActive);
            Assert.Single(table.Sheet!.Handouts);
            lock (sounds.Played)
            {
                Assert.Contains(SoundEffect.CombatStart, sounds.Played);
                Assert.Contains(SoundEffect.Letter, sounds.Played);
            }
            await table.DisposeAsync();
        }
        finally
        {
            Sfx.Player = previous;
        }
    }

    // --- Music under the voice ----------------------------------------------------------------------------------------------

    private sealed class DuckingMusic : IMusicPlayer
    {
        public List<bool> Ducks { get; } = [];

        public void Play(string path, bool loop, double volume)
        {
        }

        public void SetVolume(double volume)
        {
        }

        public void Stop()
        {
        }

        public void SetDucked(bool ducked) => Ducks.Add(ducked);
    }

    private sealed class HoldingSpeaker : ISpeaker
    {
        public TaskCompletionSource Done { get; } = new();

        public IReadOnlyList<VoiceInfo> Voices => [];

        public Task SpeakAsync(string text, string? voiceId, double rate, CancellationToken cancellationToken = default) =>
            Done.Task.WaitAsync(cancellationToken);
    }

    [Fact]
    public async Task The_music_plays_softer_while_the_DM_speaks()
    {
        var music = new DuckingMusic();
        var store = new InMemorySettingsStore();
        var speaker = new HoldingSpeaker();
        var narrator = new NarratorViewModel(speaker, store.Load);
        var ambience = new AmbienceViewModel(null, music, store);
        ambience.Follow(narrator);

        var reading = narrator.ReadNewAsync("La puerta cruje.");
        for (var i = 0; i < 200 && !narrator.IsSpeaking; i++)
            await Task.Delay(10);
        Assert.True(ambience.IsDucked);
        speaker.Done.SetResult();
        await reading;

        Assert.False(ambience.IsDucked);
        Assert.Equal([true, false], music.Ducks);

        // Not when the player turned it off.
        store.Current = store.Current with { DuckMusicForVoice = false };
        ambience.SetDucked(true);
        Assert.False(ambience.IsDucked);
        Assert.Equal([true, false], music.Ducks);
    }

    // --- Roll history -------------------------------------------------------------------------------------------------------

    private static LobbyDiceRoll TableRoll(long id, string roller, int face, bool critical = false) =>
        new(id, roller, "Ataque", "d20+5", [face], face + 5, $"🎲 Ataque: d20+5 = {face + 5} ({face}+5)", Critical: critical);

    [Fact]
    public void The_history_keeps_every_roll_newest_first_and_filters_them()
    {
        var history = new RollHistoryViewModel(() => new DateTimeOffset(2026, 12, 10, 21, 4, 0, TimeSpan.Zero));
        Assert.True(history.IsEmpty);
        Assert.Equal("Historial de tiradas", history.Header);

        history.AddOwn(new DiceRoll(new DiceExpression(1, 20, 3), [12], [12]), "Sigilo");
        history.AddTable([TableRoll(1, "Lira (Ana)", 20, critical: true), TableRoll(2, "Bram (Juan)", 4)], r => r.Roller == "Bram (Juan)");
        // The same rolls again with the next view: nothing new.
        history.AddTable([TableRoll(1, "Lira (Ana)", 20, critical: true), TableRoll(2, "Bram (Juan)", 4)], r => r.Roller == "Bram (Juan)");

        Assert.Equal(["Bram (Juan)", "Lira (Ana)", "Vos"], history.Shown.Select(r => r.Who));
        Assert.Equal("Sigilo: d20+3 = 15 (12+3)", history.Shown[^1].Text);
        Assert.Equal("Historial de tiradas (3)", history.Header);
        Assert.True(history.Shown[1].IsCritical);

        history.Filter = history.Filters.Single(f => f.Value == RollHistoryFilter.Mine);
        Assert.Equal(["Bram (Juan)", "Vos"], history.Shown.Select(r => r.Who));
        history.Filter = history.Filters.Single(f => f.Value == RollHistoryFilter.Criticals);
        Assert.Equal(["Lira (Ana)"], history.Shown.Select(r => r.Who));

        history.ClearCommand.Execute(null);
        Assert.True(history.IsEmpty);
    }

    [Fact]
    public void The_history_drops_the_oldest_rolls_past_its_limit()
    {
        var history = new RollHistoryViewModel();
        for (var i = 0; i < RollHistoryViewModel.Max + 5; i++)
            history.AddOwn(new DiceRoll(new DiceExpression(1, 6), [i % 6 + 1], [i % 6 + 1]), $"Tirada {i}");

        Assert.Equal(RollHistoryViewModel.Max, history.Count);
        Assert.Equal(RollHistoryViewModel.Max, history.Shown.Count);
        Assert.StartsWith($"Tirada {RollHistoryViewModel.Max + 4}:", history.Shown[0].Text);
        Assert.StartsWith("Tirada 5:", history.Shown[^1].Text);
    }

    [Fact]
    public async Task The_chat_puts_the_players_rolls_in_its_history()
    {
        var chat = new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => null), delay: _ => Task.CompletedTask);

        await chat.Dice.RollCommand.ExecuteAsync(null);

        Assert.Equal("Vos", chat.History.Shown.Single().Who);
        Assert.True(chat.History.Shown.Single().Mine);
    }

    // --- Transcript and search ----------------------------------------------------------------------------------------------

    private static ObservableCollection<ChatEntry> Lines(int count) =>
        new(Enumerable.Range(0, count).Select(i => new ChatEntry(ChatAuthor.DungeonMaster, $"Mensaje {i}")));

    [Fact]
    public void A_long_transcript_opens_on_its_last_page_and_older_ones_come_in_on_request()
    {
        var all = Lines(150);
        var window = new TranscriptWindow(all, pageSize: 60);

        Assert.Equal(60, window.Items.Count);
        Assert.Equal("Mensaje 90", window.Items[0].Text);
        Assert.Equal(90, window.Hidden);
        Assert.Equal("Ver 60 mensajes anteriores (quedan 90)", window.MoreText);

        all.Add(new ChatEntry(ChatAuthor.Player, "Nuevo"));
        Assert.Equal("Nuevo", window.Items[^1].Text);

        window.ShowMoreCommand.Execute(null);
        Assert.Equal("Mensaje 30", window.Items[0].Text);
        Assert.Equal("Mensaje 31", window.Items[1].Text);
        window.Reveal(all[3]);
        Assert.Equal("Mensaje 3", window.Items[0].Text);
        Assert.Equal(3, window.Hidden);
        window.ShowMoreCommand.Execute(null);
        Assert.False(window.HasHidden);
        Assert.Equal(all, window.Items);
    }

    [Fact]
    public void A_rebuilt_transcript_shows_its_last_page_once_it_is_filled()
    {
        var all = Lines(10);
        var window = new TranscriptWindow(all, pageSize: 5);

        all.Clear();
        for (var i = 0; i < 40; i++)
            all.Add(new ChatEntry(ChatAuthor.Player, $"Otro {i}"));
        Assert.Empty(window.Items);
        window.ShowLatest();

        Assert.Equal(["Otro 35", "Otro 36", "Otro 37", "Otro 38", "Otro 39"], window.Items.Select(e => e.Text));
    }

    [Fact]
    public void Search_finds_words_without_minding_accents_and_steps_through_them()
    {
        var all = new ObservableCollection<ChatEntry>(
        [
            new(ChatAuthor.DungeonMaster, "El dragón duerme."),
            new(ChatAuthor.Player, "Me acerco al DRAGON"),
            new(ChatAuthor.DungeonMaster, "Nada."),
            new(ChatAuthor.DungeonMaster, "El dragon abre un ojo."),
        ]);
        var window = new TranscriptWindow(all, pageSize: 1);
        var search = new ChatSearchViewModel(all, window);

        search.OpenCommand.Execute(null);
        search.Query = "d";
        Assert.Null(search.Term);
        Assert.Equal("Escribí al menos 2 letras", search.ResultText);

        search.Query = "dragón";
        Assert.Equal(3, search.HitCount);
        // It starts at the newest.
        Assert.Same(all[3], search.Focused);
        Assert.Equal("3 de 3", search.ResultText);
        search.PreviousCommand.Execute(null);
        Assert.Same(all[1], search.Focused);
        search.PreviousCommand.Execute(null);
        Assert.Same(all[0], search.Focused);
        // An old message comes into the window.
        Assert.Same(all[0], window.Items[0]);
        search.PreviousCommand.Execute(null);
        Assert.Same(all[3], search.Focused);
        search.NextCommand.Execute(null);
        Assert.Same(all[0], search.Focused);

        all.Add(new ChatEntry(ChatAuthor.DungeonMaster, "Otro dragón."));
        Assert.Equal(4, search.HitCount);
        Assert.Same(all[0], search.Focused);

        search.Query = "unicornio";
        Assert.Equal("Sin resultados", search.ResultText);
        Assert.Null(search.Focused);

        search.CloseCommand.Execute(null);
        Assert.Null(search.Term);
        Assert.Equal("", search.Query);
    }

    [Fact]
    public void Search_marks_each_place_the_words_appear()
    {
        Assert.Equal([(3, 6), (21, 6)], ChatSearchViewModel.FindAll("El dragón duerme; el DRAGON ruge.", "dragon"));
        Assert.Empty(ChatSearchViewModel.FindAll("Nada", "dragon"));
        Assert.Empty(ChatSearchViewModel.FindAll("Nada", null));
    }

    [Fact]
    public void The_screens_draw_the_end_of_the_transcript()
    {
        var campaign = TestData.NewCampaign();
        for (var i = 0; i < 100; i++)
        {
            campaign.Transcript.Add(Conversation.StoredMessage.UserText($"Paso {i}"));
            campaign.Transcript.Add(new Conversation.StoredMessage
            {
                Role = Conversation.MessageRole.Assistant, Blocks = [Conversation.StoredBlock.FromText($"Respuesta {i}")],
            });
        }

        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null));

        Assert.Equal(200, chat.Entries.Count);
        Assert.Equal(TranscriptWindow.PageSize, chat.Transcript.Items.Count);
        Assert.Equal("Respuesta 99", chat.Transcript.Items[^1].Text);
        chat.Search.OpenCommand.Execute(null);
        chat.Search.Query = "Paso 3";
        Assert.Equal(11, chat.Search.HitCount);
        // The oldest hit is brought onto the screen.
        chat.Search.NextCommand.Execute(null);
        Assert.Same(chat.Search.Focused, chat.Transcript.Items[0]);
        Assert.Equal("Paso 3", chat.Search.Focused!.Text);
    }

    // --- Settings -----------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_chat_size_shows_as_it_moves_and_the_new_settings_are_kept()
    {
        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var applied = new List<Appearance>();
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add);
        Assert.Equal(18, vm.ChatFontSize);
        Assert.True(vm.LiveNarration && vm.DuckMusicForVoice && vm.SoundEffectsEnabled && vm.AttentionAlerts);

        vm.ChatFontSize = 22.4;
        Assert.Equal(22, applied[^1].ChatFontSize);
        vm.CancelCommand.Execute(null);
        Assert.Equal(18, applied[^1].ChatFontSize);

        var again = new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add)
        {
            ChatFontSize = 40, LiveNarration = false, DuckMusicForVoice = false, SoundEffectsEnabled = false, SoundEffectsVolume = 0.25,
            AttentionAlerts = false,
        };
        Assert.Equal("25%", again.SoundEffectsVolumeText);
        again.SaveCommand.Execute(null);
        var saved = store.Load();
        Assert.Equal(Appearance.MaxChatFontSize, saved.ChatFontSize);
        Assert.Equal(Appearance.MaxChatFontSize, Appearance.From(saved).ChatFontSize);
        Assert.False(saved.LiveNarration || saved.DuckMusicForVoice || saved.SoundEffectsEnabled || saved.AttentionAlerts);
        Assert.Equal(0.25, saved.SoundEffectsVolume);

        // Anything odd in the file falls back to the usual size.
        Assert.Equal(18, Appearance.ClampChatFontSize(double.NaN));
        Assert.Equal(18, Appearance.ClampChatFontSize(0));
        Assert.Equal(Appearance.MinChatFontSize, Appearance.ClampChatFontSize(3));
    }

    // --- Attention ----------------------------------------------------------------------------------------------------------

    private sealed class ReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) => Answer();

        private Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }

    [Fact]
    public async Task A_reply_from_the_DM_asks_for_the_players_attention()
    {
        var reasons = new List<AttentionReason>();
        void Record(AttentionReason reason)
        {
            lock (reasons)
                reasons.Add(reason);
        }
        Attention.Requested += Record;
        try
        {
            var chat = new ChatViewModel(TestData.NewCampaign(), new FakeDmFactory(() => new ReplyDm("Llueve.")));
            chat.Input = "Miro el cielo";
            await chat.SendCommand.ExecuteAsync(null);
        }
        finally
        {
            Attention.Requested -= Record;
        }

        lock (reasons)
            Assert.Contains(AttentionReason.DmReplied, reasons);
    }
}
