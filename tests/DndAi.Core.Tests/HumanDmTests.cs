using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>Campaigns a person runs: the room is their table, with an open channel, private channels and rolls asked for.</summary>
public class HumanDmTests
{
    private const string Code = "K7QM2X";

    private static Campaign HumanCampaign()
    {
        var campaign = new Campaign
        {
            Settings = new CampaignSettings { Name = "Mina perdida", StartingLevel = 3, Dm = DmKind.Human },
            SystemPrompt = "",
        };
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        campaign.Party.Add(CharacterTests.Bram());
        return campaign;
    }

    private static async Task<LobbyViewModel> OpenRoom(DiceRoller? roller = null)
    {
        var room = LobbyViewModel.Room(() => new FakeLobbyRelay(), () => LobbyHost.Room(Code, roller ?? new DiceRoller(_ => 15)));
        await room.OpenCommand.ExecuteAsync(null);
        return room;
    }

    /// <summary>A campaign a person runs on the open room, with Ana playing Lira and Leo playing Bram.</summary>
    private static async Task<(DmTableViewModel Table, LobbyHost Host, string Ana, string Leo, List<Campaign> Saves)> Seated()
    {
        var room = await OpenRoom();
        var host = room.Host!;
        var ana = host.Join("Ana", Code, null).Token!;
        var leo = host.Join("Leo", Code, null).Token!;
        var saves = new List<Campaign>();
        var table = new DmTableViewModel(HumanCampaign(), new DiceRoller(_ => 12), _ => Task.CompletedTask, room,
            save: c => { saves.Add(c); return Task.CompletedTask; });
        Assert.True(host.ChooseSeat(ana, "Lira").Ok);
        Assert.True(host.ChooseSeat(leo, "Bram").Ok);
        return (table, host, ana, leo, saves);
    }

    [Fact]
    public void Old_campaigns_have_Claude_as_their_DM_and_no_table()
    {
        var json = JsonSerializer.Serialize(TestData.NewCampaign(), JsonCampaignStore.JsonOptions)
            .Replace("\"Dm\": \"Claude\",", "").Replace("\"Table\": [],", "");
        Assert.DoesNotContain("\"Dm\"", json);
        var loaded = JsonSerializer.Deserialize<Campaign>(json, JsonCampaignStore.JsonOptions)!;
        Assert.Equal(DmKind.Claude, loaded.Settings.Dm);
        Assert.False(loaded.IsHumanDm);
        Assert.Empty(loaded.Table);
    }

    [Fact]
    public void A_table_round_trips_through_the_saved_file()
    {
        var campaign = HumanCampaign();
        campaign.Table.Add(new TableMessage { Speaker = "DM", Text = "Llueve.", FromDm = true });
        campaign.Table.Add(new TableMessage { Speaker = "Lira (Ana)", Text = "🎲 17", Kind = TableMessageKind.Roll, Channel = "Lira" });
        var loaded = JsonSerializer.Deserialize<Campaign>(JsonSerializer.Serialize(campaign, JsonCampaignStore.JsonOptions), JsonCampaignStore.JsonOptions)!;
        Assert.True(loaded.IsHumanDm);
        Assert.Equal(campaign.Table, loaded.Table);
    }

    [Fact]
    public void A_person_who_runs_the_game_may_start_with_no_characters_of_their_own()
    {
        Assert.Empty(new CampaignSettings { Name = "X", PartySize = 0, Dm = DmKind.Human }.Validate());
        Assert.NotEmpty(new CampaignSettings { Name = "X", PartySize = 0 }.Validate());
    }

