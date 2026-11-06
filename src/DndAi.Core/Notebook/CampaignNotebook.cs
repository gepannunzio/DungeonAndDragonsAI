using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Notebook;

/// <summary>One file of a campaign's notebook, the DM's context folder for that campaign.</summary>
public enum NotebookSection
{
    /// <summary>Where the game is now: session, place, in-world date, open quests, resources.</summary>
    State,

    /// <summary>The plan: acts and chapters, key moments and how to set them up, the planned ending, how far the party got.</summary>
    Arc,

    /// <summary>Places, factions and their goals, and the threats that advance if nobody stops them.</summary>
    World,

    /// <summary>The non-player characters: role, motive, secret, voice, attitude, relationships.</summary>
    Npcs,

    /// <summary>One entry per session: what happened, decisions, loot, open threads, what worked.</summary>
    Sessions,

    /// <summary>What the players asked for when the campaign was made.</summary>
    Preferences,
}

public static class NotebookSections
{
    public static IReadOnlyList<NotebookSection> All { get; } = Enum.GetValues<NotebookSection>();

    public static string FileName(NotebookSection section) => section switch
    {
        NotebookSection.State => "estado.md",
        NotebookSection.Arc => "arco.md",
        NotebookSection.World => "mundo.md",
        NotebookSection.Npcs => "pnjs.md",
        NotebookSection.Sessions => "sesiones.md",
        NotebookSection.Preferences => "preferencias.md",
        _ => throw new ArgumentOutOfRangeException(nameof(section)),
    };

    /// <summary>The section's name in the app.</summary>
    public static string Title(NotebookSection section) => section switch
    {
        NotebookSection.State => "Estado",
        NotebookSection.Arc => "Arco y plan",
        NotebookSection.World => "Mundo y facciones",
        NotebookSection.Npcs => "PNJs",
        NotebookSection.Sessions => "Sesiones",
        NotebookSection.Preferences => "Preferencias",
        _ => section.ToString(),
    };

    /// <summary>The key the DM's notebook block uses for it.</summary>
    public static string Key(NotebookSection section) => section switch
    {
        NotebookSection.State => "state",
        NotebookSection.Arc => "arc",
        NotebookSection.World => "world",
        NotebookSection.Npcs => "npcs",
        NotebookSection.Sessions => "session",
        NotebookSection.Preferences => "preferences",
        _ => section.ToString().ToLowerInvariant(),
    };

    /// <summary>What the player of a Claude campaign would rather not read before it happens: the plan and the secrets.</summary>
    public static bool IsSpoiler(NotebookSection section) => section is NotebookSection.Arc or NotebookSection.World or NotebookSection.Npcs;
}

/// <summary>
/// Each campaign's notebook: a folder of markdown files on this PC (<c>%AppData%\DndAi\cuadernos\&lt;id&gt;</c>), drafted when
/// the campaign is made and kept by its DM. Claude reads it as files (Claude Code) or through lookup_srd (API); a person who
/// DMs edits it in the app. Players of a Claude campaign read it in the app; nothing in it is sent anywhere else.
/// </summary>
public sealed class NotebookStore(string root)
{
    /// <summary>A section the DM rewrites is cut here; the whole notebook stays a few pages the DM can read in one go.</summary>
    public const int MaxSectionLength = 30_000;

