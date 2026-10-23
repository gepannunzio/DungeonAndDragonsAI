using System.Text.Json;
using Anthropic.Models.Beta.Messages;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;

namespace DndAi.Core.Tests;

/// <summary>Checks the request we build and the response mapping, without calling the API.</summary>
public class AnthropicDmModelClientTests
{
    private static JsonElement Body(MessageCreateParams p)
    {
        // The params' ToString renders the HTTP request, including the JSON body.
        using var doc = JsonDocument.Parse(p.ToString());
        return doc.RootElement.GetProperty("BodyData").Clone();
    }

    private static DmModelRequest Request(params StoredMessage[] messages) => new("SYS", messages, DmTools.Specs);

    [Fact]
    public void Request_uses_adaptive_thinking_caching_tools_and_fallbacks()
    {
        var body = Body(AnthropicDmModelClient.BuildParams(Request(StoredMessage.UserText("hola")), "claude-opus-5-5"));

        Assert.Equal("claude-opus-5-5", body.GetProperty("model").GetString());
        Assert.Equal("adaptive", body.GetProperty("thinking").GetProperty("type").GetString());
        Assert.Equal("medium", body.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("default", body.GetProperty("fallbacks").GetString());
        Assert.Equal("ephemeral", body.GetProperty("system")[0].GetProperty("cache_control").GetProperty("type").GetString());
        Assert.Equal("ephemeral", body.GetProperty("cache_control").GetProperty("type").GetString());
        Assert.Equal(DmTools.LookupSrd, body.GetProperty("tools")[0].GetProperty("name").GetString());
        Assert.False(body.TryGetProperty("temperature", out _));
    }

    [Fact]
    public void Fallbacks_send_their_beta_header()
    {
        var p = AnthropicDmModelClient.BuildParams(Request(StoredMessage.UserText("hola")), "claude-sonnet-5-5");

        Assert.Contains("server-side-fallback-2026-07-01", p.ToString());
        Assert.False(Body(p).TryGetProperty("betas", out _));
    }

    [Fact]
    public void Haiku_requests_have_no_fallbacks()
    {
        var body = Body(AnthropicDmModelClient.BuildParams(Request(StoredMessage.UserText("hola")), "claude-haiku-5-5"));

        Assert.False(body.TryGetProperty("fallbacks", out _));
    }

    [Fact]
    public void Consecutive_messages_with_the_same_role_are_merged()
    {
        var messages = AnthropicDmModelClient.ToMessages(
        [
            new StoredMessage { Role = MessageRole.User, Blocks = [StoredBlock.FromToolResult("t1", "res")] },
            StoredMessage.UserText("sigo"),
            new StoredMessage { Role = MessageRole.Assistant, Blocks = [StoredBlock.FromText("ok")] },
        ]);

        Assert.Equal(2, messages.Count);
    }

    [Fact]
    public void Assistant_blocks_replay_with_signatures_and_tool_input_intact()
    {
        var body = Body(AnthropicDmModelClient.BuildParams(Request(
            StoredMessage.UserText("hola"),
            new StoredMessage
            {
                Role = MessageRole.Assistant,
                Blocks =
                [
                    new StoredBlock { Kind = BlockKind.Thinking, Thinking = "", Signature = "sig" },
                    new StoredBlock { Kind = BlockKind.ToolUse, ToolUseId = "t1", ToolName = "lookup_srd", ToolInput = JsonSerializer.SerializeToElement(new { query = "Orc" }) },
                ],
            },
            new StoredMessage { Role = MessageRole.User, Blocks = [StoredBlock.FromToolResult("t1", "stats", isError: true)] }), "claude-opus-5-5"));

        var assistant = body.GetProperty("messages")[1];
        Assert.Equal("assistant", assistant.GetProperty("role").GetString());
        Assert.Equal("sig", assistant.GetProperty("content")[0].GetProperty("signature").GetString());
        var toolUse = assistant.GetProperty("content")[1];
        Assert.Equal("tool_use", toolUse.GetProperty("type").GetString());
        Assert.Equal("Orc", toolUse.GetProperty("input").GetProperty("query").GetString());
        var result = body.GetProperty("messages")[2].GetProperty("content")[0];
        Assert.Equal("tool_result", result.GetProperty("type").GetString());
        Assert.Equal("t1", result.GetProperty("tool_use_id").GetString());
        Assert.True(result.GetProperty("is_error").GetBoolean());
    }

    [Fact]
    public void Response_mapping_keeps_text_thinking_and_tool_calls()
    {
        var response = BetaMessage.FromRawUnchecked(Parse("""
        {
          "id": "msg_1", "type": "message", "role": "assistant", "model": "claude-opus-5-5",
          "content": [
            { "type": "thinking", "thinking": "", "signature": "s1" },
            { "type": "text", "text": "Hola" },
            { "type": "tool_use", "id": "t1", "name": "lookup_srd", "input": { "query": "Orc" } }
          ],
          "stop_reason": "tool_use", "stop_sequence": null,
          "usage": { "input_tokens": 100, "output_tokens": 20, "cache_read_input_tokens": 80, "cache_creation_input_tokens": 0 }
        }
        """));

        var mapped = AnthropicDmModelClient.MapResponse(response);

        Assert.Equal(DmStopReason.ToolUse, mapped.StopReason);
        Assert.Equal([BlockKind.Thinking, BlockKind.Text, BlockKind.ToolUse], mapped.Content.Select(b => b.Kind));
        Assert.Equal("s1", mapped.Content[0].Signature);
        Assert.Equal("Orc", mapped.Content[2].ToolInput!.Value.GetProperty("query").GetString());
        Assert.Equal(new DmUsage(100, 20, 80, 0), mapped.Usage);
    }

    [Fact]
    public void Refusals_are_recognized()
    {
        var response = BetaMessage.FromRawUnchecked(Parse("""
        {
          "id": "msg_2", "type": "message", "role": "assistant", "model": "claude-opus-5-5",
          "content": [], "stop_reason": "refusal", "stop_sequence": null,
          "stop_details": { "type": "refusal", "category": "cyber", "explanation": "nope" },
          "usage": { "input_tokens": 1, "output_tokens": 0 }
        }
        """));

        var mapped = AnthropicDmModelClient.MapResponse(response);

        Assert.Equal(DmStopReason.Refusal, mapped.StopReason);
        Assert.Equal("nope", mapped.RefusalExplanation);
    }

    [Fact]
    public void Missing_api_key_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new AnthropicDmModelClient(" "));
    }

    private static Dictionary<string, JsonElement> Parse(string json) =>
        JsonDocument.Parse(json).RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
}
