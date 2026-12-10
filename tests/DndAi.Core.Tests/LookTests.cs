using DndAi.Core.Conversation;
using DndAi.Core.Look;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Tests;

public class LookTests
{
    private const byte R = 0xF4, G = 0xE8, B = 0xC9;

    [Fact]
    public void The_parchment_is_the_same_every_time_and_stays_near_its_color()
    {
        var tile = Parchment.Tile(R, G, B);
        Assert.Equal(Parchment.Size * Parchment.Size * 4, tile.Length);
        Assert.Equal(tile, Parchment.Tile(R, G, B));
        Assert.NotEqual(tile, Parchment.Tile(R, G, B, seed: 8));

        // Every pixel stays close to the base, so text on it keeps its contrast, and on average it is the base.
        double sum = 0;
        for (var i = 0; i < tile.Length; i += 4)
        {
            Assert.InRange(tile[i + 1], G * (1 - Parchment.MaxShift) - 1, G * (1 + Parchment.MaxShift) + 1);
            Assert.InRange(tile[i + 2], R * (1 - Parchment.MaxShift) - 1, Math.Min(255, R * (1 + Parchment.MaxShift) + 1));
            Assert.Equal(255, tile[i + 3]);
            sum += tile[i + 1];
        }
        Assert.InRange(sum / (tile.Length / 4), G * 0.985, G * 1.015);
    }

    [Fact]
    public void The_parchment_tiles_without_a_seam()
    {
        var shade = Parchment.Shade();
        const int n = Parchment.Size;
        double Across(Func<int, double> diff) => Enumerable.Range(0, n).Average(diff);
        // The step from the last column to the first (where two tiles meet) is like any step inside the tile.
        var inside = Enumerable.Range(1, n - 1).Average(x => Across(y => Math.Abs(shade[y * n + x] - shade[y * n + x - 1])));
        var seam = Across(y => Math.Abs(shade[y * n] - shade[y * n + n - 1]));
        var seamRows = Across(x => Math.Abs(shade[x] - shade[(n - 1) * n + x]));
        Assert.True(seam < inside * 1.6, $"columns: {seam} vs {inside}");
        Assert.True(seamRows < inside * 1.6, $"rows: {seamRows} vs {inside}");
        Assert.All(shade, s => Assert.InRange(s, -Parchment.MaxShift, Parchment.MaxShift));
    }

    [Fact]
    public void The_grain_alone_is_faint()
    {
        var grain = Parchment.Grain();
        for (var i = 3; i < grain.Length; i += 4)
            Assert.InRange(grain[i], 0, 70);
        // Some of it shows.
        Assert.Contains(grain.Where((_, i) => i % 4 == 3), a => a > 20);
    }

    [Fact]
    public void Old_settings_keep_the_effects_and_turning_them_off_shows_at_once()
    {
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{"VoiceEnabled":false}""")!.VisualEffects);

        var store = new InMemorySettingsStore();
        var keys = new ApiKeyProvider(store, new ReverseProtector(), () => null);
        var applied = new List<Appearance>();
        var vm = new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add);
        Assert.True(vm.VisualEffects);

        vm.VisualEffects = false;
        Assert.False(applied[^1].Effects);
        vm.CancelCommand.Execute(null);
        Assert.True(applied[^1].Effects);
        Assert.True(store.Load().VisualEffects);

        new SettingsViewModel(store, keys, () => { }, _ => null, applied.Add) { VisualEffects = false }.SaveCommand.Execute(null);
        Assert.False(store.Load().VisualEffects);
        Assert.False(Appearance.From(store.Load()).Effects);
    }

    private const string Long = "La puerta de la taberna se abre con un crujido y el viento trae olor a lluvia, a barro y a algo más viejo que nadie nombra.";

    [Fact]
    public void A_reply_that_opens_with_narration_gets_a_drop_cap_and_keeps_its_text()
    {
        var paragraphs = ChatMarkup.Parse(Long + "\n\n¿Qué hacés?");
        Assert.Equal("L", Illumination.Initial(paragraphs));
        var rest = Illumination.WithoutInitial(paragraphs);
        Assert.Equal("a puerta de la taberna", rest[0].Spans[0].Text[..22]);
        Assert.Equal(paragraphs[1], rest[1]);
        Assert.Equal(paragraphs.Count, rest.Count);

        // Short replies, headings, lists, names that speak, punctuation first and code keep their first letter.
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("Lira asiente.")));
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("# " + Long)));
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("- " + Long)));
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("**Mara:** " + Long)));
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("¡" + Long)));
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("«" + Long)));
        Assert.Null(Illumination.Initial(ChatMarkup.Parse("`x` " + Long)));
        Assert.Null(Illumination.Initial([]));
        var shortReply = ChatMarkup.Parse("Lira asiente.");
        Assert.Same(shortReply, Illumination.WithoutInitial(shortReply));

        // An italic opening and an accented letter are fine; "A" alone keeps the next word.
        Assert.Equal("É", Illumination.Initial(ChatMarkup.Parse("*É" + Long[1..] + "*")));
        var a = Illumination.WithoutInitial(ChatMarkup.Parse("A " + Long));
        Assert.StartsWith(" La puerta", a[0].Spans[0].Text);
    }

    [Fact]
    public void Names_that_speak_are_found_at_the_start_of_each_line()
    {
        var paragraph = ChatMarkup.Parse("**Mara:** ¿Quién anda ahí?\n**El guardia**: Nadie.\nY **Bram:** no contesta.")[0];
        var speakers = paragraph.Spans.Select((s, i) => (s.Text, Illumination.IsSpeaker(paragraph, i))).Where(t => t.Item2).Select(t => t.Text);
        Assert.Equal(["Mara:", "El guardia"], speakers);

        // Bold words that are not a name with a colon stay as they are.
        var plain = ChatMarkup.Parse("**¡Cuidado!** Una flecha.")[0];
        Assert.DoesNotContain(plain.Spans.Select((_, i) => Illumination.IsSpeaker(plain, i)), x => x);
        Assert.False(Illumination.IsSpeaker(plain, 9));
    }

    [Theory]
    [InlineData("---", true)]
    [InlineData("***", true)]
    [InlineData("* * *", true)]
    [InlineData("⁂", true)]
    [InlineData("___", true)]
    [InlineData("--", false)]
    [InlineData("--- y sigue", false)]
    [InlineData("La escena cambia.", false)]
    public void Scene_breaks_become_a_fleuron(string line, bool isBreak)
    {
        var paragraphs = ChatMarkup.Parse("Antes.\n\n" + line + "\n\nDespués.");
        Assert.Equal(isBreak, Illumination.IsSceneBreak(paragraphs[1]));
        Assert.False(Illumination.IsSceneBreak(paragraphs[0]));
    }
}
