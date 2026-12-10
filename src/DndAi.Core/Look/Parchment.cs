namespace DndAi.Core.Look;

/// <summary>
/// The parchment's grain, drawn by the app itself (no image file, no license): soft blotches, a fine grain and a few fibers
/// over a base color, in a square that tiles without seams. The App turns each tile into a repeating brush for a paper
/// surface (the panels, the sheet), and <see cref="Grain"/> into a see-through layer over the window's gradient.
/// </summary>
public static class Parchment
{
    /// <summary>The tile's side in pixels; every pattern repeats on it, so the tiles meet without a seam.</summary>
    public const int Size = 512;

    /// <summary>How far a pixel strays from the base color at most (a fraction of its brightness), so text keeps its contrast.</summary>
    public const double MaxShift = 0.07;

    /// <summary>The base color with the grain, as opaque BGRA pixels, row by row.</summary>
    public static byte[] Tile(byte red, byte green, byte blue, int seed = 7)
    {
        var shade = Shade(seed);
        var pixels = new byte[Size * Size * 4];
        for (var i = 0; i < shade.Length; i++)
        {
            var f = 1 + shade[i];
            // Darker spots go warmer, as old paper browns: blue drops a little more than red.
            pixels[i * 4] = Clamp(blue * (f < 1 ? f * f : f));
            pixels[i * 4 + 1] = Clamp(green * f);
            pixels[i * 4 + 2] = Clamp(red * f);
            pixels[i * 4 + 3] = 255;
        }
        return pixels;
    }

    /// <summary>
    /// The grain alone, as BGRA pixels with straight alpha: brown where the paper darkens, cream where it lightens, both faint,
    /// to lay over a gradient that a tile cannot repeat.
    /// </summary>
    public static byte[] Grain(int seed = 7)
    {
        var shade = Shade(seed);
        var pixels = new byte[Size * Size * 4];
        for (var i = 0; i < shade.Length; i++)
        {
            var s = shade[i];
            var (r, g, b) = s < 0 ? (60, 38, 16) : (255, 246, 222);
            pixels[i * 4] = (byte)b;
            pixels[i * 4 + 1] = (byte)g;
            pixels[i * 4 + 2] = (byte)r;
            pixels[i * 4 + 3] = Clamp(Math.Abs(s) / MaxShift * 70);
        }
        return pixels;
    }

    /// <summary>How much each pixel lightens (+) or darkens (−) the base, within ±<see cref="MaxShift"/>.</summary>
    public static double[] Shade(int seed = 7)
    {
        var shade = new double[Size * Size];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                // Clouds of every size, none much stronger than the rest (so the repeat does not show), and a fine grain;
                // each pattern's lattice repeats on the tile.
                var value = 0.013 * Noise(x, y, 4, seed)
                    + 0.011 * Noise(x, y, 8, seed + 1)
                    + 0.009 * Noise(x, y, 16, seed + 2)
                    + 0.007 * Noise(x, y, 32, seed + 5)
                    + 0.005 * Noise(x, y, 64, seed + 6)
                    + 0.005 * (Hash(x, y, seed + 3) * 2 - 1);
                shade[y * Size + x] = value;
            }
        }
        Fibers(shade, seed + 4);
        for (var i = 0; i < shade.Length; i++)
            shade[i] = Math.Clamp(shade[i], -MaxShift, MaxShift);
        return shade;
    }

    /// <summary>Short, thin, slightly darker strokes in every direction, wrapping around the tile's edges.</summary>
    private static void Fibers(double[] shade, int seed)
    {
        var random = new Random(seed);
        for (var n = 0; n < 520; n++)
        {
            double x = random.Next(Size), y = random.Next(Size);
            var angle = random.NextDouble() * Math.PI;
            var length = 5 + random.Next(18);
            var depth = 0.010 + random.NextDouble() * 0.014;
            var bend = (random.NextDouble() - 0.5) * 0.08;
            for (var step = 0; step < length; step++)
            {
                angle += bend;
                x += Math.Cos(angle);
                y += Math.Sin(angle);
                // Fainter at both ends.
                var fade = Math.Sin(Math.PI * (step + 0.5) / length);
                var px = ((int)Math.Floor(x) % Size + Size) % Size;
                var py = ((int)Math.Floor(y) % Size + Size) % Size;
                shade[py * Size + px] -= depth * fade;
            }
        }
    }

    /// <summary>Smooth value noise in [−1, 1] on a lattice of <paramref name="cells"/> per side, repeating on the tile.</summary>
    private static double Noise(double x, double y, int cells, int seed)
    {
        var step = (double)Size / cells;
        var fx = x / step;
        var fy = y / step;
        var x0 = (int)Math.Floor(fx);
        var y0 = (int)Math.Floor(fy);
        var tx = Smooth(fx - x0);
        var ty = Smooth(fy - y0);
        double At(int cx, int cy) => Hash(((cx % cells) + cells) % cells, ((cy % cells) + cells) % cells, seed) * 2 - 1;
        var top = Lerp(At(x0, y0), At(x0 + 1, y0), tx);
        var bottom = Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx);
        return Lerp(top, bottom, ty);
    }

    /// <summary>A repeatable number in [0, 1) for a point.</summary>
    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0x1000000;
        }
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static byte Clamp(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
}
