using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Images;

public enum ImageKind
{
    Scene,
    Portrait,

    /// <summary>The place of a fight seen from straight above, laid under the board's grid.</summary>
    Map,

    /// <summary>The land around, drawn like the party's map, with the journal's places pinned on it (<see cref="Story.RegionMap"/>).</summary>
    Region,
}

/// <summary>A picture the DM asked for: what it shows, in English for the image model, and a short Spanish caption.</summary>
public sealed record ImageRequest(ImageKind Kind, string Prompt, string? Title = null)
{
    public const int MaxPromptLength = 1200;

    /// <summary>Who a portrait shows ("Bram"). Scenes with that character use the portrait as a reference, so they look the same.</summary>
    public string? Name { get; init; }

    /// <summary>The named characters a scene shows, whose portraits it is drawn from.</summary>
    public IReadOnlyList<string> Characters { get; init; } = [];

    public bool Equals(ImageRequest? other) =>
        other is not null && Kind == other.Kind && Prompt == other.Prompt && Title == other.Title && Name == other.Name
        && Characters.SequenceEqual(other.Characters);

    public override int GetHashCode() => HashCode.Combine(Kind, Prompt, Title, Name, Characters.Count);

    /// <summary>
    /// Names the picture on disk. The same request always gives the same key, so a picture made once is found again
    /// when the campaign is reopened, and its seed is the same if it is made again.
    /// </summary>
    public string Key
    {
        get
        {
            // The characters change the picture, since their portraits go in; the caption and the name do not.
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Kind + "\n" + Prompt + (Characters.Count > 0 ? "\n" + string.Join("|", Characters) : "")));
            return Convert.ToHexString(hash, 0, 8).ToLowerInvariant();
        }
    }

    /// <summary>A seed taken from the key, so a picture made again comes out the same.</summary>
    public int Seed => (int)(Convert.ToUInt32(Key[..8], 16) & 0x7FFFFFFF);

    public string Caption => Title ?? Kind switch
    {
        ImageKind.Portrait => "Retrato",
        ImageKind.Map => "Mapa",
        ImageKind.Region => "Mapa de la región",
        _ => "Escena",
    };
}

/// <summary>
/// The DM asks for a picture with a fenced <c>```image</c> block of JSON at the end of a reply. The block is taken out
/// of the narration, and the chat shows the picture under it.
/// </summary>
public static partial class ImageBlock
{
    /// <summary>
    /// More than this in one reply is the DM overdoing it; the rest are ignored. It leaves room for the whole party's
    /// portraits at the start of a campaign.
    /// </summary>
    public const int MaxPerReply = 6;

    public const int MaxCharactersPerScene = 4;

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
        var kind = Str(item, "kind")?.Trim().ToLowerInvariant() switch
        {
            "portrait" or "retrato" => ImageKind.Portrait,
            "map" or "mapa" or "battlemap" => ImageKind.Map,
            "region" or "región" or "regional" or "world" => ImageKind.Region,
            _ => ImageKind.Scene,
        };
        var title = Str(item, "title")?.Trim();
        var name = Str(item, "name")?.Trim();
        var characters = kind == ImageKind.Scene && item.TryGetProperty("characters", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(c => c.ValueKind == JsonValueKind.String).Select(c => c.GetString()!.Trim()).Where(c => c.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxCharactersPerScene).ToList()
            : [];
        return new ImageRequest(kind, prompt, string.IsNullOrEmpty(title) ? null : title)
        {
            Name = kind == ImageKind.Portrait && !string.IsNullOrEmpty(name) ? name : null,
            Characters = characters,
        };
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
