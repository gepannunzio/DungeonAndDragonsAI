using DndAi.Core.Combat;

namespace DndAi.Core.Look;

/// <summary>
/// The weather over the board, drawn by the app itself: one seamless, see-through tile per kind (rain streaks, snowflakes,
/// banks of mist, blown sand, rising embers) that the board repeats over the map and slides along its <see cref="Drift"/>, so
/// the rain falls and the snow drifts down. No image files.
/// </summary>
public static class WeatherTiles
{
    /// <summary>The tile's side in pixels (six and a bit squares of the board).</summary>
    public const int Size = 256;

    /// <summary>
    /// How the tile moves: the pixels it slides in one loop (whole tiles each way, so the loop has no seam; the streaks are
    /// drawn along the same line) and how long a loop takes. Nothing moves for no weather.
    /// </summary>
    public static (double X, double Y, double Seconds) Drift(BoardWeather weather) => weather switch
    {
        BoardWeather.Rain => (-Size, 4 * Size, 3.2),
        BoardWeather.Storm => (-2 * Size, 4 * Size, 2.2),
        BoardWeather.Snow => (Size, 6 * Size, 26),
        BoardWeather.Mist => (Size, 0, 45),
        BoardWeather.Sand => (-4 * Size, Size, 2.8),
        BoardWeather.Embers => (Size, -4 * Size, 18),
        _ => (0, 0, 0),
    };

    /// <summary>The weather's tile as BGRA pixels with straight alpha, row by row; empty (all clear) for no weather.</summary>
    public static byte[] Tile(BoardWeather weather, int seed = 53)
    {
        var canvas = new Canvas();
        var random = new Random(seed);
        var (dx, dy, _) = Drift(weather);
        var length = Math.Sqrt(dx * dx + dy * dy);
        var along = length == 0 ? (0.0, 1.0) : (dx / length, dy / length);
        switch (weather)
        {
            case BoardWeather.Rain:
                for (var i = 0; i < 110; i++)
                    canvas.Streak(random.NextDouble() * Size, random.NextDouble() * Size, along, 12 + random.NextDouble() * 18, (205, 220, 240), 0.35 + random.NextDouble() * 0.35);
                break;
            case BoardWeather.Storm:
                for (var i = 0; i < 190; i++)
                    canvas.Streak(random.NextDouble() * Size, random.NextDouble() * Size, along, 18 + random.NextDouble() * 26, (190, 205, 232), 0.25 + random.NextDouble() * 0.35);
                break;
            case BoardWeather.Snow:
                for (var i = 0; i < 150; i++)
                {
                    var near = random.NextDouble();
                    canvas.Flake(random.NextDouble() * Size, random.NextDouble() * Size, 0.9 + 1.9 * near, (250, 252, 255), 0.45 + 0.5 * near);
                }
                break;
            case BoardWeather.Mist:
                canvas.Haze((230, 232, 236), (x, y) =>
                {
                    var n = 0.6 * TileNoise.Value(x, y, 3, seed + 1, Size) + 0.3 * TileNoise.Value(x, y, 6, seed + 2, Size)
                        + 0.1 * TileNoise.Value(x, y, 12, seed + 3, Size);
                    return Math.Clamp(0.13 + 0.34 * n, 0, 0.4);
                });
                break;
            case BoardWeather.Sand:
                canvas.Haze((196, 158, 98), (x, y) => Math.Clamp(0.11 + 0.1 * TileNoise.Value(x, y, 4, seed + 4, Size), 0, 0.24));
                for (var i = 0; i < 120; i++)
                    canvas.Streak(random.NextDouble() * Size, random.NextDouble() * Size, along, 14 + random.NextDouble() * 34, (214, 182, 124), 0.18 + random.NextDouble() * 0.28);
                for (var i = 0; i < 160; i++)
                    canvas.Flake(random.NextDouble() * Size, random.NextDouble() * Size, 0.7, (170, 132, 80), 0.5);
                break;
            case BoardWeather.Embers:
                for (var i = 0; i < 55; i++)
                {
                    var heat = random.NextDouble();
                    var color = ((byte)255, (byte)(110 + 110 * heat), (byte)(30 + 60 * heat));
                    var x = random.NextDouble() * Size;
                    var y = random.NextDouble() * Size;
                    canvas.Flake(x, y, 3.2 + 1.5 * heat, color, 0.16);
                    canvas.Flake(x, y, 1 + 0.8 * heat, color, 0.95);
                }
                for (var i = 0; i < 40; i++)
                    canvas.Flake(random.NextDouble() * Size, random.NextDouble() * Size, 1.1, (120, 116, 112), 0.55);
                break;
        }
        return canvas.Pixels();
    }

