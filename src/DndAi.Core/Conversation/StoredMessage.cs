using System.Text.Json;
using System.Text.Json.Serialization;

namespace DndAi.Core.Conversation;

public enum MessageRole
{
    User,
    Assistant,
}

public enum BlockKind
{
    Text,
    Thinking,
    RedactedThinking,
    ToolUse,
    ToolResult,
    /// <summary>A server-side fallback marker. Kept verbatim so the history replays unchanged.</summary>
    Fallback,
}

/// <summary>
/// One content block of a message, in a provider-neutral shape we can persist.
/// Assistant blocks are replayed to the API exactly as received (thinking signatures included),
/// so the history stays append-only.
/// </summary>
public sealed record StoredBlock
{
    public required BlockKind Kind { get; init; }

    public string? Text { get; init; }

    public string? Thinking { get; init; }

    public string? Signature { get; init; }

    /// <summary>Opaque data of a redacted thinking block.</summary>
    public string? Data { get; init; }

    public string? ToolUseId { get; init; }

    public string? ToolName { get; init; }

    public JsonElement? ToolInput { get; init; }

    public bool IsError { get; init; }

    /// <summary>Raw JSON of blocks we only round-trip (fallback markers).</summary>
    public JsonElement? Raw { get; init; }

    public static StoredBlock FromText(string text) => new() { Kind = BlockKind.Text, Text = text };

    public static StoredBlock FromToolResult(string toolUseId, string content, bool isError = false) =>
        new() { Kind = BlockKind.ToolResult, ToolUseId = toolUseId, Text = content, IsError = isError };
}

public sealed record StoredMessage
{
    public required MessageRole Role { get; init; }

    public required IReadOnlyList<StoredBlock> Blocks { get; init; }

    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Messages the app sends on the player's behalf (campaign kickoff, tool results) are not shown in the chat.</summary>
    public bool Hidden { get; init; }

    /// <summary>The text a person reads: the text blocks joined, without thinking or tool traffic.</summary>
    [JsonIgnore]
    public string DisplayText =>
        string.Join("\n\n", Blocks.Where(b => b.Kind == BlockKind.Text && !string.IsNullOrWhiteSpace(b.Text)).Select(b => b.Text!.Trim()));

    public static StoredMessage UserText(string text, bool hidden = false) =>
        new() { Role = MessageRole.User, Blocks = [StoredBlock.FromText(text)], Hidden = hidden };
}
