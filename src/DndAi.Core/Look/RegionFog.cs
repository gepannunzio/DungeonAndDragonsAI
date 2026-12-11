using DndAi.Core.Story;

namespace DndAi.Core.Look;

/// <summary>
/// The unexplored land of the region map: blank parchment, as if the map maker had not drawn it yet, over everything far from
/// the places the party knows, with a ragged edge. A small picture (<see cref="LongSide"/> pixels on the map's longer side) that
/// the screen stretches over the map, like the board's darkness. The DM sees through it at half.
/// </summary>
public static class RegionFog
{
    /// <summary>Pixels on the map's longer side.</summary>
    public const int LongSide = 192;

    /// <summary>Clear this far around a known place, as a part of the map's longer side...</summary>
    public const double ClearRadius = 0.12;

    /// <summary>...and blank parchment from this far.</summary>
    public const double FullRadius = 0.21;

    /// <summary>How thick the parchment is for the players and, seen through, for the DM.</summary>
    public const double PlayerAlpha = 0.93;

    public const double DmAlpha = 0.45;

    // Unwritten parchment, a little warmer than the paper around the map.
    private const byte Red = 233, Green = 220, Blue = 190;

    /// <summary>
    /// The fog over a map <paramref name="width"/> by <paramref name="height"/> (any unit), or null when there is none: the fog is
    /// off, or the map has no places at all (a map nobody pinned is shown whole). With places but none known, it covers it all.
    /// </summary>
    public static LightMap? For(RegionMap map, double width, double height, bool seeThrough)
    {
        if (!map.Fog || map.Places.Count == 0 || width <= 0 || height <= 0)
            return null;
        var wide = width >= height;
        var pixelsWide = wide ? LongSide : Math.Max(1, (int)Math.Round(LongSide * width / height));
        var pixelsHigh = wide ? Math.Max(1, (int)Math.Round(LongSide * height / width)) : LongSide;
        var longest = Math.Max(pixelsWide, pixelsHigh);
        var known = map.Places.Where(p => p.Known)
            .Select(p => (X: p.X / 100 * pixelsWide, Y: p.Y / 100 * pixelsHigh))
            .ToList();
        var alpha = seeThrough ? DmAlpha : PlayerAlpha;
        var pixels = new byte[pixelsWide * pixelsHigh * 4];
        for (var y = 0; y < pixelsHigh; y++)
        {
            for (var x = 0; x < pixelsWide; x++)
            {
                var nearest = double.MaxValue;
                foreach (var (px, py) in known)
                {
                    var dx = x + 0.5 - px;
                    var dy = y + 0.5 - py;
                    nearest = Math.Min(nearest, dx * dx + dy * dy);
                }
                // Distance as a part of the longer side, with a ragged edge (never moving: the same map gives the same fog).
                var distance = known.Count == 0 ? double.MaxValue
                    : Math.Sqrt(nearest) / longest + 0.035 * TileNoise.Value(x, y, 12, 7, longest) + 0.015 * TileNoise.Value(x, y, 36, 11, longest);
                var cover = Math.Clamp((distance - ClearRadius) / (FullRadius - ClearRadius), 0, 1);
                var at = (y * pixelsWide + x) * 4;
                pixels[at] = Blue;
                pixels[at + 1] = Green;
                pixels[at + 2] = Red;
                pixels[at + 3] = (byte)Math.Round(255 * alpha * cover * cover * (3 - 2 * cover));
            }
        }
        return new LightMap(pixelsWide, pixelsHigh, pixels);
    }
}
