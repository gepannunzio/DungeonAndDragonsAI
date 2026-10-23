using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Rules;

namespace DndAi.Core.Tests;

public class ContentAndPromptTests
{
    [Fact]
    public void Embedded_content_is_all_there()
    {
        var content = GameContent.Load();

        Assert.Contains("Dungeon Master", content.DmPersona);
        Assert.Contains("# Scope of this conversation", content.DmGuardrails);
        Assert.Equal(6, content.DmInstructions.Count);
        Assert.Contains(content.DmInstructions, g => g.Key == "combat-rules.md");
        Assert.Equal(17, content.SrdChapters.Count);
        Assert.Equal("00 legal.md", content.SrdChapters[0].Key);
    }

    [Fact]
    public void System_prompt_includes_persona_guides_and_campaign_settings()
    {
        var settings = new CampaignSettings
        {
            Name = "Sombras de Phandalin",
            Premise = "Un pueblo minero acosado por bandidos",
            Length = CampaignLength.OneShot,
            PartySize = 3,
            Tone = CampaignTone.Heroic,
            Difficulty = CampaignDifficulty.Deadly,
            StartingLevel = 2,
        };

        var prompt = SystemPromptBuilder.Build(settings, GameContent.Load());

        Assert.Contains("# D&D 5e Dungeon Master", prompt);
        Assert.Contains("<guide name=\"combat-rules.md\">", prompt);
        Assert.Contains("Sombras de Phandalin", prompt);
        Assert.Contains("Un pueblo minero acosado por bandidos", prompt);
        Assert.Contains("one-shot", prompt);
        Assert.Contains("3 player characters, starting at level 2", prompt);
        Assert.Contains("heroic", prompt);
        Assert.Contains("deadly", prompt);
        Assert.Contains("in Spanish", prompt);
    }

    [Fact]
    public void Api_prompt_points_to_the_lookup_tool()
    {
        var prompt = SystemPromptBuilder.Build(new CampaignSettings { Name = "X" }, GameContent.Load());

        Assert.Contains("`lookup_srd`", prompt);
        Assert.DoesNotContain("Grep", prompt);
    }

    [Fact]
    public void Claude_code_prompt_points_to_the_srd_folder()
    {
        var prompt = SystemPromptBuilder.Build(new CampaignSettings { Name = "X" }, GameContent.Load(), DmEngine.ClaudeCode, @"C:\Users\G\AppData\Roaming\DndAi\srd");

        Assert.Contains(@"`C:\Users\G\AppData\Roaming\DndAi\srd`", prompt);
        Assert.Contains("Grep", prompt);
        Assert.DoesNotContain("lookup_srd", prompt);
    }

    [Fact]
    public void Claude_code_prompt_needs_the_srd_folder()
    {
        Assert.Throws<ArgumentException>(() => SystemPromptBuilder.Build(new CampaignSettings { Name = "X" }, GameContent.Load(), DmEngine.ClaudeCode));
    }

    [Fact]
    public void System_prompt_is_deterministic_so_it_caches()
    {
        var settings = new CampaignSettings { Name = "X" };

        Assert.Equal(SystemPromptBuilder.Build(settings, GameContent.Load()), SystemPromptBuilder.Build(settings, GameContent.Load()));
    }

    [Fact]
    public void Empty_premise_asks_the_dm_to_invent_one()
    {
        var text = SystemPromptBuilder.DescribeCampaign(new CampaignSettings { Name = "X" });

        Assert.Contains("invent a compelling hook", text);
    }

    [Theory]
    [InlineData("", 1, 1, 1)]
    [InlineData("Ok", 0, 1, 1)]
    [InlineData("Ok", 7, 1, 1)]
    [InlineData("Ok", 2, 21, 1)]
    public void Settings_validation_reports_each_problem(string name, int party, int level, int expectedErrors)
    {
        var settings = new CampaignSettings { Name = name, PartySize = party, StartingLevel = level };

        Assert.Equal(expectedErrors, settings.Validate().Count);
    }

    [Fact]
    public void Valid_settings_have_no_errors()
    {
        Assert.Empty(new CampaignSettings { Name = "Ok", PartySize = 4, StartingLevel = 3 }.Validate());
    }
}
