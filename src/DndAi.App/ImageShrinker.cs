using System.IO;
using System.Windows.Media.Imaging;

namespace DndAi.App;

/// <summary>Makes a big picture the player brings smaller before it is kept or sent: a JPEG of at most 1024 pixels a side.</summary>
public static class ImageShrinker
{
    private const int MaxSide = 1024;

    public static byte[]? Shrink(string path)
    {
        var frame = BitmapFrame.Create(new Uri(path), BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
        var scale = Math.Min(1.0, (double)MaxSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
        BitmapSource source = scale < 1.0 ? new TransformedBitmap(frame, new System.Windows.Media.ScaleTransform(scale, scale)) : frame;
        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var memory = new MemoryStream();
        encoder.Save(memory);
        return memory.ToArray();
    }
}
