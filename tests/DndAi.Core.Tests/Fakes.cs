using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;
using DndAi.Core.Rules;
using DndAi.Core.Settings;

namespace DndAi.Core.Tests;

internal sealed class FakeModelClient : IDmModelClient
{
    private readonly Queue<Func<DmModelRequest, DmModelResponse>> _responses = new();

    public List<DmModelRequest> Requests { get; } = [];

    public FakeModelClient Reply(string text) =>
        Then(_ => new DmModelResponse([StoredBlock.FromText(text)], DmStopReason.EndTurn, Usage));

    public FakeModelClient CallTool(string id, string name, object input) =>
        Then(_ => new DmModelResponse(
            [
                new StoredBlock { Kind = BlockKind.Thinking, Thinking = "", Signature = "sig-" + id },
                new StoredBlock { Kind = BlockKind.ToolUse, ToolUseId = id, ToolName = name, ToolInput = JsonSerializer.SerializeToElement(input) },
            ],
            DmStopReason.ToolUse, Usage));

    public FakeModelClient Refuse() =>
        Then(_ => new DmModelResponse([], DmStopReason.Refusal, Usage, "policy"));

    public FakeModelClient Fail(Exception ex) => Then(_ => throw ex);

    public FakeModelClient Then(Func<DmModelRequest, DmModelResponse> response)
    {
        _responses.Enqueue(response);
        return this;
    }

    public Task<DmModelResponse> SendAsync(DmModelRequest request, CancellationToken cancellationToken = default)
    {
        // Snapshot the messages: the DM keeps appending to its working list after the call.
        Requests.Add(request with { Messages = request.Messages.ToList() });
        if (_responses.Count == 0)
            throw new InvalidOperationException("No fake response queued.");
        return Task.FromResult(_responses.Dequeue()(request));
    }

    public static readonly DmUsage Usage = new(10, 5, 0, 0);
}

internal sealed class InMemoryCampaignStore : ICampaignStore
{
    public Dictionary<Guid, string> Saved { get; } = [];

    public int SaveCount { get; private set; }

    public Task SaveAsync(Campaign campaign, CancellationToken cancellationToken = default)
    {
        SaveCount++;
        Saved[campaign.Id] = JsonSerializer.Serialize(campaign, JsonCampaignStore.JsonOptions);
        return Task.CompletedTask;
    }

    public Task<Campaign?> LoadAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Saved.TryGetValue(id, out var json) ? JsonSerializer.Deserialize<Campaign>(json, JsonCampaignStore.JsonOptions) : null);

    public async Task<IReadOnlyList<CampaignSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        var list = new List<CampaignSummary>();
        foreach (var id in Saved.Keys)
        {
            var c = (await LoadAsync(id))!;
            list.Add(new CampaignSummary(c.Id, c.Settings.Name, c.UpdatedAt, c.Transcript.Count));
        }
        return list;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        Saved.Remove(id);
        return Task.CompletedTask;
    }
}

internal sealed class FakeDmFactory(Func<IDungeonMaster?> create) : IDungeonMasterFactory
{
    public DmAvailability Create(Campaign campaign) =>
        create() is { } dm ? DmAvailability.Ready(dm) : DmAvailability.Unavailable("Falta la API key de prueba.");
}

/// <summary>Records each CLI call and answers from a queue.</summary>
internal sealed class FakeCliRunner : IClaudeCliRunner
{
    private readonly Queue<Func<ClaudeCliRequest, ClaudeCliResult>> _results = new();

    public List<ClaudeCliRequest> Requests { get; } = [];

    public FakeCliRunner Reply(string text, string sessionId = "s") =>
        Then(_ => new ClaudeCliResult(0, JsonSerializer.Serialize(new
        {
            type = "result", subtype = "success", is_error = false, result = text, session_id = sessionId,
            usage = new { input_tokens = 3, output_tokens = 7, cache_read_input_tokens = 100, cache_creation_input_tokens = 50 },
        }), ""));

    public FakeCliRunner Fail(int exitCode, string stdout, string stderr = "") => Then(_ => new ClaudeCliResult(exitCode, stdout, stderr));

    public FakeCliRunner Then(Func<ClaudeCliRequest, ClaudeCliResult> result)
    {
        _results.Enqueue(result);
        return this;
    }

    public Task<ClaudeCliResult> RunAsync(ClaudeCliRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(_results.Dequeue()(request));
    }
}

internal sealed class InMemorySettingsStore : ISettingsStore
{
    public AppSettings Current { get; set; } = new();

    public AppSettings Load() => Current;

    public void Save(AppSettings settings) => Current = settings;
}

/// <summary>Reversible stand-in for DPAPI.</summary>
internal sealed class ReverseProtector : ISecretProtector
{
    public string Protect(string plainText) => "enc:" + new string(plainText.Reverse().ToArray());

    public string Unprotect(string protectedText) =>
        protectedText.StartsWith("enc:") ? new string(protectedText[4..].Reverse().ToArray()) : throw new FormatException("not ours");
}

internal static class TestData
{
    public static GameContent Content => GameContent.Load();

    public static Campaign NewCampaign(string name = "La cripta") => new()
    {
        Settings = new CampaignSettings { Name = name },
        SystemPrompt = "SYSTEM",
    };

    public static DungeonMaster Dm(FakeModelClient client, ICampaignStore store) =>
        new(client, new DmTools(new SrdIndex(Content.SrdChapters)), store);
}

/// <summary>Hands out a generator that returns the queued characters, or reports a problem when none is set.</summary>
public sealed class FakeGenerators : ICharacterGeneratorFactory, ICharacterGenerator
{
    private readonly Queue<Func<CharacterRequest, Character>> _replies = new();

    public string? Problem { get; set; }

    public List<CharacterRequest> Requests { get; } = [];

    public FakeGenerators Returns(Func<CharacterRequest, Character> reply)
    {
        _replies.Enqueue(reply);
        return this;
    }

    public FakeGenerators Throws(Exception ex) => Returns(_ => throw ex);

    public GeneratorAvailability CreateGenerator() => Problem is null ? new(this, null) : new(null, Problem);

    public Task<Character> GenerateAsync(CharacterRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(_replies.Dequeue()(request));
    }

    private readonly Queue<Func<GearRequest, GearSuggestion>> _gear = new();

    public List<GearRequest> GearRequests { get; } = [];

    public FakeGenerators SuggestsGear(Func<GearRequest, GearSuggestion> reply)
    {
        _gear.Enqueue(reply);
        return this;
    }

    public Task<GearSuggestion> SuggestGearAsync(GearRequest request, CancellationToken cancellationToken = default)
    {
        GearRequests.Add(request);
        return Task.FromResult(_gear.Dequeue()(request));
    }
}
