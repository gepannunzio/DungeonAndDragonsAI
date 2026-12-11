using DndAi.Core.Combat;

namespace DndAi.Core.Look;

/// <summary>
/// How dark each part of the board is, for the app to lay over the terrain (under the tokens): a small picture, a few pixels
/// per square, that the board stretches smooth. At dusk, an even amber wash that deepens toward the edges. At night and in
/// darkness, each of the party's standing characters carries a torch's light (bright for 20 feet, dim for 20 more) that walls
/// stop, and the rest is dark: blue under the moon, black underground.
/// </summary>
/// <param name="Pixels">BGRA with straight alpha, row by row.</param>
public sealed record LightMap(int Width, int Height, byte[] Pixels)
{
    /// <summary>Pixels per side of a square.</summary>
    public const int PerSquare = 8;

    /// <summary>A torch: bright light this far, in feet...</summary>
    public const int BrightFeet = 20;

    /// <summary>...and dim light up to this far.</summary>
    public const int DimFeet = 40;

    private readonly record struct Shade(double R, double G, double B, double A);

    // The dark where no light reaches, and the warm glow where a torch is bright.
    private static readonly Shade Moonlit = new(12, 22, 52, 0.66);
    private static readonly Shade Black = new(5, 5, 9, 0.88);
    private static readonly Shade Torch = new(255, 150, 50, 0.2);
    private static readonly Shade Amber = new(150, 72, 24, 0.17);

    /// <summary>What lights the board, for a caller to see whether it changed: the light, the size, the walls and each light's place.</summary>
    public static string KeyOf(BoardState state)
    {
        if (state.Light == BoardLight.Day)
            return "day";
        var walls = string.Join(",", state.Terrain.Where(t => t.Value == TerrainKind.Wall).Select(t => t.Key.ToString()).Order(StringComparer.Ordinal));
        var lights = string.Join(",", Sources(state).Select(t => $"{t.Pos}x{t.Size}"));
        return $"{state.Light}|{state.Width}x{state.Height}|{walls}|{lights}";
    }

    /// <summary>The board's darkness, or null in daylight (nothing to lay over it).</summary>
    public static LightMap? For(BoardState state)
    {
        if (state.Light == BoardLight.Day || state.Width <= 0 || state.Height <= 0)
            return null;
        var width = state.Width * PerSquare;
        var height = state.Height * PerSquare;
        var pixels = new byte[width * height * 4];
        if (state.Light == BoardLight.Dusk)
        {
            // The low sun's color everywhere, a little deeper away from the middle.
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var dx = (x + 0.5) / width - 0.5;
                    var dy = (y + 0.5) / height - 0.5;
                    var edge = Math.Min(1, (dx * dx + dy * dy) * 2);
                    Put(pixels, (y * width + x) * 4, Amber with { A = Amber.A + 0.16 * edge });
                }
            }
            return new LightMap(width, height, pixels);
        }

        var dark = state.Light == BoardLight.Night ? Moonlit : Black;
        // Each light: its middle, in squares, and the squares it reaches (what someone standing there would see).
        var lights = Sources(state).Select(token =>
        {
            var view = FogOfWar.Sight(state with { Tokens = [token with { Side = TokenSide.Party, HitPoints = null }] });
            return (X: token.Pos.Col + token.Size / 2.0, Y: token.Pos.Row + token.Size / 2.0, View: view);
        }).ToList();
        var bright = BrightFeet / 5.0;
        var dim = DimFeet / 5.0;
        for (var y = 0; y < height; y++)
        {
            var sy = (y + 0.5) / PerSquare;
            for (var x = 0; x < width; x++)
            {
                var sx = (x + 0.5) / PerSquare;
                var square = new GridPos((int)sx, (int)sy);
                var light = 0.0;
                foreach (var (lx, ly, view) in lights)
                {
                    if (view.At(square) != FogLevel.Clear)
                        continue;
                    var d = Math.Sqrt((sx - lx) * (sx - lx) + (sy - ly) * (sy - ly));
                    light = Math.Max(light, Glow(d, bright, dim));
                }
                Put(pixels, (y * width + x) * 4, Mix(dark, Torch, light));
            }
        }
        return new LightMap(width, height, pixels);
    }

    /// <summary>The party's standing characters, who carry the light.</summary>
    private static IEnumerable<BoardToken> Sources(BoardState state) =>
        state.Tokens.Where(t => t.Side == TokenSide.Party && t.HitPoints is not <= 0 && state.Contains(t.Pos));

    /// <summary>
    /// How lit a point this far from a torch is: 1 at the torch, a little less toward the edge of its bright light, about a
    /// third in its dim light, 0 past it, soft between.
    /// </summary>
    internal static double Glow(double distance, double bright, double dim)
    {
        var falloff = 1 - 0.3 * Math.Pow(Math.Min(1, distance / bright), 2);
        return 0.7 * (1 - SmoothStep(bright - 0.75, bright + 0.75, distance)) * falloff + 0.3 * (1 - SmoothStep(dim - 1, dim + 0.5, distance));
    }

    private static double SmoothStep(double from, double to, double x)
    {
        var t = Math.Clamp((x - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static Shade Mix(Shade a, Shade b, double t) =>
        new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);

    private static void Put(byte[] pixels, int i, Shade shade)
    {
        pixels[i] = (byte)Math.Clamp(Math.Round(shade.B), 0, 255);
        pixels[i + 1] = (byte)Math.Clamp(Math.Round(shade.G), 0, 255);
        pixels[i + 2] = (byte)Math.Clamp(Math.Round(shade.R), 0, 255);
        pixels[i + 3] = (byte)Math.Clamp(Math.Round(shade.A * 255), 0, 255);
    }

    /// <summary>How dark a point is (its alpha, 0 to 1), for tests and the page.</summary>
    public double DarknessAt(double col, double row)
    {
        var x = Math.Clamp((int)(col * PerSquare), 0, Width - 1);
        var y = Math.Clamp((int)(row * PerSquare), 0, Height - 1);
        return Pixels[(y * Width + x) * 4 + 3] / 255.0;
    }
}
