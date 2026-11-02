using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Combat;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

/// <summary>
/// German's second round at a table a person runs: creature sheets in Spanish (Claude translates each block once), painted
/// maps kept to use again, no hit point bar under a creature the players cannot know, Claude's answers changed before use,
/// and pictures that go without their prompt.
/// </summary>
public class TableTweaksTests
{
    private sealed class FakeClaude
    {
        public List<AssistantRequest> Requests { get; } = [];

        public Func<AssistantRequest, string> Reply { get; set; } = _ => "Respuesta de Claude.";

        public Task<string> AskAsync(AssistantRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(Reply(request));
        }
    }

    private static Monster Goblin() => Bestiary.For(RulesEdition.Revised2024).Single(m => m.Name == "Goblin Warrior");

    /// <summary>What Claude would answer for a block: every entry "translated" with a mark, in the same shape.</summary>
    private static string SpanishOf(AssistantRequest request)
    {
        using var doc = JsonDocument.Parse(request.Reference);
        var root = doc.RootElement;
        var attacks = root.GetProperty("attacks").EnumerateArray().Select(a => "ES " + a.GetString()).ToList();
        var traits = root.GetProperty("traits").EnumerateArray()
            .Select(t => new { name = "ES " + t.GetProperty("name").GetString(), text = "Texto en castellano." }).ToList();
        return "Acá está:\n" + JsonSerializer.Serialize(new { name = "Guerrero goblin", kind = "Feérico pequeño", attacks, traits });
    }

    private static DmBoardViewModel Board(FakeClaude claude, Campaign? campaign = null, CreatureTranslationStore? store = null)
    {
        campaign ??= new Campaign { Settings = new CampaignSettings { Name = "Mina", Dm = DmKind.Human, Edition = RulesEdition.Revised2024 }, SystemPrompt = "" };
        return new DmBoardViewModel(RulesEdition.Revised2024, campaign.Board, new DiceRoller(_ => 4), () => [], (state, _, _) => campaign.Board = BoardBlock.Write(state),
            _ => { }, roll: (_, _) => Task.CompletedTask, assistant: claude.AskAsync, creatures: campaign.Creatures, maps: campaign.Maps,
            translations: store ?? CreatureTranslationStore.InMemory());
    }

    // --- Spanish --------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Small Fey (Goblinoid)", "Feérico pequeño (goblinoide)")]
    [InlineData("Large beast", "Bestia grande")]
    [InlineData("Medium Monstrosity", "Monstruosidad mediana")]
    [InlineData("Medium humanoid (any race)", "Humanoide mediano (cualquier raza)")]
    [InlineData("Medium humanoid (human", "Humanoide mediano (humano)")]
    [InlineData("Gargantuan Dragon (Chromatic)", "Dragón gargantuesco (cromático)")]
    [InlineData("Medium swarm of Tiny beasts", "Enjambre mediano de bestias diminutas")]
    [InlineData("Medium undead", "Muerto viviente mediano")]
    [InlineData("Medium wizard thing", "Medium wizard thing")]
    public void A_creatures_type_reads_in_spanish(string english, string spanish) => Assert.Equal(spanish, CreatureSpanish.Kind(english));

    [Fact]
    public void Every_srd_creature_has_a_spanish_name()
    {
        foreach (var edition in new[] { RulesEdition.Classic2014, RulesEdition.Revised2024 })
        {
            Assert.Empty(Bestiary.For(edition).Where(m => !CreatureSpanish.Knows(m.Name)).Select(m => m.Name));
        }
        Assert.Equal("Guerrero goblin", Goblin().SpanishName);
        Assert.StartsWith("Guerrero goblin · VD 1/4", Goblin().Label);
        Assert.Equal("Trol", CreatureSpanish.Name("Troll"));
        Assert.Equal("Snagg", CreatureSpanish.Name("Snagg"));
        Assert.Equal("cortante", CreatureSpanish.DamageType("slashing"));
        Assert.Equal("veneno", CreatureSpanish.DamageType("veneno"));
    }

