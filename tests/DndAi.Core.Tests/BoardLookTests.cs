using DndAi.Core.Combat;
using DndAi.Core.Look;

namespace DndAi.Core.Tests;

public class BoardLookTests
{
    // The palette's colors for each terrain (Pergamino.xaml).
    private static readonly Dictionary<TerrainKind, (byte R, byte G, byte B)> Colors = new()
    {
        [TerrainKind.Open] = (0xE9, 0xD8, 0xAE),
        [TerrainKind.Wall] = (0x4A, 0x3A, 0x26),
        [TerrainKind.Difficult] = (0xC9, 0xA8, 0x6A),
        [TerrainKind.Water] = (0x7F, 0xA6, 0xB5),
        [TerrainKind.Door] = (0x8C, 0x5A, 0x2B),
        [TerrainKind.Hazard] = (0xB5, 0x52, 0x3A),
    };

    private static byte[] TileOf(TerrainKind kind, int seed = 21)
    {
        var (r, g, b) = Colors[kind];
        return TerrainTiles.Tile(kind, r, g, b, seed);
    }

    private static double Light(byte[] tile, int x, int y)
    {
        var i = (y * TerrainTiles.Size + x) * 4;
        return (tile[i] + tile[i + 1] + tile[i + 2]) / 3.0;
    }

    [Fact]
    public void Each_terrain_has_its_own_drawing_the_same_every_time_and_near_its_color()
    {
        var tiles = Enum.GetValues<TerrainKind>().ToDictionary(k => k, k => TileOf(k));
        foreach (var (kind, tile) in tiles)
        {
            Assert.Equal(TerrainTiles.Size * TerrainTiles.Size * 4, tile.Length);
            Assert.Equal(tile, TileOf(kind));
            Assert.NotEqual(tile, TileOf(kind, seed: 22));
            for (var i = 3; i < tile.Length; i += 4)
                Assert.Equal(255, tile[i]);

            // On average it is still the palette's color, so the legend and the tokens on it read as before.
            var (r, g, b) = Colors[kind];
            var average = Enumerable.Range(0, tile.Length / 4).Average(p => (tile[p * 4] + tile[p * 4 + 1] + tile[p * 4 + 2]) / 3.0);
            var baseLight = (r + g + b) / 3.0;
            Assert.InRange(average / baseLight, 0.78, 1.12);

            // And it is drawn: not one flat color.
            var lights = Enumerable.Range(0, TerrainTiles.Size).Select(x => Light(tile, x, x * 7 % TerrainTiles.Size)).ToList();
            Assert.True(lights.Max() - lights.Min() > 8, $"{kind} is flat");
        }
        Assert.Equal(tiles.Count, tiles.Values.Distinct().Count());
    }

    [Fact]
    public void A_terrain_tile_meets_the_next_without_a_seam()
    {
        const int n = TerrainTiles.Size;
        foreach (var kind in Enum.GetValues<TerrainKind>())
        {
            var tile = TileOf(kind);
            double Columns(int a, int b) => Enumerable.Range(0, n).Average(y => Math.Abs(Light(tile, a, y) - Light(tile, b, y)));
            double Rows(int a, int b) => Enumerable.Range(0, n).Average(x => Math.Abs(Light(tile, x, a) - Light(tile, x, b)));

            // Where two tiles meet, the step is no bigger than the biggest step inside one (a mortar line, a plank's seam).
            var inside = Enumerable.Range(1, n - 1).Max(x => Columns(x - 1, x));
            Assert.True(Columns(n - 1, 0) <= inside + 0.5, $"{kind}, columns: {Columns(n - 1, 0)} vs {inside}");
            var insideRows = Enumerable.Range(1, n - 1).Max(y => Rows(y - 1, y));
            Assert.True(Rows(n - 1, 0) <= insideRows + 0.5, $"{kind}, rows: {Rows(n - 1, 0)} vs {insideRows}");
        }
    }

    [Fact]
    public void The_fog_is_smoke_that_joins_across_squares()
    {
        const int n = TerrainTiles.Size;
        var fog = TerrainTiles.Mist(0x4B, 0x42, 0x38);
        Assert.Equal(fog, TerrainTiles.Mist(0x4B, 0x42, 0x38));
        Assert.NotEqual(fog, TerrainTiles.Mist(0x4B, 0x42, 0x38, seed: 38));
        for (var i = 3; i < fog.Length; i += 4)
            Assert.Equal(255, fog[i]);
        var average = Enumerable.Range(0, fog.Length / 4).Average(p => (fog[p * 4] + fog[p * 4 + 1] + fog[p * 4 + 2]) / 3.0);
        Assert.InRange(average / ((0x4B + 0x42 + 0x38) / 3.0), 0.85, 1.15);
        var lights = Enumerable.Range(0, n).Select(x => Light(fog, x, x * 7 % n)).ToList();
        Assert.True(lights.Max() - lights.Min() > 10, "flat fog");

        // Smooth smoke: the step across the tile's edge is like any step inside.
        double Columns(int a, int b) => Enumerable.Range(0, n).Average(y => Math.Abs(Light(fog, a, y) - Light(fog, b, y)));
        double Rows(int a, int b) => Enumerable.Range(0, n).Average(x => Math.Abs(Light(fog, x, a) - Light(fog, x, b)));
        Assert.True(Columns(n - 1, 0) <= Enumerable.Range(1, n - 1).Max(x => Columns(x - 1, x)) + 0.5);
        Assert.True(Rows(n - 1, 0) <= Enumerable.Range(1, n - 1).Max(y => Rows(y - 1, y)) + 0.5);
    }

    [Fact]
    public void A_tile_covers_whole_squares_of_the_board()
    {
        Assert.Equal(TerrainTiles.Square * TerrainTiles.Squares, TerrainTiles.Size);
        Assert.Equal(ViewModels.CombatBoardViewModel.CellSize, TerrainTiles.Square);
    }
}
