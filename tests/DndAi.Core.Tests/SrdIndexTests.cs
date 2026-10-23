using DndAi.Core.Rules;

namespace DndAi.Core.Tests;

public class SrdIndexTests
{
    private static readonly SrdIndex Index = new(GameContent.Load().SrdChapters);

    [Fact]
    public void Parse_handles_setext_and_atx_headings_and_tracks_the_path()
    {
        const string md = "Races\n=====\n\nIntro.\n\nDwarf\n-----\n\n### Dwarf Traits\n\nStout.\n\n#### Speed\n\n25 feet.\n";

        var sections = SrdIndex.Parse("01 races.md", md).ToList();

        Assert.Equal(["Races", "Dwarf", "Dwarf Traits", "Speed"], sections.Select(s => s.Title));
        Assert.Equal(["Races", "Dwarf", "Dwarf Traits", "Speed"], sections[3].Path);
        Assert.Contains("25 feet.", sections[3].Body);
        Assert.Contains("Intro.", sections[0].Body);
    }

    [Fact]
    public void Parse_does_not_treat_table_separators_as_headings()
    {
        const string md = "### Table\n\n| a | b |\n|---|---|\n| 1 | 2 |\n";

        var sections = SrdIndex.Parse("x.md", md).ToList();

        Assert.Single(sections);
        Assert.Contains("| 1 | 2 |", sections[0].Body);
    }

    [Theory]
    [InlineData("Fireball", "Fireball")]
    [InlineData("goblin", "Goblin")]
    [InlineData("Grappled", "Grappled")]
    [InlineData("opportunity attack", "Opportunity Attacks")]
    public void Search_puts_the_named_entry_first(string query, string expectedTitle)
    {
        var results = Index.Search(query);

        Assert.NotEmpty(results);
        Assert.Equal(expectedTitle, results[0].Title);
    }

    [Fact]
    public void Search_ignores_accents_and_case()
    {
        Assert.Equal(Index.Search("FIREBALL")[0].Title, Index.Search("fírebáll")[0].Title);
    }

    [Fact]
    public void Lookup_explains_when_nothing_matches()
    {
        var text = Index.Lookup("zzzz qqqq");

        Assert.StartsWith("No SRD section matched", text);
    }

    [Fact]
    public void Lookup_stays_within_the_character_budget()
    {
        var text = Index.Lookup("Dragon", maxResults: 5, maxChars: 1500);

        Assert.True(text.Length <= 1600, $"Got {text.Length} characters.");
    }

    [Fact]
    public void Search_returns_nothing_for_an_empty_query()
    {
        Assert.Empty(Index.Search("   "));
    }
}
