using DndAi.Core.Campaigns;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>«Ana está escribiendo…» and the green dots of who is at the table.</summary>
public class PresenceTests
{
    private const string Code = "K7QM2X";

    private static readonly LobbySeat[] Seats = [new("Lira", "Elfa · Pícara 5"), new("Kael", "Enano · Clérigo 5"), new("Bram", "Humano · Guerrero 5")];

    [Fact]
    public void At_a_claude_table_the_others_see_who_is_writing_and_who_is_there()
    {
        var now = new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);
        var host = new LobbyHost("La cripta", Seats, code: Code, clock: () => now, hostSeat: "Bram");
        var ana = host.Join("Ana", Code, "Lira").Token!;
        var bruno = host.Join("Bruno", Code, "Kael").Token!;
        var before = host.View(bruno)!.Revision;

        Assert.True(host.Typing(ana, true).Ok);
        var seen = host.View(bruno)!;
        Assert.Equal([new LobbyTyping("Lira (Ana)")], seen.Typing);
        Assert.True(seen.Revision > before);
        // Nobody sees themself writing.
        Assert.Null(host.View(ana)!.Typing);
        Assert.Equal("Lira (Ana) está escribiendo…", TypingText.In(host.TypingForHost(), null));

        // Keeping on typing only renews the mark: nobody is woken for it.
        Assert.True(host.Typing(ana, true).Ok);
        Assert.Equal(seen.Revision, host.View(bruno)!.Revision);

        // The host writes as their character.
        host.HostTyping(true);
        Assert.Contains(new LobbyTyping("Bram"), host.View(ana)!.Typing!);
        Assert.Equal("Lira (Ana) y Bram están escribiendo…", TypingText.In(host.View(bruno)!.Typing, null));
        host.HostTyping(false);

        // At a table Claude runs there are no private channels to write in.
        Assert.False(host.Typing(bruno, true, LobbyHost.DmChannel).Ok);
        Assert.False(host.Typing(bruno, true, "Lira").Ok);

        // The line goes: she is not writing any more.
        Assert.True(host.Say(ana, "Abro la puerta.").Ok);
        Assert.Null(host.View(bruno)!.Typing);
        Assert.Empty(host.TypingForHost());

        // Everyone is listed with a dot; Ana's page goes quiet and her dot goes out, the host's never does.
        var people = host.View(bruno)!.People!;
        Assert.Equal(["Anfitrión (Bram)", "Ana (Lira)", "Bruno (Kael)"], people.Select(p => p.Name));
        Assert.All(people, p => Assert.True(p.Online));
        Assert.Equal(host.View(bruno)!.Players, people.Select(p => p.Name));
        now += LobbyHost.ConnectedWindow + TimeSpan.FromSeconds(1);
        people = host.View(bruno)!.People!;
        Assert.Equal([true, false, true], people.Select(p => p.Online));

        // A page that closed mid-word stops showing after a while, and the others are told.
        Assert.True(host.Typing(ana, true).Ok);
        Assert.False(host.ExpireTyping());
        now += LobbyHost.TypingWindow + TimeSpan.FromSeconds(1);
        Assert.Null(host.View(bruno)!.Typing);
        var revision = host.View(bruno)!.Revision;
        Assert.True(host.ExpireTyping());
        Assert.True(host.View(bruno)!.Revision > revision);

