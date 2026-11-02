using System.Text.Json;
using System.Text.Json.Serialization;

namespace DndAi.Core.Campaigns;

/// <summary>Stores each campaign as one JSON file in a folder (by default under %AppData%).</summary>
public sealed class JsonCampaignStore : ICampaignStore
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _directory;

    public JsonCampaignStore(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(_directory);
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "campaigns");

    public async Task SaveAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        campaign.UpdatedAt = DateTimeOffset.UtcNow;
        var path = PathFor(campaign.Id);
        var temp = path + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, campaign, JsonOptions, cancellationToken);
        }
        // Write-then-rename so a crash mid-save never leaves a half-written campaign.
        File.Move(temp, path, overwrite: true);
    }

    public async Task<Campaign?> LoadAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var path = PathFor(id);
        if (!File.Exists(path))
            return null;
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<Campaign>(stream, JsonOptions, cancellationToken);
    }

    public async Task<IReadOnlyList<CampaignSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        var summaries = new List<CampaignSummary>();
        foreach (var file in Directory.EnumerateFiles(_directory, "*.json"))
        {
            if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var id))
                continue;
            try
            {
                var campaign = await LoadAsync(id, cancellationToken);
                if (campaign is not null)
                    summaries.Add(new CampaignSummary(campaign.Id, campaign.Settings.Name, campaign.UpdatedAt, campaign.Transcript.Count + campaign.Table.Count));
            }
            catch (JsonException)
            {
                // A corrupt file should not hide every other campaign.
            }
        }
        return summaries.OrderByDescending(s => s.UpdatedAt).ToList();
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var path = PathFor(id);
        if (File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    private string PathFor(Guid id) => Path.Combine(_directory, $"{id}.json");
}
