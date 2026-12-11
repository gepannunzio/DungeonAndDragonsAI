using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using DndAi.Core.Notebook;

namespace DndAi.Core.Campaigns;

/// <summary>Something wrong with a campaign file being shared; the message is for the player, in Spanish.</summary>
public sealed class CampaignArchiveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What a campaign file brings: the campaign, its pictures and the DM's notebook.</summary>
public sealed record CampaignPackage(Campaign Campaign, IReadOnlyDictionary<string, byte[]> Images, IReadOnlyDictionary<NotebookSection, string> Notebook);

/// <summary>
/// A campaign packed in one file to share with friends (".dndai", a zip): the campaign as saved, the pictures of its folder and
/// the DM's notebook. The player's own notes never go (they are personal), nor the Claude Code session, which lives on this PC.
/// Reading is strict: only the known entries, with size limits, so a file someone sent cannot write anywhere else.
/// </summary>
public static partial class CampaignArchive
{
    public const string Extension = ".dndai";
    public const int FormatVersion = 1;

    private const string ManifestEntry = "dndai.json";
    private const string CampaignEntry = "campania.json";
    private const string ImagesPrefix = "imagenes/";
    private const string NotebookPrefix = "cuaderno/";

    public const long MaxCampaignBytes = 64L * 1024 * 1024;
    public const long MaxImageBytes = 32L * 1024 * 1024;
    public const long MaxNotebookBytes = 4L * 1024 * 1024;
    public const long MaxTotalBytes = 1024L * 1024 * 1024;
    public const int MaxEntries = 4000;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,119}\.(png|jpg|jpeg|webp|gif)$", RegexOptions.IgnoreCase)]
    private static partial Regex ImageName();

    /// <summary>Whether a file of a campaign's picture folder travels with it.</summary>
    public static bool IsImageName(string name) => ImageName().IsMatch(name) && !name.Contains("..", StringComparison.Ordinal);

    /// <summary>Writes the campaign, its pictures and its notebook to <paramref name="output"/>.</summary>
    public static async Task WriteAsync(Campaign campaign, string? imageFolder, IReadOnlyDictionary<NotebookSection, string>? notebook,
        Stream output, CancellationToken cancellationToken = default)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        await WriteJsonAsync(zip, ManifestEntry, new JsonObject
        {
            ["app"] = "DndAi",
            ["format"] = FormatVersion,
            ["name"] = campaign.Settings.Name,
            ["exportedAt"] = DateTimeOffset.UtcNow.ToString("O"),
        }, cancellationToken);

        // The session id belongs to this PC's Claude Code; the copy starts its own.
        var node = JsonSerializer.SerializeToNode(campaign, JsonCampaignStore.JsonOptions)!.AsObject();
        node.Remove(nameof(Campaign.ClaudeSessionId));
        await WriteJsonAsync(zip, CampaignEntry, node, cancellationToken);

        if (imageFolder is not null && Directory.Exists(imageFolder))
        {
            foreach (var file in Directory.EnumerateFiles(imageFolder).OrderBy(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (!IsImageName(name) || new FileInfo(file).Length > MaxImageBytes)
                    continue;
                var entry = zip.CreateEntry(ImagesPrefix + name, CompressionLevel.NoCompression);
                await using var target = entry.Open();
                await using var source = File.OpenRead(file);
                await source.CopyToAsync(target, cancellationToken);
            }
        }

        foreach (var (section, text) in notebook ?? new Dictionary<NotebookSection, string>())
        {
            if (string.IsNullOrWhiteSpace(text))
                continue;
            var entry = zip.CreateEntry(NotebookPrefix + NotebookSections.FileName(section), CompressionLevel.Optimal);
            await using var stream = entry.Open();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(text.AsMemory(), cancellationToken);
        }
    }

    /// <summary>
    /// Reads a campaign file. The campaign comes back with a new id (so it never replaces one of this PC) and no Claude Code session.
    /// With <paramref name="fromTheStart"/> it comes back unplayed: same world, party and plan, no conversation, table, board,
    /// state or sessions.
    /// </summary>
    public static async Task<CampaignPackage> ReadAsync(Stream input, bool fromTheStart = false, CancellationToken cancellationToken = default)
    {
        ZipArchive zip;
        try
        {
            zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (InvalidDataException ex)
        {
            throw new CampaignArchiveException("El archivo no es una campaña exportada (no se pudo abrir).", ex);
        }
        using (zip)
        {
            if (zip.Entries.Count > MaxEntries)
                throw new CampaignArchiveException("El archivo tiene demasiadas cosas adentro para ser una campaña.");

            var manifest = await ReadJsonAsync(zip, ManifestEntry, 64 * 1024, cancellationToken)
                ?? throw new CampaignArchiveException("El archivo no es una campaña exportada de la app.");
            if (manifest["app"]?.GetValue<string>() != "DndAi")
                throw new CampaignArchiveException("El archivo no es una campaña exportada de la app.");
            if (manifest["format"]?.GetValue<int>() is not { } format || format > FormatVersion)
                throw new CampaignArchiveException("La campaña se exportó con una versión más nueva de la app. Actualizá la app y probá de nuevo.");

            var node = await ReadJsonAsync(zip, CampaignEntry, MaxCampaignBytes, cancellationToken)
                ?? throw new CampaignArchiveException("Al archivo le falta la campaña.");
            node["Id"] = Guid.NewGuid().ToString();
            node.Remove(nameof(Campaign.ClaudeSessionId));
            Campaign campaign;
            try
            {
                campaign = node.Deserialize<Campaign>(JsonCampaignStore.JsonOptions)
                    ?? throw new CampaignArchiveException("La campaña del archivo está vacía.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
            {
                throw new CampaignArchiveException("No pude leer la campaña del archivo: está dañada o es de otra app.", ex);
            }
            if (campaign.Settings is null || string.IsNullOrWhiteSpace(campaign.Settings.Name))
                throw new CampaignArchiveException("La campaña del archivo no tiene nombre.");
            if (fromTheStart)
                campaign = Unplayed(campaign);

            var images = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            var notebook = new Dictionary<NotebookSection, string>();
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                total += entry.Length;
                if (total > MaxTotalBytes)
                    throw new CampaignArchiveException("El archivo es demasiado grande para ser una campaña.");
                if (entry.FullName.StartsWith(ImagesPrefix, StringComparison.Ordinal))
                {
                    var name = entry.FullName[ImagesPrefix.Length..];
                    if (IsImageName(name) && entry.Length <= MaxImageBytes)
                        images[name] = await ReadBytesAsync(entry, MaxImageBytes, cancellationToken);
                }
                else if (entry.FullName.StartsWith(NotebookPrefix, StringComparison.Ordinal))
                {
                    var name = entry.FullName[NotebookPrefix.Length..];
                    var section = Enum.GetValues<NotebookSection>().Cast<NotebookSection?>()
                        .FirstOrDefault(s => NotebookSections.FileName(s!.Value) == name);
                    if (section is not { } known || entry.Length > MaxNotebookBytes)
                        continue;
                    // From the start, the notebook keeps the plan but not how far the game went.
                    if (fromTheStart && known is NotebookSection.State or NotebookSection.Sessions)
                        continue;
                    notebook[known] = System.Text.Encoding.UTF8.GetString(await ReadBytesAsync(entry, MaxNotebookBytes, cancellationToken));
                }
            }
            return new CampaignPackage(campaign, images, notebook);
        }
    }

    /// <summary>The same campaign before anyone played it: what was made at creation stays, everything that happened goes.</summary>
    private static Campaign Unplayed(Campaign played) => new()
    {
        Id = played.Id,
        Settings = played.Settings,
        SystemPrompt = played.SystemPrompt,
        Engine = played.Engine,
        Party = played.Party,
        Creatures = played.Creatures,
        Maps = played.Maps,
        // The DM's region map is part of the preparation; nobody has found any of its places yet.
        Region = played.Region is { } region
            ? region with { Shown = false, Places = region.Places.Select(p => p with { Known = false }).ToList() }
            : null,
    };

    /// <summary>A name for the imported campaign that no campaign of the list has yet.</summary>
    public static string FreeName(string name, IEnumerable<string> taken)
    {
        var names = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(name))
            return name;
        for (var i = 1; ; i++)
        {
            var suffix = i == 1 ? " (importada)" : $" (importada {i})";
            var candidate = (name.Length + suffix.Length > 80 ? name[..(80 - suffix.Length)].TrimEnd() : name) + suffix;
            if (!names.Contains(candidate))
                return candidate;
        }
    }

    private static async Task WriteJsonAsync(ZipArchive zip, string name, JsonNode node, CancellationToken cancellationToken)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        await using var stream = entry.Open();
        await JsonSerializer.SerializeAsync(stream, node, JsonCampaignStore.JsonOptions, cancellationToken);
    }

    private static async Task<JsonObject?> ReadJsonAsync(ZipArchive zip, string name, long max, CancellationToken cancellationToken)
    {
        if (zip.GetEntry(name) is not { } entry)
            return null;
        if (entry.Length > max)
            throw new CampaignArchiveException("La campaña del archivo es demasiado grande.");
        try
        {
            return JsonNode.Parse(await ReadBytesAsync(entry, max, cancellationToken)) as JsonObject;
        }
        catch (JsonException ex)
        {
            throw new CampaignArchiveException("No pude leer la campaña del archivo: está dañada o es de otra app.", ex);
        }
    }

    // Reads at most max bytes, whatever the entry's header claims.
    private static async Task<byte[]> ReadBytesAsync(ZipArchiveEntry entry, long max, CancellationToken cancellationToken)
    {
        await using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > max)
                throw new CampaignArchiveException("El archivo tiene algo demasiado grande adentro.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
