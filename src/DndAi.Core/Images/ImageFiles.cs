using System.Text;
using System.Text.RegularExpressions;
using DndAi.Core.Characters;

namespace DndAi.Core.Images;

/// <summary>Why a picture someone brought could not be used, in Spanish.</summary>
public sealed class ImageImportException(string message) : Exception(message);

/// <summary>
/// Pictures people bring from their own PC: their own portrait for a character, or a picture for the chat. They are kept in
/// the campaign's pictures folder (<see cref="ViewModels.ImageStudio.Folder"/>) next to the ones Claude draws, as PNG or JPEG
/// only (checked by their first bytes, never by the name), so the same «image» piece op can send them to joined players.
/// </summary>
public static partial class ImageFiles
{
    /// <summary>A picture someone brings: big enough for a good photo, small enough to send in pieces over the room server.</summary>
    public const int MaxBytes = 3_000_000;

    /// <summary>Own portraits: "propio-lira-de-vado.png". The part after "propio-" comes from the character's name.</summary>
    public const string OwnPortraitPrefix = "propio-";

    /// <summary>Pictures brought for the chat: "subido-1a2b3c4d.jpg".</summary>
    public const string UploadPrefix = "subido-";

    /// <summary>A picture's file name as the app saves them, Claude's or brought: letters, digits, "-" and "_", then .png or .jpg.</summary>
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,80}\.(png|jpg)$")]
    public static partial Regex FileName();

    /// <summary>".png" or ".jpg" by the file's first bytes, or null when it is neither.</summary>
    public static string? ExtensionOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
            return ".png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";
        return null;
    }

    /// <summary>Checks a brought picture: not empty, not too big, PNG or JPEG. Returns its extension.</summary>
    public static string Check(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
            throw new ImageImportException("La imagen está vacía.");
        if (bytes.Length > MaxBytes)
            throw new ImageImportException($"La imagen es muy grande (máximo {MaxBytes / 1_000_000} MB). Probá con una más chica.");
        return ExtensionOf(bytes) ?? throw new ImageImportException("Solo se pueden usar imágenes PNG o JPG.");
    }

    /// <summary>A picture bigger than this is made smaller first, when the app can (<see cref="Shrink"/>).</summary>
    public const int ShrinkAbove = 500_000;

    /// <summary>
    /// Makes a big picture smaller (a JPEG of at most about 1024 pixels), set by the Windows app; null or a failure keeps
    /// the picture as it is. Less to send through the room server, and enough for a portrait or the chat.
    /// </summary>
    public static Func<string, byte[]?>? Shrink { get; set; }

    /// <summary>Reads a picture from this PC, checked, made smaller when it is big.</summary>
    public static byte[] Read(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
                throw new ImageImportException("No encuentro esa imagen.");
            if (info.Length > ShrinkAbove && TryShrink(path) is { } smaller)
                return smaller;
            if (info.Length > MaxBytes)
                throw new ImageImportException($"La imagen es muy grande (máximo {MaxBytes / 1_000_000} MB). Probá con una más chica.");
            var bytes = File.ReadAllBytes(path);
            Check(bytes);
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ImageImportException($"No pude leer la imagen: {ex.Message}");
        }
    }

    /// <summary>A picture's width and height in pixels, from the start of a PNG or JPEG file; null when it does not say.</summary>
    public static (int Width, int Height)? Dimensions(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var head = new byte[(int)Math.Min(file.Length, 512 * 1024)];
            file.ReadExactly(head);
            return Dimensions(head);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The same from the file's first bytes: a PNG's header, or a JPEG's frame marker.</summary>
    public static (int Width, int Height)? Dimensions(ReadOnlySpan<byte> bytes)
    {
        static int Big(ReadOnlySpan<byte> b, int at, int length)
        {
            var value = 0;
            for (var i = 0; i < length; i++)
                value = (value << 8) | b[at + i];
            return value;
        }
        (int, int)? Valid(int width, int height) => width is > 0 and <= 30000 && height is > 0 and <= 30000 ? (width, height) : null;
        switch (ExtensionOf(bytes))
        {
            case ".png" when bytes.Length >= 24:
                return Valid(Big(bytes, 16, 4), Big(bytes, 20, 4));
            case ".jpg":
                var at = 2;
                while (at + 9 < bytes.Length)
                {
                    if (bytes[at] != 0xFF)
                        return null;
                    var marker = bytes[at + 1];
                    if (marker == 0xFF)
                    {
                        at++;
                        continue;
                    }
                    // A frame header (SOF0 to SOF15, but not DHT, JPG or DAC) says the size.
                    if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                        return Valid(Big(bytes, at + 7, 2), Big(bytes, at + 5, 2));
                    if (marker is 0xD8 or 0x01 or (>= 0xD0 and <= 0xD7))
                    {
                        at += 2;
                        continue;
                    }
                    at += 2 + Big(bytes, at + 2, 2);
                }
                return null;
            default:
                return null;
        }
    }

    private static byte[]? TryShrink(string path)
    {
        try
        {
            if (Shrink?.Invoke(path) is not { Length: > 0 } smaller || ExtensionOf(smaller) is null || smaller.Length > MaxBytes)
                return null;
            return smaller;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>The file a character's own portrait goes in, without the extension: "propio-lira-de-vado".</summary>
    public static string OwnPortraitStem(string name)
    {
        var sb = new StringBuilder();
        foreach (var c in Weapons.Normalize(name.Trim()))
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
                sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        if (slug.Length > 60)
            slug = slug[..60].Trim('-');
        return OwnPortraitPrefix + (slug.Length > 0 ? slug : "personaje");
    }

    /// <summary>The character's own portrait in this folder, or null.</summary>
    public static string? FindOwnPortrait(string folder, string name)
    {
        var stem = OwnPortraitStem(name);
        foreach (var ext in new[] { ".png", ".jpg" })
        {
            var path = Path.Combine(folder, stem + ext);
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    /// <summary>Keeps a character's own portrait (replacing the one before). Returns the file's name.</summary>
    public static string SaveOwnPortrait(string folder, string name, byte[] bytes)
    {
        var ext = Check(bytes);
        var stem = OwnPortraitStem(name);
        Write(folder, stem + ext, bytes);
        // A portrait of the other kind would win the search; it is the old one.
        var other = Path.Combine(folder, stem + (ext == ".png" ? ".jpg" : ".png"));
        try
        {
            File.Delete(other);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return stem + ext;
    }

    /// <summary>Takes a character's or creature's own portrait away (either kind of file).</summary>
    public static void RemoveOwnPortrait(string folder, string name)
    {
        var stem = OwnPortraitStem(name);
        foreach (var ext in new[] { ".png", ".jpg" })
        {
            try
            {
                File.Delete(Path.Combine(folder, stem + ext));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
            {
            }
        }
    }

    /// <summary>Keeps a picture brought for the chat under a new name. Returns the file's name.</summary>
    public static string SaveUpload(string folder, byte[] bytes)
    {
        var ext = Check(bytes);
        var name = UploadPrefix + Guid.NewGuid().ToString("N")[..12] + ext;
        Write(folder, name, bytes);
        return name;
    }

    private static void Write(string folder, string fileName, byte[] bytes)
    {
        var part = "";
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, fileName);
            part = PartOf(path);
            File.WriteAllBytes(part, bytes);
            Replace(part, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(part);
            throw new ImageImportException($"No pude guardar la imagen: {ex.Message}");
        }
    }

    /// <summary>A file of its own to write a picture to before it takes its place, so two writers never share one.</summary>
    public static string PartOf(string path) => $"{path}.{Guid.NewGuid().ToString("N")[..8]}.part";

    /// <summary>How many times <see cref="Replace"/> tries, and how long it waits between tries.</summary>
    public const int ReplaceTries = 5;

    public static readonly TimeSpan ReplacePause = TimeSpan.FromMilliseconds(40);

    /// <summary>
    /// Puts a written file in a picture's place in one step. Windows refuses to replace a file someone is reading at that
    /// moment (the screen drawing it, a player's app bringing it), so it tries again a few times before giving up.
    /// </summary>
    public static void Replace(string part, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(part, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < ReplaceTries && File.Exists(part))
            {
                Thread.Sleep(ReplacePause);
            }
        }
    }

    /// <summary>Takes a half-written file away; nothing happens when it cannot.</summary>
    public static void TryDelete(string path)
    {
        if (path.Length == 0)
            return;
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