    [Fact]
    public async Task The_new_campaign_form_makes_a_campaign_the_player_runs()
    {
        Campaign? created = null;
        var form = new NewCampaignViewModel(new InMemoryCampaignStore(),
            new CampaignFactory(TestData.Content, new InMemorySettingsStore(), RulesFolders.Under("data")), new FakeGenerators(),
            new DiceRoller(_ => 4), c => { created = c; return Task.CompletedTask; }, () => { });
        Assert.Equal(1, form.PartySizeOptions[0]);
        form.Dm = form.DmOptions[1];
        Assert.True(form.IsHumanDm);
        Assert.Equal(0, form.PartySizeOptions[0]);
        Assert.Equal(7, form.PartySizeOptions.Count);

        form.Name = "Mina perdida";
        form.PartySize = 0;
        form.NextCommand.Execute(null);
        Assert.True(form.IsPartyStep);
        Assert.Empty(form.Party);
        await form.CreateCommand.ExecuteAsync(null);
        Assert.Null(created);
        Assert.Contains(form.Errors, e => e.Contains("no tiene personajes"));

        form.BackCommand.Execute(null);
        form.PartySize = 2;
        form.NextCommand.Execute(null);
        // Every character here is for a player: the person running the game plays none.
        Assert.All(form.Party, p => Assert.Equal(CharacterController.Player, p.ToCharacter().Controller));
        form.Party[0].Name = "Lira";
        form.Party[1].Name = "Bram";
        await form.CreateCommand.ExecuteAsync(null);
        Assert.NotNull(created);
        Assert.Equal(DmKind.Human, created.Settings.Dm);
        Assert.Equal("", created.SystemPrompt);

        form.Dm = form.DmOptions[0];
        Assert.Equal(1, form.PartySizeOptions[0]);
    }

    [Fact]
    public async Task Players_lines_reach_the_table_at_once_and_private_ones_only_the_dm()
    {
        var (table, host, ana, leo, saves) = await Seated();
        Assert.True(host.IsHumanDm);

        Assert.True(host.Say(ana, "Abro la puerta.").Ok);
        Assert.True(host.Say(ana, "Le robo la llave a Bram.", toDm: true).Ok);
        // Nothing waits for a DM turn: the DM's page took both lines already.
        Assert.False(host.HasQueued);
        Assert.Empty(host.TakeTableEvents());

        var lines = table.Campaign.Table.Where(m => m.Kind == TableMessageKind.Say).ToList();
        Assert.Equal(["Abro la puerta.", "Le robo la llave a Bram."], lines.Select(m => m.Text));
        Assert.Equal("Lira (Ana)", lines[0].Speaker);
        Assert.Null(lines[0].Channel);
        Assert.Equal("Lira", lines[1].Channel);
        Assert.NotEmpty(saves);

        // The DM reads the open channel; the private line waits in Lira's channel.
        Assert.Contains(table.Entries, e => e.Text == "Abro la puerta.");
        Assert.DoesNotContain(table.Entries, e => e.Text.Contains("llave"));
        var lira = table.Channels.Single(c => c.Seat == "Lira");
        Assert.Equal(1, lira.Unread);
        table.SelectedChannel = lira;
        Assert.Equal(0, lira.Unread);
        var secret = Assert.Single(table.Entries);
        Assert.Equal("privado", secret.Tag);
        Assert.Equal("Lira (Ana)", secret.AuthorLabel);

        // The DM answers in private: Ana reads it, Leo does not.
        table.Input = "Tenés la llave.";
        table.SendCommand.Execute(null);
        var anaView = host.View(ana)!;
        Assert.True(anaView.HumanDm);
        Assert.Contains(anaView.Entries, e => e.Text == "Tenés la llave." && e.Channel == "Lira" && e.Speaker == "DM" && e.Author == "dm");
        Assert.Contains(anaView.Entries, e => e.Text.Contains("llave a Bram"));
        var leoView = host.View(leo)!;
        Assert.DoesNotContain(leoView.Entries, e => e.Text.Contains("llave"));
        Assert.Contains(leoView.Entries, e => e.Text == "Abro la puerta.");
    }

