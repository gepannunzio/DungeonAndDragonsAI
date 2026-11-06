using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DndAi.App;

/// <summary>
/// Makes a big picture the player brings smaller before it is kept or sent, at most 1024 pixels a side. A picture with
/// transparency stays a PNG, so its clear parts do not turn into a white or black frame; any other becomes a JPEG.
/// </summary>
public static class ImageShrinker
{
    private const int MaxSide = 1024;

    public static byte[]? Shrink(string path)
    {
        var frame = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
        BitmapSource source = scale < 1.0 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : frame;
        var transparent = frame.Format == PixelFormats.Bgra32 || frame.Format == PixelFormats.Pbgra32 || frame.Format == PixelFormats.Indexed8
            || frame.Format.ToString().Contains("A", StringComparison.Ordinal) && frame.Format != PixelFormats.Default;
        BitmapEncoder encoder = transparent ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var memory = new MemoryStream();
        encoder.Save(memory);
        return memory.ToArray();
    }
}
