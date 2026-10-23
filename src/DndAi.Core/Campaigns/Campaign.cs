using System.Text.Json.Serialization;
using DndAi.Core.Conversation;

namespace DndAi.Core.Campaigns;

public sealed class Campaign
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required CampaignSettings Settings { get; init; }

    /// <summary>
    /// The system prompt rendered when the campaign was created. It is stored rather than rebuilt so that
    /// app updates never change the prefix of an ongoing conversation (which would break prompt caching
    /// and invalidate replayed thinking blocks).
    /// </summary>
    public required string SystemPrompt { get; init; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<StoredMessage> Transcript { get; init; } = [];

    [JsonIgnore]
    public bool HasStarted => Transcript.Count > 0;
}

public sealed record CampaignSummary(Guid Id, string Name, DateTimeOffset UpdatedAt, int MessageCount);
