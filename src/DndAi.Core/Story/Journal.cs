using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DndAi.Core.Story;

public enum JournalKind
{
    Person,
    Place,
    Quest,
}

public enum QuestStatus
{
    Open,
    Done,
    Failed,
}

/// <summary>A person, place or quest in the party's journal, as the characters know it.</summary>
public sealed record JournalEntry(JournalKind Kind, string Name, string Note, QuestStatus Status = QuestStatus.Open)
{
    public const int MaxName = 80;
    public const int MaxNote = 600;

    /// <summary>"Abierta", "Cumplida" or "Fallida", for a quest; empty for the rest.</summary>
    [JsonIgnore]
    public string StatusText => Kind != JournalKind.Quest ? "" : Status switch
    {
        QuestStatus.Done => "Cumplida",
        QuestStatus.Failed => "Fallida",
        _ => "Abierta",
    };

    [JsonIgnore]
    public bool IsQuest => Kind == JournalKind.Quest;

    [JsonIgnore]
    public bool IsOpenQuest => Kind == JournalKind.Quest && Status == QuestStatus.Open;

    /// <summary>
    /// Where a place is on the party's region map (<see cref="RegionMap"/>), as the block said: <c>"map": [x, y]</c>. The journal
    /// itself keeps no pins; the map takes them.
    /// </summary>
    [JsonIgnore]
    public RegionPin? Pin { get; init; }
}

/// <summary>
/// The DM's journal entries: a fenced ```journal block of JSON at the end of a reply (people, places and quests), taught by
/// Content/Prompts/dm-story.md (added at send time, so campaigns made before it learn it too). The chat strips it and the
/// journal is rebuilt by replaying the transcript, like the handouts.
/// </summary>
public static partial class JournalBlock
{
    [GeneratedRegex(@"```[ \t]*journal[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the journal entries it adds or changes. A block that does not parse is hidden and dropped.</summary>
    public static (string Narration, IReadOnlyList<JournalEntry> Entries) Extract(string text)
    {
        var entries = new List<JournalEntry>();
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            entries.AddRange(Parse(match.Groups["json"].Value));
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), entries);
    }

    public static IReadOnlyList<JournalEntry> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return [];
            return [.. Entries(root, "people", JournalKind.Person), .. Entries(root, "places", JournalKind.Place), .. Entries(root, "quests", JournalKind.Quest)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static IEnumerable<JournalEntry> Entries(JsonElement root, string name, JournalKind kind)
    {
        if (!root.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var item in list.EnumerateArray().Take(20))
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "name", JournalEntry.MaxName) is not { } entryName)
                continue;
            var status = Text(item, "status", 20)?.ToLowerInvariant() switch
            {
                "done" or "completed" or "complete" or "cumplida" => QuestStatus.Done,
                "failed" or "fallida" => QuestStatus.Failed,
                _ => QuestStatus.Open,
            };
            yield return new JournalEntry(kind, entryName, Text(item, "note", JournalEntry.MaxNote) ?? "", kind == JournalKind.Quest ? status : QuestStatus.Open)
            {
                Pin = kind == JournalKind.Place ? RegionPin.Read(item) : null,
            };
        }
    }

    private static string? Text(JsonElement item, string name, int max)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            return null;
        var text = value.GetString()!.Replace("\r\n", "\n").Trim();
        if (text.Length == 0)
            return null;
        return text.Length > max ? text[..(max - 1)].TrimEnd() + "…" : text;
    }
}

/// <summary>
/// The party's journal: what the DM's journal blocks said so far, each name once (the latest note wins), people, places and
/// quests in the order they first came up, open quests before the finished ones.
/// </summary>
public sealed class Journal
{
    private readonly List<JournalEntry> _entries = [];

    public IReadOnlyList<JournalEntry> Entries => _entries;

    public IReadOnlyList<JournalEntry> People => _entries.Where(e => e.Kind == JournalKind.Person).ToList();

    public IReadOnlyList<JournalEntry> Places => _entries.Where(e => e.Kind == JournalKind.Place).ToList();

    public IReadOnlyList<JournalEntry> Quests =>
        _entries.Where(e => e.Kind == JournalKind.Quest).OrderBy(e => e.Status == QuestStatus.Open ? 0 : 1).ToList();

    public bool IsEmpty => _entries.Count == 0;

    /// <summary>Adds the entries, each replacing the one of the same kind and name; returns how many were new or changed.</summary>
    public int Apply(IEnumerable<JournalEntry> entries)
    {
        var changed = 0;
        foreach (var given in entries)
        {
            // A place's pin goes to the region map, not the journal.
            var entry = given with { Pin = null };
            var index = _entries.FindIndex(e => e.Kind == entry.Kind && Same(e.Name, entry.Name));
            if (index < 0)
            {
                _entries.Add(entry);
                changed++;
            }
            else
            {
                // A note the DM left out keeps the one it had.
                var updated = entry.Note.Length == 0 ? entry with { Note = _entries[index].Note } : entry;
                if (updated == _entries[index])
                    continue;
                _entries[index] = updated;
                changed++;
            }
        }
        return changed;
    }

    public void Clear() => _entries.Clear();

    private static bool Same(string a, string b) => Characters.Weapons.Normalize(a.Trim()) == Characters.Weapons.Normalize(b.Trim());
}