    /// <summary>The session log keeps growing; past this the oldest entries are dropped from the file.</summary>
    public const int MaxSessionsLength = 60_000;

    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "cuadernos");

    public string Root { get; } = root;

    public string Folder(Guid campaignId) => Path.Combine(Root, campaignId.ToString("N"));

    public string PathFor(Guid campaignId, NotebookSection section) => Path.Combine(Folder(campaignId), NotebookSections.FileName(section));

    public string Read(Guid campaignId, NotebookSection section)
    {
        try
        {
            var path = PathFor(campaignId, section);
            return File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n") : "";
        }
        catch (IOException)
        {
            return "";
        }
        catch (UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>Whether nothing was written yet (a campaign made before notebooks existed, until its DM fills it).</summary>
    public bool IsEmpty(Guid campaignId) =>
        NotebookSections.All.All(s => Read(campaignId, s).Trim().Length == 0);

    /// <summary>Writes through a temporary file, so a crash mid-write never leaves half a section.</summary>
    public void Write(Guid campaignId, NotebookSection section, string text)
    {
        var limit = section == NotebookSection.Sessions ? MaxSessionsLength : MaxSectionLength;
        text = text.Replace("\r\n", "\n").Trim();
        if (text.Length > limit)
            text = section == NotebookSection.Sessions ? text[^limit..] : text[..limit];
        Directory.CreateDirectory(Folder(campaignId));
        var path = PathFor(campaignId, section);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text.Length == 0 ? "" : text + "\n");
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Adds an entry at the end of the session log.</summary>
    public void AppendSession(Guid campaignId, string entry)
    {
        entry = entry.Replace("\r\n", "\n").Trim();
        if (entry.Length == 0)
            return;
        var log = Read(campaignId, NotebookSection.Sessions).Trim();
        Write(campaignId, NotebookSection.Sessions, log.Length == 0 ? entry : log + "\n\n" + entry);
    }

    /// <summary>Applies what the DM wrote: each section it sent replaces the file, and a session entry is added to the log.</summary>
    public void Apply(Guid campaignId, NotebookUpdate update)
    {
        foreach (var (section, text) in update.Sections)
            Write(campaignId, section, text);
        if (update.SessionEntry is { } entry)
            AppendSession(campaignId, entry);
    }

    /// <summary>Writes a whole draft (the one Claude makes when the campaign is created).</summary>
    public void WriteDraft(Guid campaignId, IReadOnlyDictionary<NotebookSection, string> draft)
    {
        foreach (var (section, text) in draft)
            Write(campaignId, section, text);
    }

    /// <summary>The whole notebook as one markdown text, section by section, for the API DM and the table's assistant.</summary>
    public string Describe(Guid campaignId, bool includeSpoilers = true)
    {
        var sb = new StringBuilder();
        foreach (var section in NotebookSections.All)
        {
            if (!includeSpoilers && NotebookSections.IsSpoiler(section))
                continue;
            var text = Read(campaignId, section).Trim();
            if (text.Length == 0)
                continue;
            sb.Append("# ").AppendLine(NotebookSections.Title(section)).AppendLine();
            sb.AppendLine(text).AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>What lookup_srd answers to "notebook ..." (API engine): one section by its key, or all of it.</summary>
    public string Lookup(Guid campaignId, string sectionKey)
    {
        sectionKey = sectionKey.Trim().ToLowerInvariant();
        if (sectionKey.Length == 0 || sectionKey is "all" or "todo")
        {
            var all = Describe(campaignId);
            return all.Length == 0 ? "The notebook is empty." : all;
        }
        var section = NotebookSections.All.Where(s => NotebookSections.Key(s) == sectionKey || NotebookSections.Key(s) + "s" == sectionKey
            || NotebookSections.FileName(s) == sectionKey || NotebookSections.Title(s).ToLowerInvariant() == sectionKey).Cast<NotebookSection?>().FirstOrDefault();
        if (section is null)
            return $"The notebook has no section \"{sectionKey}\". Sections: {string.Join(", ", NotebookSections.All.Select(NotebookSections.Key))}.";
        var text = Read(campaignId, section.Value).Trim();
        return text.Length == 0 ? $"The notebook's {NotebookSections.Key(section.Value)} section is empty." : text;
    }

    /// <summary>The notebook as chapters for <see cref="Rules.SrdIndex"/> (one per section, under the "notebook" chapter name).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Chapters(Guid campaignId) =>
        NotebookSections.All
            .Select(s => (Section: s, Text: Read(campaignId, s).Trim()))
            .Where(p => p.Text.Length > 0)
            .Select(p => KeyValuePair.Create($"notebook {NotebookSections.Key(p.Section)}.md", $"# Notebook: {NotebookSections.Title(p.Section)}\n\n{p.Text}\n"))
            .ToList();
}

/// <summary>What one notebook block changes: whole sections to replace, and a session entry to add.</summary>
public sealed record NotebookUpdate(IReadOnlyDictionary<NotebookSection, string> Sections, string? SessionEntry)
{
    public bool IsEmpty => Sections.Count == 0 && SessionEntry is null;
}

/// <summary>
/// The DM's notebook: a fenced ```notebook block of JSON at the end of a reply, taught by Content/Prompts/dm-notebook.md (added
/// at send time, so campaigns made before it learn it too). The chat strips it; the app writes it to the campaign's notebook
/// folder when the reply comes in (replayed replies only hide it, since the files already hold it).
/// </summary>
public static partial class NotebookBlock
{
    [GeneratedRegex(@"```[ \t]*notebook[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and its notebook updates. A block that does not parse is hidden and dropped.</summary>
    public static (string Narration, IReadOnlyList<NotebookUpdate> Updates) Extract(string text)
    {
        var updates = new List<NotebookUpdate>();
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            if (Parse(match.Groups["json"].Value) is { IsEmpty: false } update)
                updates.Add(update);
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), updates);
    }

    public static NotebookUpdate? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            var sections = new Dictionary<NotebookSection, string>();
            string? session = null;
            foreach (var property in root.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String)
                    continue;
                var value = property.Value.GetString()!.Replace("\r\n", "\n").Trim();
                if (value.Length == 0)
                    continue;
                var key = property.Name.Trim().ToLowerInvariant();
                if (key is "session" or "sessions")
                {
                    session = value;
                    continue;
                }
                // The players' preferences are theirs: the DM does not rewrite them.
                var section = NotebookSections.All.FirstOrDefault(s => s != NotebookSection.Preferences && s != NotebookSection.Sessions && NotebookSections.Key(s) == key, (NotebookSection)(-1));
                if ((int)section >= 0)
                    sections[section] = value;
            }
            return new NotebookUpdate(sections, session);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