    [Fact]
    public async Task Claude_translates_a_creature_once_and_the_sheet_shows_it()
    {
        var claude = new FakeClaude { Reply = SpanishOf };
        var folder = Path.Combine(Path.GetTempPath(), "dndai-criaturas-" + Guid.NewGuid().ToString("N"));
        var board = Board(claude, store: new CreatureTranslationStore(folder));
        // The search picks its first match by itself, without asking Claude.
        board.MonsterFilter = "guerrero goblin";
        Assert.Equal("Goblin Warrior", board.SelectedMonster!.Name);
        Assert.Empty(claude.Requests);
        var sheet = board.BestiarySheet!;
        Assert.True(sheet.CanTranslate);
        Assert.Equal("Guerrero goblin", sheet.Name);
        Assert.StartsWith("Feérico pequeño (goblinoide)", sheet.Subtitle);
        Assert.Equal("cortante", sheet.Attacks.Single(a => a.Name == "Scimitar").DamageType);

        await sheet.TranslateCommand.ExecuteAsync(null);
        var asked = Assert.Single(claude.Requests);
        Assert.Equal(AssistantTopic.Translate, asked.Topic);
        Assert.True(asked.ForDm);
        Assert.Contains("Nimble Escape", asked.Reference);
        Assert.False(sheet.CanTranslate);
        Assert.Null(sheet.TranslationStatus);
        Assert.All(sheet.TraitGroups.SelectMany(g => g.Entries), t => Assert.StartsWith("ES ", t.Name));
        Assert.Contains(sheet.Attacks, a => a.Name == "ES Scimitar");
        // The roll says the attack in Spanish.
        Assert.Equal("Guerrero goblin", sheet.Name);

        // Kept on this PC: a token of the same creature, and the next session, read it without asking again.
        board.ResizeMapCommand.Execute(null);
        board.AddMonstersCommand.Execute(null);
        var token = board.Tokens.Single();
        Assert.Equal("Guerrero goblin", token.Name);
        Assert.Equal("Goblin Warrior", token.Creature);
        board.SelectedToken = token;
        Assert.Contains(board.TokenSheet!.Attacks, a => a.Name == "ES Scimitar");
        var next = Board(new FakeClaude(), store: new CreatureTranslationStore(folder));
        next.MonsterFilter = "goblin warrior";
        Assert.Contains(next.BestiarySheet!.Attacks, a => a.Name == "ES Scimitar");
        Assert.Single(claude.Requests);
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task A_creature_the_dm_picks_is_translated_right_away_and_a_bad_answer_can_be_retried()
    {
        var claude = new FakeClaude();
        var board = Board(claude);
        board.MonsterFilter = "goblin";
        board.SelectedMonster = board.Monsters.First(m => m.Name == "Goblin Warrior");
        await Task.Yield();
        Assert.Single(claude.Requests);
        var sheet = board.BestiarySheet!;
        Assert.Contains("No pude traducir", sheet.TranslationStatus);
        Assert.True(sheet.CanTranslate);
        claude.Reply = SpanishOf;
        await sheet.TranslateCommand.ExecuteAsync(null);
        Assert.Contains(sheet.Attacks, a => a.Name == "ES Scimitar");
    }

    [Fact]
    public void An_answer_with_missing_traits_is_not_kept()
    {
        var goblin = Goblin();
        Assert.Null(CreatureTranslator.Read("no hay JSON", goblin));
        Assert.Null(CreatureTranslator.Read("""{"name":"x","kind":"y","attacks":[],"traits":[]}""", goblin));
    }

    [Fact]
    public async Task The_dm_changes_the_spanish_sheet_and_it_replaces_the_srd_creature()
    {
        var claude = new FakeClaude { Reply = SpanishOf };
        var campaign = new Campaign { Settings = new CampaignSettings { Name = "Mina", Dm = DmKind.Human, Edition = RulesEdition.Revised2024 }, SystemPrompt = "" };
        var board = Board(claude, campaign);
        board.MonsterFilter = "goblin warrior";
        var sheet = board.BestiarySheet!;
        await sheet.TranslateCommand.ExecuteAsync(null);

        sheet.StartEditingCommand.Execute(null);
        Assert.Equal("Guerrero goblin", sheet.EditName);
        Assert.Contains(sheet.EditTraits, t => t.Name == "ES Nimble Escape");
        Assert.NotEmpty(sheet.EditTraitGroups);
        sheet.EditHitPoints = 15;
        sheet.EditTraits[0].Text = "Se escabulle entre las sombras.";
        sheet.SaveEditingCommand.Execute(null);

        // Same name on the sheet: it is the SRD's goblin warrior in this campaign, kept already in Spanish.
        var kept = Assert.Single(campaign.Creatures);
        Assert.Equal("Goblin Warrior", kept.Name);
        Assert.True(kept.Translated);
        Assert.Equal("Se escabulle entre las sombras.", kept.Traits[0].Text);
        Assert.Equal(15, kept.HitPoints);
        Assert.False(sheet.IsEditing);
        Assert.Equal("Guerrero goblin", sheet.Name);
        Assert.False(sheet.CanTranslate);
        Assert.Contains("Guerrero goblin", sheet.Status);
        Assert.Equal("Goblin Warrior", Assert.Single(board.Monsters, m => m.SpanishName == "Guerrero goblin").Name);

        // Naming it as another SRD creature in Spanish is refused.
        sheet.StartEditingCommand.Execute(null);
        sheet.EditName = "Lobo";
        sheet.SaveEditingCommand.Execute(null);
        Assert.Contains("ya es otra criatura", sheet.Status);
    }

    [Fact]
    public void An_old_custom_creature_and_campaign_still_load()
    {
        var json = """{"Settings":{"Name":"Vieja"},"SystemPrompt":"x","Creatures":[{"Name":"Goblin jefe","Kind":"Small Humanoid","ArmorClass":17,"HitPoints":30,"HitDice":"","Speed":30,"Initiative":2,"Challenge":"1","Experience":200,"IsCustom":true}]}""";
        var campaign = JsonSerializer.Deserialize<Campaign>(json, JsonCampaignStore.JsonOptions)!;
        Assert.Empty(campaign.Maps);
        Assert.False(campaign.Creatures.Single().Translated);
    }

    // --- Maps ---------------------------------------------------------------------------------------------------------------

    [Fact]
    public void A_painted_map_is_kept_in_the_campaign_and_used_again()
    {
        var campaign = new Campaign { Settings = new CampaignSettings { Name = "Mina", Dm = DmKind.Human, Edition = RulesEdition.Revised2024 }, SystemPrompt = "" };
        var board = Board(new FakeClaude(), campaign);
        board.MapWidth = 8;
        board.MapHeight = 6;
        board.ResizeMapCommand.Execute(null);
        board.SelectedTool = board.Tools.Single(t => t.Kind == TerrainKind.Wall);
        board.Board.CellClicked!(new GridPos(7, 0));
        board.SelectedTool = board.Tools.Single(t => t.Kind == TerrainKind.Water);
        board.Board.CellClicked!(new GridPos(2, 3));

        board.SaveMapCommand.Execute(null);
        Assert.Contains("nombre", board.Status);
        board.MapName = "Cripta";
        board.SaveMapCommand.Execute(null);
        var saved = Assert.Single(campaign.Maps);
        Assert.Equal("Cripta (8×6)", board.SelectedSavedMap!.Label);
        Assert.DoesNotContain("tokens\":[{", saved.Board);

        // Another fight on another map; the creature on the crypt's wall square moves off it.
        board.EndCombatCommand.Execute(null);
        board.MapWidth = 10;
        board.MapHeight = 10;
        board.ResizeMapCommand.Execute(null);
        board.MonsterFilter = "goblin warrior";
        board.AddMonstersCommand.Execute(null);
        Assert.Equal(new GridPos(9, 0), board.State!.Tokens.Single().Pos);
        var json = JsonSerializer.Serialize(campaign, JsonCampaignStore.JsonOptions);
        var reopened = JsonSerializer.Deserialize<Campaign>(json, JsonCampaignStore.JsonOptions)!;
        var again = Board(new FakeClaude(), reopened);
        again.SelectedSavedMap = again.SavedMaps.Single();
        Assert.Equal("Cripta", again.MapName);
        again.LoadMapCommand.Execute(null);
        var state = again.State!;
        Assert.Equal((8, 6), (state.Width, state.Height));
        Assert.Equal(TerrainKind.Wall, state.TerrainAt(new GridPos(7, 0)));
        Assert.Equal(TerrainKind.Water, state.TerrainAt(new GridPos(2, 3)));
        var goblin = state.Tokens.Single();
        Assert.NotEqual(TerrainKind.Wall, state.TerrainAt(goblin.Pos));
        Assert.True(state.Contains(goblin.Pos));

        // The same name replaces it; deleting takes it out.
        again.SaveMapCommand.Execute(null);
        Assert.Single(reopened.Maps);
        Assert.Contains("actualizado", again.Status);
        again.DeleteMapCommand.Execute(null);
        Assert.Empty(reopened.Maps);
        Assert.False(again.HasSavedMaps);
    }

    // --- The players' board -----------------------------------------------------------------------------------------------

    [Fact]
    public void A_token_whose_hit_points_are_hidden_has_no_bar()
    {
        var state = new BoardState
        {
            Width = 6, Height = 6,
            Tokens =
            [
                new BoardToken { Id = "lira", Name = "Lira", Side = TokenSide.Party, HitPoints = 9, MaxHitPoints = 12, Pos = new GridPos(0, 0) },
                new BoardToken { Id = "goblin", Name = "Guerrero goblin", Side = TokenSide.Enemy, HitPoints = 7, MaxHitPoints = 10, ArmorClass = 15, Pos = new GridPos(3, 3) },
            ],
        };
        var seen = LobbyBoard.From(state, hideOthers: true)!.ToState();
        var board = new CombatBoardViewModel(_ => false, (_, _) => { });
        board.Apply(new BoardUpdate(seen, false));
        var goblin = board.Tokens.Single(t => t.Side == TokenSide.Enemy);
        Assert.False(goblin.HasHitPointsBar);
        Assert.Equal(0, goblin.HitPointsBarWidth);
        var lira = board.Tokens.Single(t => t.Side == TokenSide.Party);
        Assert.True(lira.HasHitPointsBar);
        Assert.True(lira.HitPointsBarWidth > 0);
    }

    // --- Claude's answers -------------------------------------------------------------------------------------------------

    private static DmTableViewModel Table(FakeClaude claude)
    {
        var campaign = new Campaign { Settings = new CampaignSettings { Name = "Mina", Dm = DmKind.Human }, SystemPrompt = "" };
        campaign.Party.Add(CharacterTests.Bram());
        return new DmTableViewModel(campaign, new DiceRoller(_ => 4), _ => Task.CompletedTask, save: _ => Task.CompletedTask, assistant: claude.AskAsync);
    }

    [Fact]
    public async Task The_dm_changes_claudes_answer_before_using_or_handing_it_out()
    {
        var claude = new FakeClaude { Reply = _ => "El posadero los mira con desconfianza." };
        var table = Table(claude);
        table.SelectedTopic = table.AssistantTopics.Single(t => t.Topic == AssistantTopic.Narrative);
        table.Question = "¿Qué dice el posadero?";
        await table.AskCommand.ExecuteAsync(null);
        Assert.True(table.IsAnswered);
        Assert.False(table.IsImageAnswer);

        // Emptied, the box stays to write in; nothing goes out empty.
        table.Answer = "";
        Assert.True(table.IsAnswered);
        table.UseAnswerCommand.Execute(null);
        Assert.Equal("", table.Input);

        table.Answer = "El posadero sonríe y les sirve cerveza.";
        table.UseAnswerCommand.Execute(null);
        Assert.Equal("El posadero sonríe y les sirve cerveza.", table.Input);
        table.HandoutTitle = "La posada";
        table.HandOutCommand.Execute(null);
        Assert.Equal("El posadero sonríe y les sirve cerveza.", table.Party.Single().Handouts.Last().Text);
    }

    [Fact]
    public async Task An_image_prompt_is_changed_and_drawn_again()
    {
        var claude = new FakeClaude { Reply = _ => "A ruined temple at dusk" };
        var table = Table(claude);
        table.SelectedTopic = table.AssistantTopics.Single(t => t.Topic == AssistantTopic.Image);
        table.Question = "El templo";
        await table.AskCommand.ExecuteAsync(null);
        Assert.True(table.IsImageAnswer);
        table.Answer = "A ruined temple at night, moonlight";
        table.AssistantStatus = null;
        table.RedrawCommand.Execute(null);
        // No image engine on this PC: it says so instead of drawing.
        Assert.Contains("Configuración", table.AssistantStatus);
        Assert.Single(claude.Requests);
    }
}
