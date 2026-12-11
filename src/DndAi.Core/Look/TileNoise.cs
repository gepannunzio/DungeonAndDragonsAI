namespace DndAi.Core.Look;

/// <summary>
/// Repeatable noise for the tiles the app draws (the parchment, the board's terrain): a hash per point and smooth value noise
/// whose lattice repeats on the tile, so the tiles meet without a seam.
/// </summary>
internal static class TileNoise
{
    /// <summary>A repeatable number in [0, 1) for a point.</summary>
    public static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / (double)0x1000000;
        }
    }

    /// <summary>Smooth value noise in [−1, 1] on a lattice of <paramref name="cells"/> per side of a <paramref name="size"/> tile.</summary>
    public static double Value(double x, double y, int cells, int seed, int size)
    {
        var step = (double)size / cells;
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

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
