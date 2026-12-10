using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>At a campaign Claude runs: magic items from the DM's sheet block, and level ups the app applies and tells the DM.</summary>
public class ClaudeDmLevelUpTests
{
    private static Character Bram => CharacterTests.Bram();

    private static SheetChange Block(string json) =>
        Assert.Single(SheetBlock.Extract($"Algo pasa.\n```sheet\n{json}\n```\n".Replace("\n", "\r\n")).Changes);

    [Fact]
    public void The_dm_gives_srd_and_own_magic_items_and_attunes_them()
    {
        var change = Block("""
            {"name":"Bram","add_magic_items":["Cloak of Protection",{"name":"Anillo del lobo","kind":"Anillo","rarity":"uncommon","attunement":true,"description":"Aúlla en luna llena."}],"attune":["Cloak of Protection","Anillo del lobo"]}
            """);
        var bram = change.ApplyTo(Bram);

        var cloak = bram.MagicItems.Single(i => i.Name == "Capa de protección");
        Assert.True(cloak.RequiresAttunement);
        Assert.True(cloak.Attuned);
        Assert.Equal("uncommon", cloak.Rarity);
        var ring = bram.MagicItems.Single(i => i.Name == "Anillo del lobo");
        Assert.True(ring.Attuned);
        Assert.Equal("Aúlla en luna llena.", ring.Description);

        // Taking an item away and breaking an attunement, by the SRD's English name or the sheet's Spanish one.
        bram = Block("""{"name":"Bram","remove_magic_items":["Anillo del lobo"],"unattune":["Cloak of Protection"]}""").ApplyTo(bram);
        Assert.False(Assert.Single(bram.MagicItems).Attuned);
    }

    [Fact]
    public void Attunement_stops_at_three_and_needs_an_item_that_asks_for_it()
    {
        var items = Enumerable.Range(1, 4).Select(n => $$"""{"name":"Talismán {{n}}","rarity":"rare","attunement":true}""");
        var bram = Block($$"""{"name":"Bram","add_magic_items":[{{string.Join(",", items)}},"Bag of Holding"],"attune":["Talismán 1","Talismán 2","Talismán 3","Talismán 4","Bag of Holding"]}""")
            .ApplyTo(Bram);

        Assert.Equal(3, bram.MagicItems.Count(i => i.Attuned));
        Assert.False(bram.MagicItems.Single(i => i.Name == "Talismán 4").Attuned);
        Assert.False(bram.MagicItems.Single(i => i.Name == "Bolsa de contención").Attuned);
    }

    [Fact]
    public void A_magic_weapon_raises_its_row_and_a_bonus_of_zero_takes_it_off()
    {
        var plain = Weapons.AttacksFor(Bram).Single(a => a.Name == "Espada larga");

        var bram = Block("""{"name":"Bram","weapon_bonus":[{"weapon":"Longsword","bonus":1,"name":"Espada larga +1"}]}""").ApplyTo(Bram);
        var magic = Weapons.AttacksFor(bram).Single(a => a.Name == "Espada larga +1");
        Assert.Equal(plain.AttackBonus + 1, magic.AttackBonus);
        Assert.Equal(plain.Damage.Modifier + 1, magic.Damage.Modifier);
        Assert.DoesNotContain(Weapons.AttacksFor(bram), a => a.Name == "Espada larga");

        // A weapon the sheet lacks gets a row of its own; a bonus beyond +3 is cut.
        bram = Block("""{"name":"Bram","weapon_bonus":[{"weapon":"Dagger","bonus":7,"name":"Daga del eclipse"}]}""").ApplyTo(bram);
        Assert.Contains(bram.AttackEdits, e => e.Of is null && e.Name == "Daga del eclipse" && e.MagicBonus == 3);

        bram = Block("""{"name":"Bram","weapon_bonus":[{"weapon":"espada larga","bonus":0}]}""").ApplyTo(bram);
        Assert.DoesNotContain(bram.AttackEdits, e => e.Of == "Espada larga");
        Assert.Contains(Weapons.AttacksFor(bram), a => a.Name == "Espada larga" && a.AttackBonus == plain.AttackBonus);
    }

    [Fact]
    public void A_block_without_the_new_fields_leaves_items_and_attacks_alone()
    {
        var armed = Block("""{"name":"Bram","add_magic_items":["Cloak of Protection"],"weapon_bonus":[{"weapon":"Longsword","bonus":2}]}""").ApplyTo(Bram);
        var hurt = Block("""{"name":"Bram","hp":30}""").ApplyTo(armed);

        Assert.Same(armed.MagicItems, hurt.MagicItems);
        Assert.Same(armed.AttackEdits, hurt.AttackEdits);
        Assert.False(Block("""{"name":"Bram","hp":30,"level_up":"yes"}""").LevelUp);
    }

