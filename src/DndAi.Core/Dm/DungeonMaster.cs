using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;

namespace DndAi.Core.Dm;

public sealed record DmTurnResult(string Narration, DmStopReason StopReason, DmUsage Usage, string? Notice = null);

/// <summary>
/// The API engine. Runs one player turn against the model: sends the transcript, executes any tool calls,
/// and loops until the DM answers in text. The transcript is only ever appended to.
/// </summary>
public sealed class DungeonMaster : IDungeonMaster
{
    /// <summary>Upper bound on model calls per player turn, so a tool loop can never run away.</summary>
    public const int MaxModelCallsPerTurn = 8;

    public const string KickoffMessage =
        "[The player has opened a new campaign. Set the opening scene now: establish where the party is and what draws them in, " +
        "then ask the player to describe their character(s): name, race, class and a line of background. " +
        "Character sheets will be built in the app later, so keep it light for now.]";

    private readonly IDmModelClient _client;
    private readonly DmTools _tools;
    private readonly ICampaignStore _store;
    private readonly DmReference _reference;

    /// <param name="reference">Tells the DM about this campaign's notebook and the player's books, which <paramref name="tools"/> search.</param>
    public DungeonMaster(IDmModelClient client, DmTools tools, ICampaignStore store, DmReference? reference = null)
    {
        _reference = reference ?? DmReference.None;
        _client = client;
        _tools = tools;
        _store = store;
    }

    public Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default) =>
        Start(campaign, null, cancellationToken);

    public Task<DmTurnResult> StartCampaignLiveAsync(Campaign campaign, IProgress<string> live, CancellationToken cancellationToken = default) =>
        Start(campaign, live, cancellationToken);

    public Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default) =>
        Send(campaign, text, appNote, null, cancellationToken);

    public Task<DmTurnResult> SendPlayerMessageLiveAsync(Campaign campaign, string text, string? appNote, IProgress<string> live,
        CancellationToken cancellationToken = default) =>
        Send(campaign, text, appNote, live, cancellationToken);

    private Task<DmTurnResult> Start(Campaign campaign, IProgress<string>? live, CancellationToken cancellationToken)
    {
        if (campaign.HasStarted)
            throw new InvalidOperationException("The campaign has already started.");
        return RunTurnAsync(campaign, StoredMessage.UserText(KickoffMessage, hidden: true), live, cancellationToken);
    }

    private Task<DmTurnResult> Send(Campaign campaign, string text, string? appNote, IProgress<string>? live, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("The message is empty.", nameof(text));
        if (Blocked(text) is { } blocked)
            return Task.FromResult(blocked);
        return RunTurnAsync(campaign, StoredMessage.UserText(text.Trim(), appNote: appNote), live, cancellationToken);
    }

    private async Task<DmTurnResult> RunTurnAsync(Campaign campaign, StoredMessage playerMessage, IProgress<string>? live, CancellationToken cancellationToken)
    {
        // Work on a copy so a failed call (network, cancel) leaves the saved transcript untouched
        // and the player can simply resend.
        var working = new List<StoredMessage>(campaign.Transcript) { playerMessage };
        var turnStart = campaign.Transcript.Count;
        var usage = new DmUsage(0, 0, 0, 0);
        var narration = new List<string>();

        var systemPrompt = DmGuardrails.Apply(campaign.SystemPrompt, _reference.Describe(campaign, DmEngine.Api));
        for (var call = 0; call < MaxModelCallsPerTurn; call++)
        {
            var request = new DmModelRequest(systemPrompt, working, DmTools.Specs);
            // The narration shown live is what this turn said so far plus what this call is writing.
            var before = string.Join("\n\n", narration);
            var response = live is null
                ? await _client.SendAsync(request, cancellationToken)
                : await _client.SendLiveAsync(request, new Progress(text => live.Report(before.Length == 0 ? text : text.Length == 0 ? before : before + "\n\n" + text)),
                    cancellationToken);
            usage = Add(usage, response.Usage);

            if (response.StopReason == DmStopReason.Refusal)
            {
                // A refused response must not enter the history: the player rephrases instead.
                return new DmTurnResult("", DmStopReason.Refusal, usage,
                    "El DM no pudo responder a ese mensaje. Probá reformularlo." +
                    (string.IsNullOrWhiteSpace(response.RefusalExplanation) ? "" : $" ({response.RefusalExplanation})"));
            }

            var assistant = new StoredMessage { Role = MessageRole.Assistant, Blocks = response.Content };
            working.Add(assistant);
            if (assistant.DisplayText is { Length: > 0 } text)
                narration.Add(text);

            var toolUses = response.Content.Where(b => b.Kind == BlockKind.ToolUse).ToList();
            if (response.StopReason != DmStopReason.ToolUse || toolUses.Count == 0)
            {
                await CommitAsync(campaign, working, turnStart, cancellationToken);
                var notice = response.StopReason == DmStopReason.MaxTokens ? "La respuesta del DM se cortó por longitud." : null;
                return new DmTurnResult(string.Join("\n\n", narration), response.StopReason, usage, notice);
            }

            // Every tool_use gets exactly one tool_result, all in a single user message.
            var results = toolUses
                .Select(t =>
                {
                    var outcome = _tools.Execute(t.ToolName ?? "", t.ToolInput);
                    return StoredBlock.FromToolResult(t.ToolUseId!, outcome.Content, outcome.IsError);
                })
                .ToList();
            working.Add(new StoredMessage { Role = MessageRole.User, Blocks = results, Hidden = true });
        }

        // Too many tool rounds: keep what we have so the history stays valid (it ends with tool results,
        // which the next player message will follow in its own user turn).
        await CommitAsync(campaign, working, turnStart, cancellationToken);
        return new DmTurnResult(string.Join("\n\n", narration), DmStopReason.Other, usage,
            "El DM hizo demasiadas consultas seguidas. Escribí algo para que continúe.");
    }

    /// <summary>
    /// A message the input guard stops never reaches the model or the transcript, so it cannot steer
    /// later turns either. Shared by both engines.
    /// </summary>
    internal static DmTurnResult? Blocked(string text)
    {
        var verdict = PlayerInputGuard.Check(text.Trim());
        return verdict.Allowed ? null : new DmTurnResult("", DmStopReason.Refusal, new DmUsage(0, 0, 0, 0), verdict.Notice);
    }

    private async Task CommitAsync(Campaign campaign, List<StoredMessage> working, int turnStart, CancellationToken cancellationToken)
    {
        campaign.Transcript.AddRange(working.Skip(turnStart));
        await _store.SaveAsync(campaign, cancellationToken);
    }

    /// <summary>Reports synchronously, on the caller's thread: the chat's own progress object takes it to the screen.</summary>
    private sealed class Progress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    private static DmUsage Add(DmUsage a, DmUsage b) =>
        new(a.InputTokens + b.InputTokens, a.OutputTokens + b.OutputTokens, a.CacheReadTokens + b.CacheReadTokens, a.CacheWriteTokens + b.CacheWriteTokens);
}
