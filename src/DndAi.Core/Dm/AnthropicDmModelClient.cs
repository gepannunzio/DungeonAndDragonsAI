using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using DndAi.Core.Conversation;

namespace DndAi.Core.Dm;

/// <summary>Calls Claude through the official Anthropic SDK (beta Messages endpoint, for server-side fallbacks).</summary>
public sealed class AnthropicDmModelClient : IDmModelClient
{
    public const string DefaultModel = "claude-opus-5-5";

    /// <summary>Models offered in settings. Opus is the default; Sonnet and Haiku cost less per message.</summary>
    public static IReadOnlyList<string> AvailableModels { get; } = [DefaultModel, "claude-sonnet-5-5", "claude-haiku-5-5"];

    private const string FallbackBeta = "server-side-fallback-2026-07-01";

    private readonly AnthropicClient _client;
    private readonly string _model;

    public AnthropicDmModelClient(string apiKey, string model = DefaultModel)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ArgumentException("An Anthropic API key is required.", nameof(apiKey));
        _client = new AnthropicClient { ApiKey = apiKey };
        _model = model;
    }

    public Task<DmModelResponse> SendAsync(DmModelRequest request, CancellationToken cancellationToken = default) =>
        CallAsync(() => _client.Beta.Messages.Create(BuildParams(request, _model), cancellationToken));

    public async Task<DmModelResponse> SendLiveAsync(DmModelRequest request, IProgress<string> live, CancellationToken cancellationToken = default)
    {
        try
        {
            return await CallAsync(() => Observe(_client.Beta.Messages.CreateStreaming(BuildParams(request, _model), cancellationToken), live).Aggregate());
        }
        catch (Exception ex) when (ex is not DmModelException and not OperationCanceledException)
        {
            // Streaming is a nicety: if putting the streamed reply together fails, ask again for the whole one.
            live.Report("");
            return await SendAsync(request, cancellationToken);
        }
    }

    /// <summary>Passes the stream through, handing the text written so far to <paramref name="live"/>.</summary>
    private static async IAsyncEnumerable<BetaRawMessageStreamEvent> Observe(IAsyncEnumerable<BetaRawMessageStreamEvent> events, IProgress<string> live)
    {
        var text = new System.Text.StringBuilder();
        await foreach (var e in events)
        {
            if (e.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var written) && written.Text is { Length: > 0 } piece)
            {
                text.Append(piece);
                live.Report(text.ToString());
            }
            yield return e;
        }
    }

    private static async Task<DmModelResponse> CallAsync(Func<Task<BetaMessage>> call)
    {
        BetaMessage response;
        try
        {
            response = await call();
        }
        // Most specific first: the player sees a message they can act on.
        catch (AnthropicUnauthorizedException ex)
        {
            throw new DmModelException("La API key de Anthropic no es válida. Revisala en Configuración.", ex);
        }
        catch (AnthropicForbiddenException ex)
        {
            throw new DmModelException("Tu API key no tiene permiso para usar este modelo.", ex);
        }
        catch (AnthropicRateLimitException ex)
        {
            throw new DmModelException("Se alcanzó el límite de uso de la API. Esperá un momento y reintentá.", ex, retryable: true);
        }
        catch (Anthropic5xxException ex)
        {
            throw new DmModelException("El servicio de Claude tuvo un problema. Reintentá en unos segundos.", ex, retryable: true);
        }
        catch (AnthropicIOException ex)
        {
            throw new DmModelException("No hay conexión con el servicio de Claude. Revisá tu internet.", ex, retryable: true);
        }
        catch (AnthropicApiException ex)
        {
            throw new DmModelException($"Error de la API de Claude: {ex.Message}", ex);
        }
        return MapResponse(response);
    }

    internal static MessageCreateParams BuildParams(DmModelRequest request, string model)
    {
        // Haiku has no server-side fallback; Opus and Sonnet get the "default" routing.
        var parameters = new MessageCreateParams
        {
            Model = model,
            MaxTokens = 16000,
            Thinking = new BetaThinkingConfigAdaptive(),
            OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
            System = new List<BetaTextBlockParam>
            {
                // The system prompt is frozen per campaign, so it caches across every turn.
                new() { Text = request.SystemPrompt, CacheControl = new BetaCacheControlEphemeral() },
            },
            // Top-level auto-caching moves a breakpoint to the end of the transcript on each call.
            CacheControl = new BetaCacheControlEphemeral(),
            Tools = request.Tools.Select(ToTool).ToList(),
            Messages = ToMessages(request.Messages),
        };
        // Setting these to null would still send the field, so only add them when used.
        return model.StartsWith("claude-haiku", StringComparison.Ordinal)
            ? parameters
            : parameters with { Betas = [FallbackBeta], Fallbacks = new Default() };
    }

    private static BetaToolUnion ToTool(ToolSpec spec) => new BetaTool
    {
        Name = spec.Name,
        Description = spec.Description,
        InputSchema = new()
        {
            Properties = spec.Properties.ToDictionary(p => p.Key, p => p.Value),
            Required = spec.Required.ToList(),
        },
    };

    /// <summary>Converts the stored transcript to API messages, merging consecutive same-role messages.</summary>
    internal static List<BetaMessageParam> ToMessages(IReadOnlyList<StoredMessage> messages)
    {
        var result = new List<BetaMessageParam>();
        MessageRole? role = null;
        List<BetaContentBlockParam> blocks = [];

        void Flush()
        {
            if (role is null || blocks.Count == 0)
                return;
            result.Add(role == MessageRole.User
                ? new BetaUserMessageParam { Content = blocks }
                : new BetaAssistantMessageParam { Content = blocks });
            blocks = [];
        }

        foreach (var message in messages)
        {
            if (role != message.Role)
            {
                Flush();
                role = message.Role;
            }
            blocks.AddRange(message.Blocks.Select(ToParam));
        }
        Flush();
        return result;
    }

    internal static BetaContentBlockParam ToParam(StoredBlock block) => block.Kind switch
    {
        BlockKind.Text => new BetaTextBlockParam { Text = block.Text ?? "" },
        BlockKind.Thinking => new BetaThinkingBlockParam { Thinking = block.Thinking ?? "", Signature = block.Signature ?? "" },
        BlockKind.RedactedThinking => new BetaRedactedThinkingBlockParam { Data = block.Data ?? "" },
        BlockKind.ToolUse => new BetaToolUseBlockParam
        {
            ID = block.ToolUseId!,
            Name = block.ToolName!,
            Input = ToDictionary(block.ToolInput),
        },
        BlockKind.ToolResult => new BetaToolResultBlockParam
        {
            ToolUseID = block.ToolUseId!,
            Content = block.Text ?? "",
            IsError = block.IsError ? true : null,
        },
        BlockKind.Fallback => BetaFallbackBlockParam.FromRawUnchecked(ToDictionary(block.Raw)),
        _ => throw new ArgumentOutOfRangeException(nameof(block), block.Kind, "Unknown block kind."),
    };

    internal static DmModelResponse MapResponse(BetaMessage response)
    {
        var blocks = new List<StoredBlock>();
        foreach (var block in response.Content)
        {
            if (block.TryPickText(out var text))
                blocks.Add(StoredBlock.FromText(text.Text));
            else if (block.TryPickThinking(out var thinking))
                blocks.Add(new StoredBlock { Kind = BlockKind.Thinking, Thinking = thinking.Thinking, Signature = thinking.Signature });
            else if (block.TryPickRedactedThinking(out var redacted))
                blocks.Add(new StoredBlock { Kind = BlockKind.RedactedThinking, Data = redacted.Data });
            else if (block.TryPickToolUse(out var toolUse))
                blocks.Add(new StoredBlock
                {
                    Kind = BlockKind.ToolUse,
                    ToolUseId = toolUse.ID,
                    ToolName = toolUse.Name,
                    ToolInput = JsonSerializer.SerializeToElement(toolUse.Input),
                });
            else if (block.TryPickFallback(out var fallback))
                blocks.Add(new StoredBlock { Kind = BlockKind.Fallback, Raw = JsonSerializer.SerializeToElement(fallback.RawData) });
            // Server tool blocks are not used by the DM; anything else is dropped.
        }

        var stop = response.StopReason?.Raw() switch
        {
            "end_turn" or "stop_sequence" => DmStopReason.EndTurn,
            "tool_use" => DmStopReason.ToolUse,
            "max_tokens" => DmStopReason.MaxTokens,
            "refusal" => DmStopReason.Refusal,
            _ => DmStopReason.Other,
        };

        var usage = new DmUsage(
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            response.Usage.CacheReadInputTokens ?? 0,
            response.Usage.CacheCreationInputTokens ?? 0);

        return new DmModelResponse(blocks, stop, usage, response.StopDetails?.Explanation);
    }

    private static Dictionary<string, JsonElement> ToDictionary(JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Object } obj
            ? obj.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone())
            : [];
}