    [Fact]
    public async Task Private_rolls_are_seen_only_by_who_rolled_and_the_dm()
    {
        var (table, host, ana, leo, _) = await Seated();

        var open = host.Roll(ana, "1d20+2", "Lira, Atletismo");
        var hidden = host.Roll(ana, "1d20+5", "Lira, Sigilo", toDm: true);
        Assert.True(open.Ok && hidden.Ok);
        Assert.True(hidden.Roll!.Private);

        Assert.Equal(2, host.Rolls.Count);
        Assert.Equal(2, host.View(ana)!.Rolls!.Count);
        var leoRolls = host.View(leo)!.Rolls!;
        Assert.Equal("Lira, Atletismo", Assert.Single(leoRolls).Label);
        Assert.Empty(host.View(ana)!.PendingRolls!);

        var rolls = table.Campaign.Table.Where(m => m.Kind == TableMessageKind.Roll).ToList();
        Assert.Equal(2, rolls.Count);
        Assert.Null(rolls[0].Channel);
        Assert.Equal("Lira", rolls[1].Channel);
        Assert.DoesNotContain(host.View(leo)!.Entries, e => e.Text.Contains("Sigilo"));
    }

    [Fact]
    public async Task The_dm_rolls_in_the_open_in_private_or_hidden()
    {
        var (table, host, ana, leo, _) = await Seated();

        await table.Dice.RollForAsync("Goblin, ataque", new DiceExpression(1, 20, 4));
        Assert.Contains(host.View(leo)!.Entries, e => e.Text.Contains("Goblin, ataque") && e.Speaker == "DM");
        Assert.Equal("DM", Assert.Single(host.Rolls).Roller);

        table.HiddenRoll = true;
        await table.Dice.RollForAsync("Emboscada", new DiceExpression(1, 20));
        var behindScreen = table.Campaign.Table.Last();
        Assert.True(behindScreen.DmOnly);
        Assert.Equal("oculta", table.Entries.Last().Tag);
        Assert.DoesNotContain(host.View(ana)!.Entries, e => e.Text.Contains("Emboscada"));
        Assert.Single(host.Rolls);

        table.HiddenRoll = false;
        table.SelectedChannel = table.Channels.Single(c => c.Seat == "Bram");
        await table.Dice.RollForAsync("Trampa", new DiceExpression(1, 20));
        Assert.Contains(host.View(leo)!.Entries, e => e.Text.Contains("Trampa") && e.Channel == "Bram");
        Assert.DoesNotContain(host.View(ana)!.Entries, e => e.Text.Contains("Trampa"));
    }

    [Fact]
    public async Task The_dm_asks_for_a_roll_and_the_player_answers_it_from_their_sheet()
    {
        var (table, host, ana, leo, _) = await Seated();
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        Assert.True(remote.IsHumanDm);
        Assert.Equal("A toda la mesa", remote.InputPrompt);

        table.SelectedChannel = table.Channels.Single(c => c.Seat == "Lira");
        table.SelectedAsk = table.RollAsks.Single(a => a.Kind == RollAskKind.Skill && a.Name == "Percepción");
        table.AskPrivately = true;
        table.RequestRollCommand.Execute(null);
        Assert.Contains(table.Entries, e => e.Text.Contains("Percepción") && e.Author == ChatAuthor.System);
        Assert.Empty(host.View(leo)!.RollRequests!);

        remote.Start();
        await WaitFor(() => remote.HasRollRequests);
        var asked = Assert.Single(remote.RollRequests);
        Assert.Equal("Lira, Percepción", asked.Roll!.Label);
        Assert.Contains("la ve solo el DM", asked.Text);

        await remote.RollRequestedCommand.ExecuteAsync(asked);
        await remote.Dice.RollCommand.ExecuteAsync(null);
        Assert.Empty(host.RollRequests);
        var rolled = table.Campaign.Table.Last();
        Assert.Equal(TableMessageKind.Roll, rolled.Kind);
        Assert.Equal("Lira", rolled.Channel);
        Assert.Contains("Percepción", rolled.Text);
        Assert.DoesNotContain(host.View(leo)!.Rolls!, r => r.Label == "Lira, Percepción");

        // The player writes only to the DM.
        remote.ToDm = true;
        Assert.Equal("Solo al DM", remote.InputPrompt);
        remote.Input = "¿Veo algo raro?";
        await remote.SendCommand.ExecuteAsync(null);
        Assert.Equal("Lira", table.Campaign.Table.Last().Channel);
        await remote.DisposeAsync();
    }

