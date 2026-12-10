using System.Text.Json;
using DndAi.Core.Conversation;

namespace DndAi.Core.Dm;

/// <summary>A tool the DM model can call, described with a JSON schema.</summary>
public sealed record ToolSpec(string Name, string Description, IReadOnlyDictionary<string, JsonElement> Properties, IReadOnlyList<string> Required);

public sealed record DmModelRequest(string SystemPrompt, IReadOnlyList<StoredMessage> Messages, IReadOnlyList<ToolSpec> Tools);

public enum DmStopReason
{
    EndTurn,
    ToolUse,
    MaxTokens,
    Refusal,
    Other,
}

public sealed record DmUsage(long InputTokens, long OutputTokens, long CacheReadTokens, long CacheWriteTokens);

public sealed record DmModelResponse(IReadOnlyList<StoredBlock> Content, DmStopReason StopReason, DmUsage Usage, string? RefusalExplanation = null);

/// <summary>The one call the DM makes to a language model. Kept narrow so the DM loop can be tested without the network.</summary>
public interface IDmModelClient
{
    Task<DmModelResponse> SendAsync(DmModelRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="SendAsync"/>, handing the text of the reply to <paramref name="live"/> while it is written (whole each time).
    /// A client that cannot stream answers at the end.
    /// </summary>
    Task<DmModelResponse> SendLiveAsync(DmModelRequest request, IProgress<string> live, CancellationToken cancellationToken = default) =>
        SendAsync(request, cancellationToken);
}
