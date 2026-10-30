using System.Text.Json;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class HandoutTests
{
    [Fact]
    public void The_example_in_the_DM_rules_is_a_handout_the_app_reads()
    {
        // Windows checks the prompt files out with CRLF.
        var (_, handouts) = HandoutBlock.Extract(DmGuardrails.HandoutRules.Replace("\n", "\r\n"));

        var handout = Assert.Single(handouts);
        Assert.Equal("Bram", handout.To);
        Assert.Equal("Carta del alcalde", handout.Title);
        Assert.StartsWith("Al portador", handout.Text);

        // Sent with every request, after the music rules and before the guardrails, so existing campaigns get it.
        var prompt = DmGuardrails.Apply("CAMPAIGN");
        Assert.True(prompt.IndexOf("# Background music", StringComparison.Ordinal) < prompt.IndexOf("# Handouts", StringComparison.Ordinal));
        Assert.True(prompt.IndexOf("# Handouts", StringComparison.Ordinal) < prompt.IndexOf("# Scope of this conversation", StringComparison.Ordinal));
        Assert.EndsWith(DmGuardrails.Text.Trim() + "\n", prompt);
    }

    [Fact]
    public void Blocks_leave_the_narration_and_bad_ones_are_dropped()
    {
        var reply = "El guardia te da un papel.\r\n\r\n```handout\r\n{\"to\": \"Bram\", \"title\": \"Salvoconducto\", \"text\": \"Dejen pasar al portador.\"}\r\n```\r\n" +
            "```handout\n{\"title\": \"Runas\", \"text\": \"Solo el digno entra.\", \"to\": \"todos\"}\n```\n```handout\n{\"title\": \"Vacía\"}\n```\n```handout\nno es json\n```";

        var (narration, handouts) = HandoutBlock.Extract(reply);

        Assert.Equal("El guardia te da un papel.", narration);
        Assert.Equal(2, handouts.Count);
        Assert.Equal(new Handout("Salvoconducto", "Dejen pasar al portador.", "Bram"), handouts[0]);
        Assert.True(handouts[1].IsForEveryone);
        Assert.Equal("Nota", HandoutBlock.Parse("{\"text\": \"x\"}")!.Title);
        Assert.EndsWith("…", HandoutBlock.Parse(JsonSerializer.Serialize(new { text = new string('a', 5000) }))!.Text);
    }

    private static Campaigns.Campaign Campaign(string reply)
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(CharacterTests.Bram());
        campaign.Party.Add(CharacterTests.Bram() with { Name = "Lira" });
        campaign.Transcript.Add(StoredMessage.UserText("kickoff", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(reply)] });
        return campaign;
    }

    private const string Reply = "Encontrás una carta.\n```handout\n{\"to\": \"Bram\", \"title\": \"Carta\", \"text\": \"Vení solo.\"}\n```\n" +
        "```handout\n{\"title\": \"Inscripción\", \"text\": \"Aquí yace el rey.\"}\n```";

    [Fact]
    public void Replaying_the_chat_files_each_handout_in_the_story_of_who_got_it()
    {
        var chat = new ChatViewModel(Campaign(Reply), new FakeDmFactory(() => null));

        var bram = chat.Party.Single(p => p.Name == "Bram");
        var lira = chat.Party.Single(p => p.Name == "Lira");
        Assert.Equal(["Carta", "Inscripción"], bram.Handouts.Select(h => h.Title));
        Assert.Equal(["Inscripción"], lira.Handouts.Select(h => h.Title));
        Assert.True(lira.HasHandouts);
        Assert.Equal("Encontrás una carta.", chat.Entries[0].Text);
        Assert.Contains("Bram recibe «Carta»", chat.Entries[1].Text);
        Assert.Contains("El grupo recibe «Inscripción»", chat.Entries[2].Text);
        Assert.DoesNotContain(chat.Entries, e => e.Text.Contains("```"));
    }

    [Fact]
    public void A_handout_for_someone_the_party_does_not_have_stays_readable_in_the_chat()
    {
        var chat = new ChatViewModel(Campaign("```handout\n{\"to\": \"Zed\", \"title\": \"Mapa\", \"text\": \"Al norte.\"}\n```"), new FakeDmFactory(() => null));

        Assert.All(chat.Party, p => Assert.Empty(p.Handouts));
        Assert.Equal("📜 Mapa\nAl norte.", chat.Entries.Single().Text);
    }

    [Fact]
    public async Task Only_the_player_who_got_a_handout_reads_it_at_the_shared_table()
    {
        var chat = new ChatViewModel(Campaign(Reply), new FakeDmFactory(() => null), lobbyServers: (_, _) => new FakeLobbyServer());
        await chat.Lobby.OpenCommand.ExecuteAsync(null);
        var host = chat.Lobby.Host!;
        var ana = host.Join("Ana", host.Code, "Lira").Token;

        var sheet = host.View(ana)!.Sheet!;
        Assert.Equal(["Inscripción"], sheet.Handouts!.Select(h => h.Title));

        // The joined app gets the view over the wire and files them in its own copy of the sheet.
        var wire = JsonSerializer.Deserialize<LobbyView>(JsonSerializer.Serialize(host.View(ana), LobbyRpc.Json), LobbyRpc.Json)!;
        var table = new RemoteTableViewModel(new FakeRemoteLobby(host), ana!, new RemoteState(wire, host.CharacterOf(ana)),
            _ => throw new LobbyException("x"), delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);
        Assert.Equal([new Handout("Inscripción", "Aquí yace el rey.", null)], table.Sheet!.Handouts);
        Assert.DoesNotContain("IsForEveryone", JsonSerializer.Serialize(sheet, LobbyRpc.Json));
    }
}