    [Fact]
    public async Task Asking_everyone_reaches_every_seated_player()
    {
        var (table, host, ana, leo, _) = await Seated();
        table.SelectedAsk = table.RollAsks.Single(a => a.Kind == RollAskKind.Initiative);
        table.RequestRollCommand.Execute(null);
        Assert.Equal("Iniciativa", Assert.Single(host.View(ana)!.RollRequests!).Text);
        Assert.Single(host.View(leo)!.RollRequests!);

        // Asking again replaces the request instead of piling it up.
        table.RequestRollCommand.Execute(null);
        Assert.Equal(2, host.RollRequests.Count);
    }

    [Fact]
    public async Task A_table_without_players_cannot_ask_for_rolls()
    {
        var table = new DmTableViewModel(HumanCampaign());
        Assert.False(table.HasPlayers);
        table.RequestRollCommand.Execute(null);
        Assert.NotNull(table.Status);
        Assert.Contains("Sin sala online", table.Players);
        await table.LeaveAsync();
    }

    [Fact]
    public async Task Players_whisper_to_each_other_and_the_dm_reads_it()
    {
        var (table, host, ana, leo, _) = await Seated();
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        Assert.True(remote.HasChannels);
        Assert.Equal(["Mesa", "DM (privado)", "🤫 Bram"], remote.Channels.Select(c => c.Name));

        remote.SelectedChannel = remote.Channels.Single(c => c.With == "Bram");
        Assert.Contains("Susurro a Bram", remote.InputPrompt);
        remote.Input = "Distraelo, yo agarro la llave.";
        await remote.SendCommand.ExecuteAsync(null);
        var whisper = table.Campaign.Table.Last();
        Assert.Equal("Lira", whisper.WhisperFrom);
        Assert.Equal("Bram", whisper.WhisperTo);

        // The DM reads it in «Susurros», not in «Mesa».
        var whispers = table.Channels.Single(c => c.IsWhispers);
        Assert.Equal(1, whispers.Unread);
        Assert.DoesNotContain(table.Entries, e => e.Text.Contains("llave"));
        table.SelectedChannel = whispers;
        Assert.Contains(table.Entries, e => e.Text.Contains("llave") && e.Tag == "susurro a Bram");
        Assert.False(table.SendCommand.CanExecute(null));

        // Bram reads it; nobody else does.
        Assert.Contains(host.View(leo)!.Entries, e => e.Text.Contains("llave"));
        var cleo = host.Join("Cleo", Code, null).Token!;
        Assert.DoesNotContain(host.View(cleo)!.Entries, e => e.Text.Contains("llave"));
        Assert.False(host.Say(cleo, "Te escucho", whisperTo: "Lira").Ok);

        // The player's own channels: the DM's private line goes in «DM (privado)» and counts as unread.
        remote.SelectedChannel = remote.Channels[0];
        table.SelectedChannel = table.Channels.Single(c => c.Seat == "Lira");
        table.Input = "Ves algo brillar bajo la mesa.";
        table.SendCommand.Execute(null);
        remote.Start();
        await WaitFor(() => remote.Channels.Single(c => c.Kind == RemoteChannelKind.Dm).Unread == 1);
        Assert.DoesNotContain(remote.Entries, e => e.Text.Contains("brillar"));
        remote.ToDm = true;
        Assert.Contains(remote.Entries, e => e.Text.Contains("brillar"));
    }

