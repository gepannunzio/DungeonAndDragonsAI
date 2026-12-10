using System.Text;
using System.Text.Json;

namespace DndAi.Core.Dm;

/// <summary>
/// Reads <c>claude -p --output-format stream-json --verbose --include-partial-messages</c> as it comes: the text of the
/// reply being written goes to the live view, and the last line (the same "result" object <c>--output-format json</c> writes)
/// gives the reply. Unknown or broken lines are skipped, so a newer Claude Code that adds events still works.
/// </summary>
public sealed class ClaudeStreamReader
{
    private readonly IProgress<string>? _live;
    private readonly StringBuilder _text = new();
    private bool _toolUse;
    private bool _sawDeltas;
    private string? _lastMessageId;

    /// <param name="live">Gets the text of the message being written, whole each time; an empty text means "start over".</param>
    public ClaudeStreamReader(IProgress<string>? live) => _live = live;

    /// <summary>The text of the message being written so far.</summary>
    public string Text => _text.ToString();

    public void Read(string line)
    {
        if (string.IsNullOrWhiteSpace(line) || line[0] != '{')
            return;
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(line);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return;
        }
        switch (Str(root, "type"))
        {
            case "stream_event" when root.TryGetProperty("event", out var e) && e.ValueKind == JsonValueKind.Object:
                ReadEvent(e);
                break;
            case "assistant" when root.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.Object:
                ReadMessage(m);
                break;
        }
    }

    private void ReadEvent(JsonElement e)
    {
        switch (Str(e, "type"))
        {
            case "message_start":
                // A new message after the DM looked something up: its text starts from nothing.
                _toolUse = false;
                Reset();
                break;
            case "content_block_start" when e.TryGetProperty("content_block", out var block):
                if (Str(block, "type") is "tool_use" or "server_tool_use")
                {
                    // Words written before a lookup are not the reply; the reply comes in the next message.
                    _toolUse = true;
                    Reset();
                }
                break;
            case "content_block_delta" when e.TryGetProperty("delta", out var delta):
                if (_toolUse || Str(delta, "type") != "text_delta" || Str(delta, "text") is not { Length: > 0 } text)
                    return;
                _sawDeltas = true;
                _text.Append(text);
                _live?.Report(_text.ToString());
                break;
        }
    }

    /// <summary>A whole message: only used when this Claude Code sends no partial messages.</summary>
    private void ReadMessage(JsonElement message)
    {
        if (_sawDeltas || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return;
        var id = Str(message, "id");
        if (id != _lastMessageId)
        {
            _lastMessageId = id;
            _text.Clear();
        }
        foreach (var block in content.EnumerateArray())
        {
            if (Str(block, "type") is "tool_use" or "server_tool_use")
            {
                Reset();
                return;
            }
            if (Str(block, "type") == "text" && Str(block, "text") is { Length: > 0 } text)
            {
                if (_text.Length > 0)
                    _text.Append("\n\n");
                _text.Append(text);
            }
        }
        if (_text.Length > 0)
            _live?.Report(_text.ToString());
    }

    private void Reset()
    {
        if (_text.Length == 0)
            return;
        _text.Clear();
        _live?.Report("");
    }

    /// <summary>
    /// The "result" line of a stream-json output (the last one), so it can be read like <c>--output-format json</c>.
    /// Output that is one JSON object already (the json format) comes back as it is.
    /// </summary>
    public static string ResultOf(string stdout)
    {
        var lines = stdout.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            if (!lines[i].StartsWith('{'))
                continue;
            try
            {
                using var doc = JsonDocument.Parse(lines[i]);
                if (Str(doc.RootElement, "type") == "result")
                    return lines[i];
            }
            catch (JsonException)
            {
                // Not a line of the stream; keep looking.
            }
        }
        return stdout;
    }

    private static string? Str(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
