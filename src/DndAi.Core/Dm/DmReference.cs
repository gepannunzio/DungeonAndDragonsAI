using System.Text;
using DndAi.Core.Campaigns;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

/// <summary>
/// Where this campaign's DM finds its notebook and the player's library, added at send time after the notebook and craft rules
/// (<see cref="DmGuardrails.Apply"/>). It changes only when a book is imported or the notebook gets its first text, so the
/// prompt stays cacheable between turns.
/// </summary>
public sealed class DmReference(NotebookStore? notebooks, ManualLibrary? library)
{
    public static readonly DmReference None = new(null, null);

    /// <summary>The folders the Claude Code DM may read for this campaign besides its rules folder: the notebook and the library.</summary>
    public IReadOnlyList<string> Folders(Campaign campaign)
    {
        var folders = new List<string>();
        if (notebooks is not null)
        {
            var folder = notebooks.Folder(campaign.Id);
            Directory.CreateDirectory(folder);
            folders.Add(folder);
        }
        if (library is not null && Directory.Exists(library.Directory))
            folders.Add(library.Directory);
        return folders;
    }

    /// <summary>The note for the DM, or empty when there is neither a notebook nor a library.</summary>
    public string Describe(Campaign campaign, DmEngine engine)
    {
        if (notebooks is null && library is null)
            return "";
        var sb = new StringBuilder();
        sb.AppendLine("# This campaign's notebook and the player's library");
        sb.AppendLine();
        if (notebooks is not null)
        {
            if (engine == DmEngine.ClaudeCode)
            {
                sb.AppendLine($"This campaign's notebook is the folder `{notebooks.Folder(campaign.Id)}`: " +
                    string.Join(", ", NotebookSections.All.Select(s => $"`{NotebookSections.FileName(s)}` ({NotebookSections.Key(s)})")) +
                    ". Read the files with Read; change them only with notebook blocks.");
            }
            else
            {
                sb.AppendLine("`lookup_srd` also reads this campaign's notebook: query `notebook` for all of it, or `notebook state`, `notebook arc`, " +
                    "`notebook world`, `notebook npcs`, `notebook session`, `notebook preferences` for one section.");
            }
            sb.AppendLine(notebooks.IsEmpty(campaign.Id)
                ? "The notebook is empty: write it in your next reply, as the notebook rules say."
                : "Read it before you plan what comes next.");
            sb.AppendLine();
        }

        var catalog = library?.Catalog(campaign.Settings.Edition) ?? "";
        if (catalog.Length == 0)
        {
            sb.AppendLine("The player has not imported any books.");
        }
        else
        {
            sb.AppendLine(engine == DmEngine.ClaudeCode
                ? $"The player's library is the folder `{library!.Directory}`, one markdown file per book with `[p. N]` page markers. Find things with Grep (English or the book's language) and Read the pages around them:"
                : "`lookup_srd` also searches the player's library; results from a book name it. The books:");
            sb.AppendLine(catalog);
        }
        return sb.ToString().TrimEnd();
    }
}