    [Fact]
    public async Task A_picture_the_dm_shares_reaches_the_players_app()
    {
        var (table, host, ana, _, _) = await Seated();
        var folder = Path.Combine(Path.GetTempPath(), "dndai-test-" + Guid.NewGuid().ToString("N"));
        var studio = new ImageStudio(null, () => new Settings.AppSettings(), Path.Combine(folder, "dm"));
        Directory.CreateDirectory(studio.Folder);
        // Bigger than a frame of the room server, so it goes in pieces.
        var picture = new byte[LobbyHost.ImageChunkBytes * 2 + 123];
        new Random(4).NextBytes(picture);
        File.WriteAllBytes(Path.Combine(studio.Folder, "abc123.png"), picture);
        host.ImageFolder = () => studio.Folder;
        table.Campaign.Table.Add(new TableMessage { Speaker = LobbyHost.DmSpeaker, Text = "La puerta del templo", FromDm = true, Image = "abc123.png" });
        table.Input = "Miren.";
        table.SendCommand.Execute(null);

        Assert.Null(host.ImageChunk(ana, "../secreto.png", 0));
        Assert.Null(host.ImageChunk(ana, "otra.png", 0));
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask, imageFolder: Path.Combine(folder, "player"));
        var shown = remote.Entries.Single(e => e.Image is not null).Image!;
        await WaitFor(() => shown.HasImage);
        Assert.Equal(picture, File.ReadAllBytes(shown.ImagePath!));
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Reopening_the_campaign_shows_the_table_as_it_was()
    {
        var (table, host, ana, _, _) = await Seated();
        host.Say(ana, "Hola.");
        host.Say(ana, "Secreto.", toDm: true);
        await table.LeaveAsync();
        Assert.Equal(LobbyStage.Waiting, host.Stage);

        var again = new DmTableViewModel(table.Campaign);
        Assert.Contains(again.Entries, e => e.Text == "Hola.");
        Assert.DoesNotContain(again.Entries, e => e.Text == "Secreto.");
        Assert.Equal(["Mesa", "Lira", "Bram", "Susurros"], again.Channels.Select(c => c.Name));
        Assert.Equal(2, again.Party.Count);
    }

    [Fact]
    public async Task Claude_run_tables_keep_queueing_for_the_dm()
    {
        var host = new LobbyHost("Mesa", [new LobbySeat("Lira", "")], Code);
        var ana = host.Join("Ana", Code, "Lira").Token!;
        Assert.False(host.IsHumanDm);
        Assert.True(host.Say(ana, "Hola", toDm: true).Ok);
        Assert.True(host.HasQueued);
        Assert.Empty(host.TakeTableEvents());
        Assert.Empty(host.RequestRoll(null, RollAskKind.Initiative, "Iniciativa", false));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Private_lines_and_asked_rolls_cross_the_room_server()
    {
        const string relayUrl = "https://dndai-relay.test.workers.dev";
        var server = new FakeRelayServer();
        var host = LobbyHost.Room(Code, new DiceRoller(_ => 9));
        var relay = new RelayHost(relayUrl, server.Connect, (_, _) => Task.CompletedTask);
        await relay.OpenAsync(host);
        await using var lobby = await RelayRemoteLobby.ConnectAsync(relayUrl, Code, server.Connect);
        var token = await lobby.JoinAsync("Ana", Code, null);
        var owner = new object();
        host.AttachCampaign(owner, HumanCampaign().Settings, [new LobbySeat("Lira", "")], null);
        await lobby.ChooseSeatAsync(token, "Lira");
        host.TakeTableEvents();

        await lobby.SayAsync(token, "Solo para vos.", toDm: true);
        var asked = Assert.Single(host.RequestRoll("Lira", RollAskKind.Save, "Destreza", isPrivate: false));
        Assert.Equal("Salvación de Destreza", Assert.Single((await lobby.StateAsync(token, null)).View.RollRequests!).Text);
        var roll = await lobby.RollAsync(token, "1d20+2", "Lira, salvación de Destreza", toDm: true, request: asked.Id);
        Assert.True(roll.Private);
        Assert.Empty(host.RollRequests);

        var events = host.TakeTableEvents();
        Assert.Equal(["Solo para vos.", roll.Line], events.Select(e => e.Text));
        Assert.All(events, e => Assert.Equal("Lira", e.Channel));
        await relay.DisposeAsync();
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }
}
