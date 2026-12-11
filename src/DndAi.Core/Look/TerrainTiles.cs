using DndAi.Core.Combat;

namespace DndAi.Core.Look;

/// <summary>
/// The board's terrain, drawn by the app itself (no image files, no license): one tile per kind of terrain, over the palette's
/// color for it. A tile covers <see cref="Squares"/> × <see cref="Squares"/> squares and repeats without seams, so squares of the
/// same terrain join into one surface (a floor of flagstones, a wall of stone blocks) instead of repeating one square.
/// </summary>
public static class TerrainTiles
{
    /// <summary>A board square's side in pixels, the same as the board's.</summary>
    public const int Square = 40;

    /// <summary>Squares per side of a tile.</summary>
    public const int Squares = 4;

    /// <summary>The tile's side in pixels.</summary>
    public const int Size = Square * Squares;

    /// <summary>The terrain over its base color, as opaque BGRA pixels, row by row.</summary>
    public static byte[] Tile(TerrainKind kind, byte red, byte green, byte blue, int seed = 21)
    {
        Func<int, int, (double R, double G, double B)> paint = kind switch
        {
            TerrainKind.Wall => Blocks(seed),
            TerrainKind.Difficult => Rubble(seed),
            TerrainKind.Water => Waves(seed),
            TerrainKind.Door => Planks(seed),
            TerrainKind.Hazard => Embers(seed),
            _ => Flagstones(seed),
        };
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var (r, g, b) = paint(x, y);
                var i = (y * Size + x) * 4;
                pixels[i] = Clamp(blue * b);
                pixels[i + 1] = Clamp(green * g);
                pixels[i + 2] = Clamp(red * r);
                pixels[i + 3] = 255;
            }
        }
        return pixels;
    }

    /// <summary>
    /// Fog of war: slow banks of smoke over the palette's fog color, darker and lighter swirls that join across squares like the
    /// terrain. Opaque BGRA pixels, row by row.
    /// </summary>
    public static byte[] Mist(byte red, byte green, byte blue, int seed = 37)
    {
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                // The coordinates bent by a slower noise: the smoke curls instead of lying in blobs. Both repeat on the tile.
                var wx = x + 22 * TileNoise.Value(x, y, 4, seed + 1, Size);
                var wy = y + 22 * TileNoise.Value(x, y, 4, seed + 2, Size);
                var smoke = 0.55 * TileNoise.Value(wx, wy, 4, seed + 3, Size) + 0.27 * TileNoise.Value(wx, wy, 8, seed + 4, Size)
                    + 0.13 * TileNoise.Value(wx, wy, 16, seed + 5, Size) + 0.05 * TileNoise.Value(x, y, 32, seed + 6, Size);
                var f = 1 + 0.42 * smoke + 0.012 * (TileNoise.Hash(x, y, seed + 7) * 2 - 1);
                var i = (y * Size + x) * 4;
                pixels[i] = Clamp(blue * f);
                pixels[i + 1] = Clamp(green * f);
                pixels[i + 2] = Clamp(red * f);
                pixels[i + 3] = 255;
            }
        }
        return pixels;
    }

    // Each painter gives, for a pixel, how much each channel of the base color is kept (1 is the base itself).

    /// <summary>The floor: big irregular flagstones of slightly different shades, joined by thin mortar, calm under the tokens.</summary>
    private static Func<int, int, (double, double, double)> Flagstones(int seed)
    {
        var stones = new Cells(5, seed);
        return (x, y) =>
        {
            var (edge, cell) = stones.At(x, y);
            if (edge < 1.1)
                return (0.9, 0.9, 0.87);
            var tone = 0.965 + 0.07 * TileNoise.Hash(cell, 0, seed + 1);
            var grain = 0.02 * TileNoise.Value(x, y, 20, seed + 2, Size) + 0.012 * (TileNoise.Hash(x, y, seed + 3) * 2 - 1);
            // The stone's edge sinks a little before the mortar.
            var bevel = edge < 3.5 ? -0.025 * (1 - edge / 3.5) : 0;
            var f = tone + grain + bevel;
            return (f, f, f);
        };
    }

    /// <summary>A wall: rows of dressed stone blocks, every other row shifted half a block, with deep mortar and lit top edges.</summary>
    private static Func<int, int, (double, double, double)> Blocks(int seed) => (x, y) =>
    {
        const int high = 20, wide = 40;
        var row = y / high;
        var shifted = (x + (row % 2 == 0 ? 0 : wide / 2)) % Size;
        var column = shifted / wide;
        var inRowY = y % high;
        var inBlockX = shifted % wide;
        if (inRowY < 2 || inBlockX < 2)
            return (0.62, 0.6, 0.58);
        var tone = 0.9 + 0.2 * TileNoise.Hash(column, row, seed);
        var grain = 0.05 * TileNoise.Value(x, y, 16, seed + 1, Size) + 0.03 * (TileNoise.Hash(x, y, seed + 2) * 2 - 1);
        // Light from above: the block's top edge is brighter, its foot darker.
        var light = inRowY < 4 ? 0.12 : inRowY > high - 3 ? -0.08 : 0;
        var f = tone + grain + light;
        return (f, f, f);
    };

    /// <summary>Difficult ground: rough earth with stones scattered on it, each with a lit side and a shadow.</summary>
    private static Func<int, int, (double, double, double)> Rubble(int seed)
    {
        var random = new Random(seed);
        var stones = Enumerable.Range(0, 70)
            .Select(_ => (X: random.NextDouble() * Size, Y: random.NextDouble() * Size, R: 1.8 + random.NextDouble() * 3.6))
            .ToArray();
        return (x, y) =>
        {
            var f = 1 + 0.06 * TileNoise.Value(x, y, 8, seed + 1, Size) + 0.035 * (TileNoise.Hash(x, y, seed + 2) * 2 - 1);
            foreach (var (sx, sy, radius) in stones)
            {
                var dx = Wrap(x - sx);
                var dy = Wrap(y - sy);
                var d = Math.Sqrt(dx * dx + dy * dy);
                if (d > radius + 1.2)
                    continue;
                if (d > radius)
                {
                    // Its shadow falls down and to the right.
                    if (dx > 0 && dy > 0)
                        f -= 0.12;
                    continue;
                }
                // Lit from the top left.
                f = 0.74 + 0.18 * Math.Clamp((-dx - dy) / (radius * 1.4) + 0.5, 0, 1);
                break;
            }
            return (f, f * 0.99, f * 0.96);
        };
    }

    /// <summary>Water: slow ripples that bend with the current, lighter on their crests.</summary>
    private static Func<int, int, (double, double, double)> Waves(int seed) => (x, y) =>
    {
        var bend = TileNoise.Value(x, y, 4, seed, Size);
        var phase = 2 * Math.PI * (y / 16.0 + x / 80.0 + 0.45 * bend);
        var wave = Math.Sin(phase);
        var depth = 0.05 * TileNoise.Value(x, y, 8, seed + 1, Size);
        var f = 0.97 + 0.05 * wave + depth;
        // Crests catch the light: toward white.
        var crest = wave > 0.86 ? (wave - 0.86) / 0.14 * 0.22 : 0;
        return (f + crest, f + crest * 0.9, f + crest * 0.75);
    };

    /// <summary>A door: two upright wooden planks per square with their grain, a dark seam between them, and an iron band across.</summary>
    private static Func<int, int, (double, double, double)> Planks(int seed) => (x, y) =>
    {
        const int plank = Square / 2;
        var inSquareY = y % Square;
        if (inSquareY is >= 17 and < 23)
        {
            // Iron: dark and cold, its top edge lit, a rivet on each plank.
            var rivet = Math.Abs(x % plank - plank / 2) < 2 && inSquareY is >= 19 and < 21;
            var iron = rivet ? 0.85 : inSquareY == 17 ? 0.66 : 0.46;
            return (iron, iron, iron * 1.08);
        }
        if (x % plank == 0)
            return (0.55, 0.52, 0.5);
        var board = x / plank;
        var tone = 0.93 + 0.12 * TileNoise.Hash(board, 0, seed);
        // The grain runs along the plank: thin lines that wander a little from top to bottom.
        var wander = 1.8 * TileNoise.Value(x, y, 4, seed + 1 + board, Size);
        var grain = 0.06 * Math.Sin(2 * Math.PI * (x / 5.0 + wander)) + 0.02 * (TileNoise.Hash(x, y, seed + 2) * 2 - 1);
        var f = tone + grain;
        return (f, f, f);
    };

    /// <summary>A hazard: cracked, burning ground, dark crust broken by lines and spots that glow.</summary>
    private static Func<int, int, (double, double, double)> Embers(int seed)
    {
        var crust = new Cells(5, seed);
        return (x, y) =>
        {
            var (edge, cell) = crust.At(x, y);
            var glow = Math.Clamp(TileNoise.Value(x, y, 10, seed + 1, Size), 0, 1);
            if (edge < 1.4)
            {
                // The cracks glow, toward yellow.
                var heat = 1 - edge / 1.4;
                return (1.2 + 0.15 * heat, 1.1 + 0.5 * heat, 0.85 + 0.3 * heat);
            }
            var f = 0.78 + 0.1 * TileNoise.Hash(cell, 0, seed + 2) + 0.04 * (TileNoise.Hash(x, y, seed + 3) * 2 - 1);
            return glow > 0.55 ? (f + 0.35 * (glow - 0.55), f + 0.45 * (glow - 0.55), f) : (f, f * 0.95, f * 0.95);
        };
    }

    /// <summary>The shortest offset across the tile's edges, so shapes near one edge continue on the other.</summary>
    private static double Wrap(double d)
    {
        if (d > Size / 2.0)
            return d - Size;
        return d < -Size / 2.0 ? d + Size : d;
    }

    private static byte Clamp(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);

    /// <summary>
    /// Irregular cells (flagstones, a cracked crust): a feature point in each square of an n × n lattice that repeats on the
    /// tile; a pixel belongs to the nearest point, and its distance to the cell's edge tells the mortar or the crack.
    /// </summary>
    private sealed class Cells
    {
        private readonly int _n;
        private readonly (double X, double Y)[] _points;

        public Cells(int n, int seed)
        {
            _n = n;
            var step = (double)Size / n;
            _points = new (double, double)[n * n];
            for (var cy = 0; cy < n; cy++)
            {
                for (var cx = 0; cx < n; cx++)
                {
                    _points[cy * n + cx] = ((cx + 0.15 + 0.7 * TileNoise.Hash(cx, cy, seed)) * step,
                        (cy + 0.15 + 0.7 * TileNoise.Hash(cx, cy, seed + 7)) * step);
                }
            }
        }

        /// <summary>How far the pixel is from the edge between its cell and the next one, and which cell it is in.</summary>
        public (double Edge, int Cell) At(int x, int y)
        {
            var step = (double)Size / _n;
            var cx = (int)(x / step);
            var cy = (int)(y / step);
            double best = double.MaxValue, second = double.MaxValue;
            var cell = 0;
            for (var oy = -1; oy <= 1; oy++)
            {
                for (var ox = -1; ox <= 1; ox++)
                {
                    var nx = ((cx + ox) % _n + _n) % _n;
                    var ny = ((cy + oy) % _n + _n) % _n;
                    var (px, py) = _points[ny * _n + nx];
                    var dx = Wrap(x - px);
                    var dy = Wrap(y - py);
                    var d = Math.Sqrt(dx * dx + dy * dy);
                    if (d < best)
                    {
                        second = best;
                        best = d;
                        cell = ny * _n + nx;
                    }
                    else if (d < second)
                    {
                        second = d;
                    }
                }
            }
            return ((second - best) / 2, cell);
        }
    }
}
