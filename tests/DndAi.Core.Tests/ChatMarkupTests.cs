using DndAi.Core.Conversation;

namespace DndAi.Core.Tests;

public sealed class ChatMarkupTests
{
    private static string Render(IEnumerable<MarkupSpan> spans) => string.Concat(spans.Select(s =>
        s.Bold && s.Italic ? $"<bi>{s.Text}</bi>" :
        s.Bold ? $"<b>{s.Text}</b>" :
        s.Italic ? $"<i>{s.Text}</i>" :
        s.Code ? $"<c>{s.Text}</c>" : s.Text));

    [Theory]
    [InlineData("**Bram Ostler**, humano", "<b>Bram Ostler</b>, humano")]
    [InlineData("una *sola* ala", "una <i>sola</i> ala")]
    [InlineData("**negrita con *cursiva* adentro**", "<b>negrita con </b><bi>cursiva</bi><b> adentro</b>")]
    [InlineData("*cursiva con **negrita** adentro*", "<i>cursiva con </i><bi>negrita</bi><i> adentro</i>")]
    [InlineData("`[Goblin: d20+4 = 15]`", "<c>[Goblin: d20+4 = 15]</c>")]
    [InlineData("2 * 3 * 4", "2 * 3 * 4")]
    [InlineData("**sin cerrar", "**sin cerrar")]
    [InlineData("****", "****")]
    [InlineData("d20 + tu modificador*", "d20 + tu modificador*")]
    public void Inline_markers_become_styles(string input, string expected)
    {
        Assert.Equal(expected, Render(ChatMarkup.ParseInline(input)));
    }

    [Fact]
    public void Blank_lines_split_paragraphs_and_single_newlines_break_lines()
    {
        var paragraphs = ChatMarkup.Parse("Uno\r\ndos\n\n\nTres");

        Assert.Equal(2, paragraphs.Count);
        Assert.Equal(["Uno", "\n", "dos"], paragraphs[0].Spans.Select(s => s.Text));
        Assert.Equal("Tres", Render(paragraphs[1].Spans));
    }

    [Fact]
    public void Headings_are_bold_and_bullets_get_a_dot()
    {
        var paragraphs = ChatMarkup.Parse("## Tu personaje\n- Fuerza 16\n* Destreza 12");

        Assert.Equal("<b>Tu personaje</b>\n• Fuerza 16\n• Destreza 12", Render(paragraphs[0].Spans));
    }
}
