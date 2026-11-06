using System.Text.Json;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>The rules Claude cites in a reply (a ```rules block), shown behind a small button.</summary>
public class RuleReferenceTests
{
    [Fact]
    public void The_example_in_the_rules_prompt_is_a_block_the_app_reads()
    {
        // Windows checks the prompt files out with CRLF.
        var (text, rules) = RulesBlock.Extract("El goblin cae.\r\n\r\n" + DmGuardrails.RulesRules.Replace("\n", "\r\n"));

        Assert.Equal(2, rules.Count);
        Assert.Equal("Ataque de oportunidad", rules[0].Rule);
        Assert.StartsWith("El goblin salió del alcance", rules[0].Why);
        Assert.Equal("SRD 5.2 · Combat, p. 15", rules[0].Where);
        Assert.Equal("Manual del Jugador 2024", rules[1].Source);
        Assert.DoesNotContain("```rules", text);
    }

    [Fact]
    public void The_rules_prompt_goes_with_every_request_after_the_craft_advice_and_before_the_reference()
    {
        var prompt = DmGuardrails.Apply("CAMPAIGN", "# REFERENCE");

        int At(string text) => prompt.IndexOf(text, StringComparison.Ordinal);
        Assert.True(At("# Running the campaign") < At("# Rule references"));
        Assert.True(At("# Rule references") < At("# REFERENCE"));
        Assert.True(At("# REFERENCE") < At("# Scope of this conversation"));
        Assert.EndsWith(DmGuardrails.Text.Trim() + "\n", prompt);
    }

    [Fact]
    public void Blocks_are_read_leniently_and_bad_ones_are_hidden()
    {
        var reply = "Tirá Destreza.\n```rules\n{\"rules\": [{\"rule\": \"Cobertura\", \"why\": \"Detrás del muro.\", \"source\": \"manuales/Guia del DM.md\", \"page\": 42}," +
            " {\"rule\": \"Sin fuente\"}, {\"rule\": \"Cobertura\", \"why\": \"Detrás del muro.\", \"source\": \"manuales/Guia del DM.md\", \"page\": 42}]}\n```\n" +
            "```rules\n{\"name\": \"Ventaja\", \"book\": \"SRD 5.1\"}\n```\n```rules\nno es json\n```";

        var (text, rules) = RulesBlock.Extract(reply);

        Assert.Equal("Tirá Destreza.", text);
        Assert.Equal(2, rules.Count);
        Assert.Equal(new RuleReference("Cobertura", "Detrás del muro.", "manuales/Guia del DM", "p. 42"), rules[0]);
        Assert.Equal(new RuleReference("Ventaja", "", "SRD 5.1"), rules[1]);
        Assert.False(rules[1].HasWhy);
        Assert.Equal("SRD 5.1", rules[1].Where);
        Assert.Equal(("Sin bloques.", (IReadOnlyList<RuleReference>)[]), RulesBlock.Extract("Sin bloques."));
        Assert.Empty(RulesBlock.Parse("[1, \"x\", {\"rule\": \"\", \"source\": \"SRD\"}]"));
        Assert.Equal(RulesBlock.MaxReferences,
            RulesBlock.Parse(JsonSerializer.Serialize(Enumerable.Range(0, 20).Select(i => new { rule = $"R{i}", source = "SRD" }))).Take(RulesBlock.MaxReferences).Count());
        Assert.Equal(RulesBlock.MaxReferences,
            RulesBlock.Extract("```rules\n" + JsonSerializer.Serialize(Enumerable.Range(0, 20).Select(i => new { rule = $"R{i}", source = "SRD" })) + "\n```").References.Count);
    }

    private const string Reply = "La flecha pega en la carreta.\n```board\nno\n```\n```rules\n[{\"rule\": \"Media cobertura\", \"why\": \"+2 a la CA.\", \"source\": \"SRD 5.2\"}]\n```";

    private static Campaigns.Campaign Campaign()
    {
        var campaign = TestData.NewCampaign();
        campaign.Transcript.Add(StoredMessage.UserText("kickoff", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText(Reply)] });
        return campaign;
    }

    [Fact]
    public void The_chat_hides_the_block_and_keeps_the_rules_on_the_reply_also_on_replay_and_for_joined_players()
    {
        var chat = new ChatViewModel(Campaign(), new FakeDmFactory(() => null));

        var entry = Assert.Single(chat.Entries);
        Assert.Equal("La flecha pega en la carreta.", entry.Text);
        Assert.True(entry.HasRules);
        Assert.Equal("Media cobertura", Assert.Single(entry.Rules).Rule);

        // Joined players get them with the line, and they survive the trip as JSON.
        var line = LobbySnapshot.From(chat).Entries.Single();
        var back = JsonSerializer.Deserialize<LobbyEntry>(JsonSerializer.Serialize(line, LobbyRpc.Json), LobbyRpc.Json)!;
        Assert.Equal(entry.Rules, back.Rules);
        Assert.DoesNotContain("where", JsonSerializer.Serialize(line, LobbyRpc.Json));
        // A line without rules carries none, and an older host's line (no field) reads as none.
        Assert.Null(JsonSerializer.Deserialize<LobbyEntry>("{\"author\":\"dm\",\"text\":\"Hola\"}", LobbyRpc.Json)!.Rules);
    }

    [Fact]
    public void The_assistant_cites_rules_only_where_it_reads_them()
    {
        Assert.Contains("```rules", AssistantPrompt.SystemPrompt(AssistantTopic.Rules, forDm: true));
        Assert.Contains("```rules", AssistantPrompt.SystemPrompt(AssistantTopic.Rules, forDm: false));
        Assert.Contains("```rules", AssistantPrompt.SystemPrompt(AssistantTopic.Roleplay, forDm: false));
        Assert.DoesNotContain("```rules", AssistantPrompt.SystemPrompt(AssistantTopic.Image, forDm: true));
        Assert.DoesNotContain("```rules", AssistantPrompt.SystemPrompt(AssistantTopic.Encounter, forDm: true));
        Assert.DoesNotContain("```rules", AssistantPrompt.SystemPrompt(AssistantTopic.Summary, forDm: true));
        // Its example is a block the app reads.
        var (_, rules) = RulesBlock.Extract(AssistantPrompt.Citations.Replace("\\n", "\n"));
        Assert.Equal("Media cobertura", Assert.Single(rules).Rule);
    }
}
