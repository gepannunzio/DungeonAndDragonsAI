using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Images;

public enum ImageKind
{
    Scene,
    Portrait,
}

/// <summary>A picture the DM asked for: what it shows, in English for the image model, and a short Spanish caption.</summary>
public sealed record ImageRequest(ImageKind Kind, string Prompt, string? Title = null)
{
    public const int MaxPromptLength = 1200;

    /// <summary>
    /// Names the picture on disk. The same request always gives the same key, so a picture made once is found again
    /// when the campaign is reopened, and its seed is the same if it is made again.
    /// </summary>
    public string Key
    {
        get
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Kind + "\n" + Prompt));
            return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
        }
    }

    /// <summary>A seed taken from the key, so a picture made again comes out the same.</summary>
    public int Seed => (int)(Convert.ToUInt32(Key[..8], 16) & 0x7FFFFFFF);

    public string Caption => Title ?? (Kind == ImageKind.Portrait ? "Retrato" : "Escena");
}

/// <summary>
/// The DM asks for a picture with a fenced <c>```image</c> block of JSON at the end of a reply. The block is taken out
/// of the narration, and the chat shows the picture under it.
/// </summary>
public static partial class ImageBlock
{
    /// <summary>More than this in one reply is the DM overdoing it; the rest are ignored.</summary>
    public const int MaxPerReply = 2;

    [GeneratedRegex(@"```[ \t]*image[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the pictures it asks for, in order.</summary>
    public static (string Narration, IReadOnlyList<ImageRequest> Requests) Extract(string text)
    {
        var requests = new List<ImageRequest>();
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            requests.AddRange(Parse(match.Groups["json"].Value));
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), requests.Take(MaxPerReply).ToList());
    }

    /// <summary>Reads one block: an object, a list, or {"images": [...]}. A bad block gives nothing, so it never breaks the chat.</summary>
    public static IReadOnlyList<ImageRequest> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            IEnumerable<JsonElement> items = root.ValueKind switch
            {
                JsonValueKind.Array => root.EnumerateArray().ToList(),
                JsonValueKind.Object when root.TryGetProperty("images", out var list) && list.ValueKind == JsonValueKind.Array => list.EnumerateArray().ToList(),
                JsonValueKind.Object => [root],
                _ => [],
            };
            return items.Select(Read).OfType<ImageRequest>().ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static ImageRequest? Read(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || Str(item, "prompt") is not { } prompt || string.IsNullOrWhiteSpace(prompt))
            return null;
        prompt = Regex.Replace(prompt.Trim(), @"\s+", " ");
        if (prompt.Length > ImageRequest.MaxPromptLength)
            prompt = prompt[..ImageRequest.MaxPromptLength];
        var kind = Str(item, "kind")?.Trim().ToLowerInvariant() is "portrait" or "retrato" ? ImageKind.Portrait : ImageKind.Scene;
        var title = Str(item, "title")?.Trim();
        return new ImageRequest(kind, prompt, string.IsNullOrEmpty(title) ? null : title);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
