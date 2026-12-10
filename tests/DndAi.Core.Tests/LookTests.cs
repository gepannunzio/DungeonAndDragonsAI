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
}
