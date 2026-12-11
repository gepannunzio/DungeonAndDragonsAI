using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace DndAi.App;

/// <summary>Visible when the value is null (or an empty string); pass "invert" to flip it.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isNull = value is null || value is string { Length: 0 };
        if (parameter is "invert")
            isNull = !isNull;
        return isNull ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (parameter is "invert")
            flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Looks up a theme brush by its resource key, for swatches whose color comes from the view model.</summary>
public sealed class ResourceKeyToBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string key ? Application.Current.TryFindResource(key) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Upper-cases a label, such as "Fuerza" to "FUERZA", for the sheet's printed captions.</summary>
public sealed class UpperCaseConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value?.ToString()?.ToUpper(CultureInfo.GetCultureInfo("es"));

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>True when a count reaches the parameter, so the second of three death-save dots fills at 2.</summary>
public sealed class AtLeastConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int count && int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var threshold) && count >= threshold;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>"#E8893C" to a brush, for theme swatches described in Core.</summary>
public sealed class ColorTextToBrushConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string text)
            return null;
        try
        {
            var brush = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(text));
            brush.Freeze();
            return brush;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible only when every bound value is true.</summary>
public sealed class AllTrueToVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.All(v => v is true) ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when any of the bound values is true (a box that shows while it has something, or while editing).</summary>
public sealed class AnyTrueToVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Any(v => v is true) ? Visibility.Visible : Visibility.Collapsed;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// Loads a picture from a file without keeping the file open, so it can be moved or deleted later. A parameter is the width
/// to decode it at (a card's cover needs no full-size picture in memory).
/// </summary>
public sealed class ImageFileConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } path || !System.IO.File.Exists(path))
            return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(path);
            if (parameter is string width && int.TryParse(width, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pixels) && pixels > 0)
                image.DecodePixelWidth = pixels;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UriFormatException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// A small picture (a token's portrait, its face in the initiative strip) decoded once per file, version and width, and shared
/// by every place that draws it: the board is rebuilt on every change, and a portrait is a big file to decode again each time.
/// The parameter is the decoded width in pixels (96 by default). The file is never locked.
/// </summary>
public sealed class ThumbnailConverter : IValueConverter
{
    private static readonly Dictionary<(string Path, long Stamp, int Width), BitmapSource> Cache = [];

    /// <summary>Enough for a big table's faces; past it the cache starts over.</summary>
    private const int MaxCached = 200;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } path)
            return null;
        var width = parameter is string text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var pixels) && pixels > 0 ? pixels : 96;
        long stamp;
        try
        {
            var file = new System.IO.FileInfo(path);
            if (!file.Exists)
                return null;
            stamp = file.LastWriteTimeUtc.Ticks;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
        if (Cache.TryGetValue((path, stamp, width), out var cached))
            return cached;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = width;
            image.EndInit();
            image.Freeze();
            if (Cache.Count >= MaxCached)
                Cache.Clear();
            Cache[(path, stamp, width)] = image;
            return image;
        }
        catch (Exception ex) when (ex is System.IO.IOException or NotSupportedException or UriFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The width the full sheet is drawn at: the room it has (its scroll viewer's width less the scroll bar, at most the
/// parameter, 1500) times the zoom. Values: the scroll viewer's ActualWidth, then the zoom level.
/// </summary>
public sealed class ZoomWidthConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not double room || values[1] is not double zoom || room <= 0)
            return double.NaN;
        var max = double.TryParse(parameter as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var m) ? m : double.PositiveInfinity;
        return Math.Max(100, Math.Min(room - 24, max) * zoom);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The paragraph the DM's voice is reading in one message: values are the message, the narrator's <c>SpeakingEntry</c> and its
/// <c>SpeakingParagraph</c>. -1 when it reads another message, or none.
/// </summary>
public sealed class SpeakingParagraphConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length == 3 && values[0] is { } entry && ReferenceEquals(entry, values[1]) && values[2] is int paragraph ? paragraph : -1;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>How big each die is drawn, from how many there are: one big die, a handful smaller, a pile smaller still.</summary>
public sealed class DieSizeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => (value as int? ?? 1) switch
    {
        <= 1 => 72.0,
        2 => 60.0,
        <= 4 => 50.0,
        _ => 40.0,
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Path markup the board's view model writes ("M 0,0 L 40,0 ... Z") as a geometry to draw; nothing for null or bad text.</summary>
public sealed class GeometryTextConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } text)
            return null;
        try
        {
            var geometry = System.Windows.Media.Geometry.Parse(text);
            if (geometry.CanFreeze && !geometry.IsFrozen)
                geometry.Freeze();
            return geometry;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
