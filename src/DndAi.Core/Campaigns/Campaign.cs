using System.Text.Json.Serialization;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;

namespace DndAi.Core.Campaigns;

public sealed class Campaign
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Frozen once the campaign starts, except its name, which the player can change from the campaign list.</summary>
    public required CampaignSettings Settings { get; set; }

    /// <summary>
    /// The system prompt rendered when the campaign was created. It is stored rather than rebuilt so that
    /// app updates never change the prefix of an ongoing conversation (which would break prompt caching
    /// and invalidate replayed thinking blocks).
    /// </summary>
    public required string SystemPrompt { get; init; }

    /// <summary>Which engine runs this campaign. Campaigns saved before engines existed used the API.</summary>
    public DmEngine Engine { get; init; } = DmEngine.Api;

    /// <summary>
    /// The Claude Code session that holds the conversation, once the first turn succeeded.
    /// Only used by <see cref="DmEngine.ClaudeCode"/>; the transcript then keeps only the visible text.
    /// </summary>
    public Guid? ClaudeSessionId { get; set; }

    /// <summary>The characters made before the campaign started. Empty for campaigns saved before characters existed.</summary>
    public List<Character> Party { get; init; } = [];

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<StoredMessage> Transcript { get; init; } = [];

    /// <summary>
    /// What was said and rolled at a table a person runs (<see cref="DmKind.Human"/>), in order. Empty for Claude's campaigns,
    /// which keep their conversation in <see cref="Transcript"/>.
    /// </summary>
    public List<TableMessage> Table { get; init; } = [];

    /// <summary>
    /// At a table a person runs, the combat board as the DM left it, written like the DM's board block
    /// (<see cref="Combat.BoardBlock.Write"/>). Null outside combat.
    /// </summary>
    public string? Board { get; set; }

    /// <summary>Whether the players see <see cref="Board"/>; the DM sets it up alone first.</summary>
    public bool BoardShown { get; set; }

    /// <summary>
    /// At a table a person runs, the DM's own creatures: SRD ones they changed (a goblin boss with more hit points, another
    /// attack) or made up. They come first in the bestiary and a creature with an SRD name replaces it in this campaign.
    /// </summary>
    public List<Combat.Monster> Creatures { get; init; } = [];

    /// <summary>At a table a person runs, the maps the DM painted and kept to use again.</summary>
    public List<Combat.SavedMap> Maps { get; init; } = [];

    [JsonIgnore]
    public bool HasStarted => Transcript.Count > 0;

    /// <summary>A person runs this campaign and Claude only helps them.</summary>
    [JsonIgnore]
    public bool IsHumanDm => Settings.Dm == DmKind.Human;
}

public sealed record CampaignSummary(Guid Id, string Name, DateTimeOffset UpdatedAt, int MessageCount);