    [Fact]
    public void The_sheets_prompt_teaches_the_new_fields()
    {
        var sheets = TestData.Content.DmSheetRules;
        foreach (var field in new[] { "add_magic_items", "remove_magic_items", "attune", "unattune", "weapon_bonus", "level_up" })
            Assert.Contains(field, sheets);
        Assert.Contains("Never change a character's level", sheets);
    }

    private static Campaign Granted(Character? bram = null)
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(bram ?? Bram);
        campaign.Transcript.Add(StoredMessage.UserText("kickoff", hidden: true));
        campaign.Transcript.Add(new StoredMessage
        {
            Role = MessageRole.Assistant,
            Blocks = [StoredBlock.FromText("El dragón cae. Bram se ganó un nivel.\n```sheet\n{\"name\":\"Bram\",\"level_up\":true}\n```")],
        });
        return campaign;
    }

    [Fact]
    public async Task A_level_the_dm_grants_is_taken_in_the_wizard_kept_and_told_to_the_dm_once()
    {
        var campaign = Granted();
        var saves = 0;
        var dm = new NotingDm();
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => dm), new DiceRoller(_ => 6),
            save: _ => { saves++; return Task.CompletedTask; });
        var bram = chat.Party.Single();
        Assert.True(bram.CanLevelUp);
        Assert.True(bram.LevelUpReady);
        Assert.Equal([bram], chat.LevelUpCandidates);

        chat.OpenLevelUpCommand.Execute(bram);
        Assert.True(chat.IsLevelUpOpen);
        Assert.Equal("El DM le dio el nivel 6.", chat.LevelUpEditor!.ExperienceText);
        Assert.Contains("la app cuando tocás", chat.LevelUpEditor.RollText);
        chat.LevelUpEditor.UseRoll = true;
        await chat.ApplyLevelUpCommand.ExecuteAsync(null);

        Assert.False(chat.IsLevelUpOpen);
        Assert.Equal(6, bram.Character.Level);
        // A fighter's level 6 brings an improvement: the app suggests +2 Strength. The hit die rolled a 6 (+2 Constitution).
        Assert.Equal(18, bram.Character.Abilities.Strength);
        Assert.Equal(44 + 8, bram.Character.MaxHitPoints);
        Assert.False(bram.CanLevelUp);
        Assert.Equal(1, saves);
        var kept = Assert.Single(campaign.LevelUps);
        Assert.Equal(2, kept.At);
        Assert.Equal(6, kept.Rolled);
        Assert.StartsWith("⬆ Bram sube a nivel 6.", chat.Entries[^1].Text);

        // The next message tells the DM; a turn that got through clears it.
        chat.Input = "Sigo camino.";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.Contains("Bram leveled up in the app to level 6", dm.Notes[^1]);
        Assert.Contains("level 6", dm.Notes[^1]);
        chat.Input = "Y después?";
        await chat.SendCommand.ExecuteAsync(null);
        Assert.DoesNotContain("leveled up", dm.Notes[^1]);

        // Opened again, the level up goes back in where it was made and the milestone is spent.
        var reopened = new ChatViewModel(campaign, new FakeDmFactory(() => null));
        var again = reopened.Party.Single();
        Assert.Equal(6, again.Character.Level);
        Assert.Equal(52, again.Character.MaxHitPoints);
        Assert.False(again.CanLevelUp);
        Assert.Contains(reopened.Entries, e => e.Text.StartsWith("⬆ Bram sube a nivel 6."));
    }

    [Fact]
    public void Experience_alone_opens_the_level_up_and_a_level_up_waits_for_the_dm_to_answer()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(Bram with { Experience = Srd5e.ExperienceAtLevel(6) });
        campaign.Party.Add(Bram with { Name = "Lira" });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => null));

        Assert.True(chat.Party[0].CanLevelUp);
        Assert.False(chat.Party[1].CanLevelUp);
        Assert.Equal(["Bram"], chat.LevelUpCandidates.Select(c => c.Name));
        // Nothing opens for a character that cannot go up.
        chat.OpenLevelUpCommand.Execute(chat.Party[1]);
        Assert.False(chat.IsLevelUpOpen);
    }

    [Fact]
    public void A_campaign_saved_before_level_ups_loads_with_none_and_keeps_them_after()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<Campaign>("""{"Settings":{"Name":"Vieja"},"SystemPrompt":"P"}""", JsonCampaignStore.JsonOptions)!;
        Assert.Empty(old.LevelUps);

        old.LevelUps.Add(new CampaignLevelUp { At = 4, Sheet = Bram with { Level = 6 }, Choice = new LevelUpChoice(), Rolled = 7, Summary = "Nivel 5 → 6" });
        var json = System.Text.Json.JsonSerializer.Serialize(old, JsonCampaignStore.JsonOptions);
        var back = Assert.Single(System.Text.Json.JsonSerializer.Deserialize<Campaign>(json, JsonCampaignStore.JsonOptions)!.LevelUps);
        Assert.Equal(4, back.At);
        Assert.Equal(6, back.Sheet.Level);
        Assert.Equal(7, back.Rolled);
    }

    [Fact]
    public async Task A_joined_player_levels_up_their_own_character_and_the_host_cannot()
    {
        var campaign = Granted();
        campaign.Party.Add(Bram with { Name = "Lira" });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new NotingDm()), new DiceRoller(_ => 3),
            lobbyServers: (_, _) => new FakeLobbyServer());
        chat.Lobby.HostSeat = "Lira";
        await chat.Lobby.OpenCommand.ExecuteAsync(null);
        var host = chat.Lobby.Host!;
        var ana = host.Join("Ana", host.Code, "Bram").Token!;
        var bram = chat.Party.Single(p => p.Name == "Bram");

        // Ana plays Bram: the host sees the level is due, but only Ana takes it.
        Assert.False(bram.CanLevelUp);
        Assert.True(bram.LevelUpReady);
        Assert.True(host.View(ana)!.Sheet!.LevelUpReady);
        Assert.Empty(chat.LevelUpCandidates);

        var plan = LevelUp.Plan(bram.Character, RulesEdition.Classic2014)!;
        var choice = LevelUp.DefaultChoice(plan) with { First = Ability.Constitution };
        Assert.True(host.RequestLevelUp(ana, choice).Ok);

        Assert.Equal(6, bram.Character.Level);
        Assert.Equal(17, bram.Character.Abilities.Constitution);
        Assert.False(host.View(ana)!.Sheet!.LevelUpReady);
        Assert.Single(campaign.LevelUps);
    }

    [Fact]
    public async Task A_request_the_host_cannot_apply_is_said_in_the_chat()
    {
        var campaign = TestData.NewCampaign();
        campaign.Party.Add(Bram);
        campaign.Party.Add(Bram with { Name = "Lira" });
        campaign.Transcript.Add(StoredMessage.UserText("kickoff", hidden: true));
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("La niebla cubre el valle.")] });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new NotingDm()), lobbyServers: (_, _) => new FakeLobbyServer());
        chat.Lobby.HostSeat = "Lira";
        await chat.Lobby.OpenCommand.ExecuteAsync(null);
        var host = chat.Lobby.Host!;
        var ana = host.Join("Ana", host.Code, "Bram").Token!;

        Assert.True(host.RequestLevelUp(ana, null).Ok);

        Assert.Equal(5, chat.Party[0].Character.Level);
        Assert.StartsWith("No pude subir de nivel a Bram: Bram todavía no puede subir de nivel", chat.Entries[^1].Text);
    }

    [Fact]
    public async Task The_joined_app_offers_the_level_up_at_a_claude_table_only_when_it_is_due()
    {
        var campaign = Granted();
        campaign.Party.Add(Bram with { Name = "Lira" });
        var chat = new ChatViewModel(campaign, new FakeDmFactory(() => new NotingDm()), lobbyServers: (_, _) => new FakeLobbyServer());
        chat.Lobby.HostSeat = "Lira";
        await chat.Lobby.OpenCommand.ExecuteAsync(null);
        var host = chat.Lobby.Host!;
        var ana = host.Join("Ana", host.Code, "Bram").Token!;
        var lobby = new FakeRemoteLobby(host);
        var remote = new RemoteTableViewModel(lobby, ana, await lobby.StateAsync(ana, null), _ => Task.FromResult<IRemoteLobby>(lobby),
            delay: (_, _) => Task.CompletedTask, trayDelay: _ => Task.CompletedTask);

        Assert.True(remote.ShowsLevelUp);
        Assert.Equal("Subir de nivel", remote.LevelUpSendText);
        Assert.Equal("El DM te dio el nivel 6.", remote.LevelUpHint);
        remote.OpenLevelUpCommand.Execute(null);
        Assert.Contains("app del anfitrión", remote.LevelUpEditor!.RollText);
        await remote.RequestLevelUpCommand.ExecuteAsync(null);

        Assert.Equal(6, chat.Party[0].Character.Level);
        Assert.StartsWith("Listo: la app del anfitrión te sube de nivel", remote.LevelUpStatus);
    }

    private sealed class NotingDm : IDungeonMaster
    {
        public List<string> Notes { get; } = [];

        public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) => Answer();

        public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default)
        {
            Notes.Add(appNote ?? "");
            return Answer();
        }

        private static Task<DmTurnResult> Answer() => Task.FromResult(new DmTurnResult("Seguimos.", DmStopReason.EndTurn, new DmUsage(0, 0, 0, 0)));
    }
}
