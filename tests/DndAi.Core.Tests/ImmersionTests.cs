using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The moments that should feel like something: a letter that arrives sealed, falling to 0 hit points, a level, a victory.</summary>
public class ImmersionTests
{
    private sealed class OneReplyDm(string reply) : IDungeonMaster
    {
        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer(campaign);

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default)
        {
            campaign.Transcript.Add(StoredMessage.UserText(text, appNote: appNote));
            return Answer(campaign);
        }

        private Task<DmTurnResult> Answer(Campaign campaign)
        {
            // Stored like the real engines do, so opening the campaign again replays it.
            campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(reply)] });
            return Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
        }
    }

    private const string Letters = "Llega un cuervo.\n"
        + "```handout\n{\"to\": \"Bram\", \"title\": \"Carta del alcalde\", \"text\": \"Vení solo.\"}\n```\n"
        + "```handout\n{\"to\": \"Tor\", \"title\": \"Nota\", \"text\": \"Para Tor.\"}\n```\n"
        + "```handout\n{\"title\": \"Runas\", \"text\": \"Solo el digno entra.\"}\n```";

    [Fact]
    public async Task A_live_letter_for_the_player_s_character_comes_sealed_and_a_replayed_one_never_does()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Tor", Controller = CharacterController.Claude });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new OneReplyDm(Letters)));

        await chat.StartAsync();

        // Bram's letter and the party's wait sealed; the companion's (the DM plays Tor) only goes in Tor's story.
        Assert.True(chat.Letters.HasLetter);
        Assert.Equal("Carta del alcalde", chat.Letters.Letter!.Title);
        Assert.Equal("Para Bram", chat.Letters.Addressee);
        Assert.False(chat.Letters.IsOpen);
        Assert.Equal(1, chat.Letters.MoreWaiting);
        Assert.Equal(["Nota", "Runas"], chat.Party.Single(p => p.Name == "Tor").Handouts.Select(h => h.Title));

        chat.Letters.ReadCommand.Execute(null);
        Assert.True(chat.Letters.IsOpen);
        chat.Letters.PutAwayCommand.Execute(null);
        Assert.Equal("Runas", chat.Letters.Letter!.Title);
        Assert.Equal("Para el grupo", chat.Letters.Addressee);
        Assert.False(chat.Letters.IsOpen);
        Assert.False(chat.Letters.HasMoreWaiting);
        chat.Letters.PutAwayCommand.Execute(null);
        Assert.False(chat.Letters.HasLetter);

        // Opening the campaign again replays the reply: the letters are in the story, never sealed over the chat.
        var again = new ChatViewModel(campaign, new FakeDmFactory(() => null));
        Assert.False(again.Letters.HasLetter);
        Assert.Equal(["Carta del alcalde", "Runas"], again.Party.Single(p => p.Name == "Bram").Handouts.Select(h => h.Title));
    }

    [Fact]
    public void Letters_wait_their_turn_and_get_their_picture_when_it_arrives()
    {
        var tray = new LetterTrayViewModel();
        var map = new Handout("Mapa", "Al norte.", "Lira") { Image = "mapa1.png" };
        tray.Arrive(map);
        for (var i = 0; i < LetterTrayViewModel.MaxWaiting + 3; i++)
            tray.Arrive(new Handout("Nota " + i, "…", null));

        Assert.Equal(LetterTrayViewModel.MaxWaiting, tray.MoreWaiting);
        Assert.False(tray.Letter!.HasImage);

        // A joined player's copy of the picture reached this PC: the letter showing gets it.
        tray.Refresh([map with { ImagePath = "/fotos/mapa1.png" }, new Handout("Otra", "x", null)]);
        Assert.Equal("/fotos/mapa1.png", tray.Letter!.ImagePath);
        Assert.Equal("Para Lira", tray.Addressee);

        // Reading twice does nothing more; putting away shows the next, sealed.
        tray.ReadCommand.Execute(null);
        tray.ReadCommand.Execute(null);
        Assert.True(tray.IsOpen);
        tray.PutAwayCommand.Execute(null);
        Assert.Equal("Nota 0", tray.Letter!.Title);
        Assert.False(tray.IsOpen);
    }

    [Fact]
    public async Task A_joined_player_gets_the_letters_for_their_seat_sealed()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), lobbyServers: (_, _) => new FakeLobbyServer());
        await chat.Lobby.OpenCommand.ExecuteAsync(null);
        var host = chat.Lobby.Host!;
        var ana = host.Join("Ana", host.Code, "Lira").Token!;
        var wire = JsonSerializer.Deserialize<LobbyView>(JsonSerializer.Serialize(host.View(ana), LobbyRpc.Json), LobbyRpc.Json)!;
        var lobby = new FakeRemoteLobby(host);
        var table = new RemoteTableViewModel(lobby, ana, new RemoteState(wire, host.CharacterOf(ana)),
            _ => throw new LobbyException("x"), delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        Assert.False(table.Letters.HasLetter);

        // The DM gives Lira a letter and Bram another: only Lira's reaches Ana's app, sealed.
        table.Start();
        chat.Party.Single(p => p.Name == "Lira").AddHandout(new Handout("Carta de la condesa", "Te espero en la torre.", "Lira"));
        chat.Party.Single(p => p.Name == "Bram").AddHandout(new Handout("Para Bram", "Secreto.", "Bram"));
        chat.Entries.Add(new ChatEntry(ChatAuthor.System, "📜 Lira recibe «Carta de la condesa»."));
        await Until(() => table.Letters.HasLetter);

        Assert.Equal("Carta de la condesa", table.Letters.Letter?.Title);
        Assert.False(table.Letters.HasMoreWaiting);
        Assert.Equal("Para Lira", table.Letters.Addressee);
        await table.DisposeAsync();
    }

    // --- Dramatic moments ----------------------------------------------------------------------------------------------------

    private sealed class ScriptedDm(params string[] replies) : IDungeonMaster
    {
        private readonly Queue<string> _replies = new(replies);

        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer(campaign);

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default)
        {
            campaign.Transcript.Add(StoredMessage.UserText(text, appNote: appNote));
            return Answer(campaign);
        }

        private Task<DmTurnResult> Answer(Campaign campaign)
        {
            var reply = _replies.Dequeue();
            campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(reply)] });
            return Task.FromResult(new DmTurnResult(reply, DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
        }
    }

    [Fact]
    public async Task Falling_to_0_hit_points_is_a_moment_and_the_red_stays_until_the_character_is_up()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Tor", Controller = CharacterController.Claude });
        var dm = new ScriptedDm(
            "El ogro golpea.\n```sheet\n{\"name\": \"Bram\", \"hp\": 0}\n```\n```sheet\n{\"name\": \"Tor\", \"hp\": 0}\n```",
            "Tor te cura.\n```sheet\n{\"name\": \"Bram\", \"hp\": 6}\n```",
            "Ganaron.\n```ambience\n{\"mood\": \"victory\"}\n```");
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm));

        await chat.StartAsync();

        // Only the player's own character is the player's moment; the DM's companion falls in the story.
        Assert.True(chat.Drama.IsFall);
        Assert.Equal("Bram cae", chat.Drama.Moment!.Title);
        Assert.True(chat.Drama.IsDying);
        Assert.Equal("Bram está a 0 PV: salvaciones de muerte", chat.Drama.Dying);

        // Opening the campaign again: no moment, but Bram is still down.
        var again = new ChatViewModel(campaign, new FakeDmFactory(() => null));
        Assert.False(again.Drama.HasMoment);
        Assert.True(again.Drama.IsDying);

        chat.Input = "Me levanto.";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.False(chat.Drama.IsDying);

        chat.Input = "¡Lo logramos!";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.True(chat.Drama.IsVictory);
        Assert.Equal("¡Victoria!", chat.Drama.Moment!.Title);
    }

    [Fact]
    public async Task A_moment_goes_after_a_while_or_when_clicked_and_a_newer_one_stays()
    {
        var gates = new List<TaskCompletionSource>();
        var drama = new DramaViewModel((_, token) =>
        {
            var gate = new TaskCompletionSource();
            token.Register(() => gate.TrySetCanceled());
            gates.Add(gate);
            return gate.Task;
        });

        drama.Show(DramaMoment.LevelUp("Lira", 4));
        Assert.True(drama.IsLevelUp);
        Assert.Equal("¡Nivel 4!", drama.Moment!.Title);
        Assert.Equal("Lira", drama.Moment.Subtitle);

        // A victory comes before the first one ends: the first one's time does not take it away.
        drama.Show(DramaMoment.Victory);
        gates[0].TrySetResult();
        await Task.Yield();
        Assert.True(drama.IsVictory);
        gates[1].TrySetResult();
        await Task.Delay(10);
        Assert.False(drama.HasMoment);

        drama.Show(DramaMoment.Fall(["Bram", "Lira", "Tor"]));
        Assert.Equal("Bram, Lira y Tor caen", drama.Moment!.Title);
        drama.DismissCommand.Execute(null);
        Assert.False(drama.HasMoment);

        drama.SetDying(["Bram", "Lira"]);
        Assert.Equal("Bram y Lira están a 0 PV: salvaciones de muerte", drama.Dying);
        drama.SetDying([]);
        Assert.False(drama.IsDying);
    }

    [Fact]
    public async Task A_joined_player_sees_their_own_fall_level_up_and_the_victory()
    {
        var host = new LobbyHost("La cripta", [new LobbySeat("Lira", "Elfa · Pícara 5")], code: "K7QM2X");
        LobbySnapshot State(int hitPoints, int level = 1, string? mood = null) => new(
            [new LobbyEntry("dm", "La niebla cubre el valle.")], new Dictionary<string, LobbySheet>(), false, null,
            new Dictionary<string, Character> { ["Lira"] = CharacterTests.Bram() with { Name = "Lira", CurrentHitPoints = hitPoints, Level = level } },
            Ambience: mood is null ? null : new LobbyAmbience(mood, mood, null));
        host.Publish(State(9));
        var lobby = new FakeRemoteLobby(host);
        var token = await lobby.JoinAsync("Ana", "K7QM2X", "Lira");
        var table = new RemoteTableViewModel(lobby, token, await lobby.StateAsync(token, null),
            _ => throw new LobbyException("x"), delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        table.Start();

        host.Publish(State(0));
        await Until(() => table.Drama.IsFall);
        Assert.Equal("Lira cae", table.Drama.Moment!.Title);
        Assert.True(table.Drama.IsDying);

        host.Publish(State(5, level: 2));
        await Until(() => table.Drama.IsLevelUp);
        Assert.Equal("¡Nivel 2!", table.Drama.Moment!.Title);
        Assert.False(table.Drama.IsDying);

        host.Publish(State(5, level: 2, mood: "victory"));
        await Until(() => table.Drama.IsVictory);
        await table.DisposeAsync();
    }

    private static async Task Until(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > until)
                throw new TimeoutException("Nothing came.");
            await Task.Delay(20);
        }
    }
}