    /// <summary>A see-through tile painted "over", in premultiplied color, wrapping at the edges so it repeats without seams.</summary>
    private sealed class Canvas
    {
        private readonly double[] _r = new double[Size * Size];
        private readonly double[] _g = new double[Size * Size];
        private readonly double[] _b = new double[Size * Size];
        private readonly double[] _a = new double[Size * Size];

        private void Over(int x, int y, (byte R, byte G, byte B) color, double alpha)
        {
            if (alpha <= 0)
                return;
            alpha = Math.Min(alpha, 1);
            var i = ((y % Size + Size) % Size) * Size + (x % Size + Size) % Size;
            _r[i] = color.R * alpha + _r[i] * (1 - alpha);
            _g[i] = color.G * alpha + _g[i] * (1 - alpha);
            _b[i] = color.B * alpha + _b[i] * (1 - alpha);
            _a[i] = alpha + _a[i] * (1 - alpha);
        }

        /// <summary>A point spread over the four pixels around it, so thin lines stay smooth.</summary>
        private void Splat(double x, double y, (byte, byte, byte) color, double alpha)
        {
            var x0 = (int)Math.Floor(x);
            var y0 = (int)Math.Floor(y);
            var fx = x - x0;
            var fy = y - y0;
            Over(x0, y0, color, alpha * (1 - fx) * (1 - fy));
            Over(x0 + 1, y0, color, alpha * fx * (1 - fy));
            Over(x0, y0 + 1, color, alpha * (1 - fx) * fy);
            Over(x0 + 1, y0 + 1, color, alpha * fx * fy);
        }

        /// <summary>A thin streak along the drift, faint at its tail and brightest at its head.</summary>
        public void Streak(double x, double y, (double X, double Y) along, double length, (byte, byte, byte) color, double alpha)
        {
            for (var t = 0.0; t <= length; t += 0.5)
                Splat(x + along.X * t, y + along.Y * t, color, alpha * (0.25 + 0.75 * t / length) * 0.6);
        }

        /// <summary>A soft round speck: a snowflake, a grain of sand, an ember and its glow.</summary>
        public void Flake(double x, double y, double radius, (byte, byte, byte) color, double alpha)
        {
            var reach = (int)Math.Ceiling(radius + 1);
            for (var py = -reach; py <= reach; py++)
            {
                for (var px = -reach; px <= reach; px++)
                {
                    var cx = Math.Floor(x) + px + 0.5;
                    var cy = Math.Floor(y) + py + 0.5;
                    var d = Math.Sqrt((cx - x) * (cx - x) + (cy - y) * (cy - y)) / radius;
                    if (d < 1)
                        Over((int)Math.Floor(cx), (int)Math.Floor(cy), color, alpha * (1 - d * d));
                }
            }
        }

        /// <summary>A wash over the whole tile, as see-through as the function says at each pixel.</summary>
        public void Haze((byte, byte, byte) color, Func<int, int, double> alpha)
        {
            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                    Over(x, y, color, alpha(x, y));
            }
        }

        public byte[] Pixels()
        {
            var pixels = new byte[Size * Size * 4];
            for (var i = 0; i < _a.Length; i++)
            {
                var a = _a[i];
                if (a <= 0)
                    continue;
                pixels[i * 4] = (byte)Math.Clamp(Math.Round(_b[i] / a), 0, 255);
                pixels[i * 4 + 1] = (byte)Math.Clamp(Math.Round(_g[i] / a), 0, 255);
                pixels[i * 4 + 2] = (byte)Math.Clamp(Math.Round(_r[i] / a), 0, 255);
                pixels[i * 4 + 3] = (byte)Math.Clamp(Math.Round(a * 255), 0, 255);
            }
            return pixels;
        }
    }
}
