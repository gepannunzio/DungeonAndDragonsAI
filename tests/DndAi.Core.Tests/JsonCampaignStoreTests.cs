using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;

namespace DndAi.Core.Tests;

public sealed class JsonCampaignStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dndai-tests-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Save_and_load_round_trips_every_block_kind()
    {
        var store = new JsonCampaignStore(_dir);
        var campaign = TestData.NewCampaign();
        campaign.Transcript.Add(StoredMessage.UserText("hola", hidden: true));
        campaign.Transcript.Add(new StoredMessage
        {
            Role = MessageRole.Assistant,
            Blocks =
            [
                new StoredBlock { Kind = BlockKind.Thinking, Thinking = "", Signature = "abc" },
                new StoredBlock { Kind = BlockKind.RedactedThinking, Data = "xyz" },
                new StoredBlock { Kind = BlockKind.ToolUse, ToolUseId = "t1", ToolName = "lookup_srd", ToolInput = JsonSerializer.SerializeToElement(new { query = "Orc" }) },
                new StoredBlock { Kind = BlockKind.Fallback, Raw = JsonSerializer.SerializeToElement(new { type = "fallback", from = new { model = "a" } }) },
                StoredBlock.FromText("Bienvenidos."),
            ],
        });
        campaign.Transcript.Add(new StoredMessage { Role = MessageRole.User, Blocks = [StoredBlock.FromToolResult("t1", "Orc stats", isError: true)] });

        await store.SaveAsync(campaign);
        var loaded = await store.LoadAsync(campaign.Id);

        Assert.NotNull(loaded);
        Assert.Equal(campaign.Settings, loaded.Settings);
        Assert.Equal("SYSTEM", loaded.SystemPrompt);
        Assert.True(loaded.Transcript[0].Hidden);
        var blocks = loaded.Transcript[1].Blocks;
        Assert.Equal("abc", blocks[0].Signature);
        Assert.Equal("xyz", blocks[1].Data);
        Assert.Equal("Orc", blocks[2].ToolInput!.Value.GetProperty("query").GetString());
        Assert.Equal("a", blocks[3].Raw!.Value.GetProperty("from").GetProperty("model").GetString());
        Assert.Equal("Bienvenidos.", loaded.Transcript[1].DisplayText);
        Assert.True(loaded.Transcript[2].Blocks[0].IsError);
    }

    [Fact]
    public async Task List_returns_newest_first_and_skips_corrupt_files()
    {
        var store = new JsonCampaignStore(_dir);
        var older = TestData.NewCampaign("Vieja");
        var newer = TestData.NewCampaign("Nueva");
        await store.SaveAsync(older);
        await Task.Delay(20);
        await store.SaveAsync(newer);
        await File.WriteAllTextAsync(Path.Combine(_dir, Guid.NewGuid() + ".json"), "{ not json");

        var list = await store.ListAsync();

        Assert.Equal(["Nueva", "Vieja"], list.Select(s => s.Name));
    }

    [Fact]
    public async Task Delete_removes_the_campaign()
    {
        var store = new JsonCampaignStore(_dir);
        var campaign = TestData.NewCampaign();
        await store.SaveAsync(campaign);

        await store.DeleteAsync(campaign.Id);

        Assert.Null(await store.LoadAsync(campaign.Id));
        Assert.Empty(await store.ListAsync());
    }

    [Fact]
    public async Task Save_leaves_no_temp_file_behind()
    {
        var store = new JsonCampaignStore(_dir);
        await store.SaveAsync(TestData.NewCampaign());

        Assert.Empty(Directory.GetFiles(_dir, "*.tmp"));
    }
}