        // Leaving takes the mark too.
        Assert.True(host.Typing(ana, true).Ok);
        host.Leave(ana);
        Assert.Null(host.View(bruno)!.Typing);
        Assert.False(host.Typing(ana, true).Ok);
    }

    [Fact]
    public async Task The_host_typing_in_the_chat_reaches_the_others_and_stops_when_the_message_goes()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null), settings: () => new Settings.AppSettings(),
            lobbyServers: (_, _) => new FakeLobbyServer());
        chat.Lobby.HostSeat = "Bram";
        await chat.Lobby.OpenCommand.ExecuteAsync(null);
        var host = chat.Lobby.Host!;
        var ana = host.Join("Ana", host.Code, "Lira").Token!;

        // Alone at the table, typing tells nobody anything.
        Assert.Null(chat.TypingLine);
        chat.Input = "Miro alrededor";
        Assert.Equal([new LobbyTyping("Bram")], host.View(ana)!.Typing);
        Assert.True(host.Typing(ana, true).Ok);
        Assert.Equal("Lira (Ana) está escribiendo…", chat.TypingLine);
        chat.Input = "";
        Assert.Null(host.View(ana)!.Typing);
    }

    private static async Task<(DmTableViewModel Table, LobbyHost Host, string Ana, string Bruno)> HumanTable()
    {
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var bruno = host.Join("Bruno", Code, null).Token!;
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "Mina perdida", StartingLevel = 3, Dm = DmKind.Human, Edition = RulesEdition.Revised2024 },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        campaign.Party.Add(CharacterTests.Bram());
        var table = new DmTableViewModel(campaign, new DiceRoller(_ => 12), _ => Task.CompletedTask, room, save: _ => Task.CompletedTask);
        Assert.True(host.ChooseSeat(ana, "Lira").Ok);
        Assert.True(host.ChooseSeat(bruno, "Bram").Ok);
        return (table, host, ana, bruno);
    }

    [Fact]
    public async Task At_a_table_a_person_runs_writing_shows_only_in_its_channel()
    {
        var (table, host, ana, bruno) = await HumanTable();
        var mesa = table.Channels[0];
        var lira = table.Channels.Single(c => c.Seat == "Lira");
        var bram = table.Channels.Single(c => c.Seat == "Bram");

        // Ana writes to the DM alone: the DM sees it in her channel, Bruno nothing.
        Assert.True(host.Typing(ana, true, LobbyHost.DmChannel).Ok);
        Assert.Null(table.TypingLine);
        table.SelectedChannel = lira;
        Assert.Equal("Lira (Ana) está escribiendo…", table.TypingLine);
        Assert.Null(host.View(bruno)!.Typing);

        // A whisper: only its character's player sees it coming, in the whisper with Lira.
        Assert.True(host.Typing(ana, true, "bram").Ok);
        Assert.Equal([new LobbyTyping("Lira (Ana)", "Lira")], host.View(bruno)!.Typing);
        Assert.Null(table.TypingLine);
        Assert.False(host.Typing(ana, true, "Nadie").Ok);
        Assert.False(host.Typing(ana, true, "Lira").Ok);
        Assert.True(host.Typing(ana, false).Ok);

        // The DM writes in Lira's channel: only Ana sees it, in her channel with the DM.
        table.Input = "Escuchás pasos detrás tuyo";
        Assert.Equal([new LobbyTyping(LobbyHost.DmTyping, LobbyHost.DmChannel)], host.View(ana)!.Typing);
        Assert.Null(host.View(bruno)!.Typing);
        // Still writing, now to Bram.
        table.SelectedChannel = bram;
        Assert.Null(host.View(ana)!.Typing);
        Assert.Equal([new LobbyTyping(LobbyHost.DmTyping, LobbyHost.DmChannel)], host.View(bruno)!.Typing);
        // At the table, everyone.
        table.SelectedChannel = mesa;
        Assert.Equal([new LobbyTyping(LobbyHost.DmTyping)], host.View(ana)!.Typing);
        Assert.Equal([new LobbyTyping(LobbyHost.DmTyping)], host.View(bruno)!.Typing);
        // The whispers are only read: no mark there.
        table.SelectedChannel = table.Channels.Single(c => c.IsWhispers);
        Assert.Null(host.View(ana)!.Typing);
        table.SelectedChannel = mesa;
        table.SendCommand.Execute(null);
        Assert.Null(host.View(ana)!.Typing);

        // The DM's header lists the players with their dots.
        Assert.True(table.HasPeople);
        Assert.Equal(["Ana (Lira)", "Bruno (Bram)"], table.People.Select(p => p.Name));
        Assert.All(table.People, p => Assert.True(p.Online));
    }

    [Fact]
    public async Task A_joined_app_tells_the_table_where_its_player_writes_and_shows_who_writes()
    {
        var (table, host, ana, bruno) = await HumanTable();
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask,
            imageFolder: Path.Combine(Path.GetTempPath(), "dndai-presence-" + Guid.NewGuid().ToString("N")));
        Assert.Equal(["Anfitrión (DM)", "Ana (Lira)", "Bruno (Bram)"], remote.People.Select(p => p.Name));

        remote.Input = "Me escondo";
        Assert.Equal([(true, (string?)null)], lobby.TypingSent);
        remote.Input = "Me escondo detrás";
        Assert.Single(lobby.TypingSent);
        Assert.Equal([new LobbyTyping("Lira (Ana)")], host.View(bruno)!.Typing);

        // To the DM alone: the mark moves with the channel.
        remote.ToDm = true;
        Assert.Equal((true, LobbyHost.DmChannel), lobby.TypingSent[^1]);
        Assert.Null(host.View(bruno)!.Typing);
        table.SelectedChannel = table.Channels.Single(c => c.Seat == "Lira");
        Assert.Equal("Lira (Ana) está escribiendo…", table.TypingLine);
        remote.Input = "";
        Assert.Equal((false, LobbyHost.DmChannel), lobby.TypingSent[^1]);

        // Bruno whispers to Lira: Ana sees it in that whisper only.
        Assert.True(host.Typing(bruno, true, "Lira").Ok);
        remote.Start();
        var whisper = await WaitFor(() => remote.Channels.FirstOrDefault(c => c.Kind == RemoteChannelKind.Whisper && c.With == "Bram"));
        Assert.Equal(RemoteChannelKind.Dm, remote.SelectedChannel.Kind);
        Assert.Null(remote.TypingLine);
        remote.SelectedChannel = whisper;
        Assert.Equal("Bram (Bruno) está escribiendo…", await WaitFor(() => remote.TypingLine));
        // Back at the table: nobody writes there.
        remote.ToDm = false;
        Assert.Null(remote.TypingLine);
        await remote.DisposeAsync();
    }

    [Fact]
    public void The_signal_sends_only_changes_renews_while_typing_and_stops_by_itself()
    {
        var now = DateTimeOffset.UnixEpoch;
        var sent = new List<(bool, string?)>();
        TaskCompletionSource? idle = null;
        var signal = new TypingSignal((on, channel) =>
        {
            sent.Add((on, channel));
            return Task.CompletedTask;
        }, () => now, (_, token) =>
        {
            idle = new TaskCompletionSource();
            token.Register(() => idle.TrySetCanceled());
            return idle.Task;
        });

        signal.Typed("H");
        signal.Typed("Ho");
        signal.Typed("Hol");
        Assert.Equal([(true, (string?)null)], sent);
        now += TypingSignal.RenewEvery;
        signal.Typed("Hola");
        Assert.Equal(2, sent.Count);
        // Another channel goes at once.
        signal.Typed("Hola", "dm");
        Assert.Equal((true, "dm"), sent[^1]);
        // Nothing for a while: off.
        idle!.SetResult();
        Assert.Equal((false, "dm"), sent[^1]);
        Assert.False(signal.IsOn);
        signal.Typed("Hola de nuevo");
        Assert.Equal((true, (string?)null), sent[^1]);
        signal.Typed("   ");
        Assert.Equal((false, (string?)null), sent[^1]);
        var count = sent.Count;
        signal.Stop();
        Assert.Equal(count, sent.Count);

        // A lost request is only a lost mark.
        var failing = new TypingSignal((_, _) => throw new LobbyException("sin conexión"), () => now, (_, _) => new TaskCompletionSource().Task);
        failing.Typed("x");
        Assert.True(failing.IsOn);
    }

    [Fact]
    public void The_line_names_one_two_or_several()
    {
        Assert.Null(TypingText.Of([]));
        Assert.Equal("Ana está escribiendo…", TypingText.Of(["Ana", "Ana"]));
        Assert.Equal("Ana y Bruno están escribiendo…", TypingText.Of(["Ana", "Bruno"]));
        Assert.Equal("Varios están escribiendo…", TypingText.Of(["Ana", "Bruno", "Carla"]));
        Assert.Equal("El DM está escribiendo…", TypingText.In([new LobbyTyping("El DM", "dm"), new LobbyTyping("Ana")], "DM"));
    }

    [Fact]
    public async Task The_typing_request_travels_over_the_room_server_protocol()
    {
        var host = new LobbyHost("La cripta", Seats, code: Code, hostSeat: "Bram");
        var ana = host.Join("Ana", Code, "Lira").Token!;
        var bruno = host.Join("Bruno", Code, "Kael").Token!;
        await using var lobby = RelayRemoteLobby.Local(host);
        await lobby.TypingAsync(ana, true);
        Assert.Equal([new LobbyTyping("Lira (Ana)")], (await lobby.StateAsync(bruno, null)).View.Typing);
        await Assert.ThrowsAsync<LobbyException>(() => lobby.TypingAsync(ana, true, LobbyHost.DmChannel));
        await lobby.TypingAsync(ana, false);
        Assert.Null((await lobby.StateAsync(bruno, null)).View.Typing);
    }

    private static async Task<T> WaitFor<T>(Func<T?> find) where T : class
    {
        for (var i = 0; i < 400; i++)
        {
            if (find() is { } found)
                return found;
            await Task.Delay(25);
        }
        throw new TimeoutException("No llegó.");
    }
}
