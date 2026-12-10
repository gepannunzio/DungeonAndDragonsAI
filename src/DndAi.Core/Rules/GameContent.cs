using System.Reflection;
using DndAi.Core.Campaigns;

namespace DndAi.Core.Rules;

/// <summary>Markdown content shipped inside the assembly: the DM persona and guardrails, the DM guides and both SRDs.</summary>
public sealed class GameContent
{
    private const string Prefix = "DndAi.Content.";

    public required string DmPersona { get; init; }

    /// <summary>What the DM may and may not do. Added to every request at send time, never stored on a campaign.</summary>
    public required string DmGuardrails { get; init; }

    /// <summary>The language and dialect the DM writes in. Added at send time.</summary>
    public required string DmStyle { get; init; }

    /// <summary>How the DM changes the party's sheets. Added at send time like the guardrails, so existing campaigns get it.</summary>
    public required string DmSheetRules { get; init; }

    /// <summary>How the DM asks the app for a picture. Added at send time.</summary>
    public required string DmImageRules { get; init; }

    /// <summary>How the DM sets the scene's music. Added at send time.</summary>
    public required string DmAmbienceRules { get; init; }

    /// <summary>How the DM gives the characters written handouts. Added at send time.</summary>
    public required string DmHandoutRules { get; init; }

    /// <summary>How the DM keeps the players' journal, marks who speaks and suggests actions (see <see cref="Story.JournalBlock"/>). Added at send time.</summary>
    public required string DmStoryRules { get; init; }

    /// <summary>How the DM keeps the campaign's notebook (see <see cref="Notebook.NotebookBlock"/>). Added at send time.</summary>
    public required string DmNotebookRules { get; init; }

    /// <summary>The app's own advice for running a varied campaign, and how to use the player's books. Added at send time.</summary>
    public required string DmCraft { get; init; }

    /// <summary>How the DM cites the rules it applied (see <see cref="RulesBlock"/>). Added at send time.</summary>
    public required string DmRules { get; init; }

    /// <summary>DM guides keyed by file name (for example "combat-rules.md"), in a stable order.</summary>
    public required IReadOnlyList<KeyValuePair<string, string>> DmInstructions { get; init; }

    /// <summary>SRD chapters keyed by file name (for example "07 combat.md"), in chapter order.</summary>
    public required IReadOnlyList<KeyValuePair<string, string>> SrdChapters { get; init; }

    /// <summary>The 2024 rules (SRD 5.2, CC-BY-4.0) keyed by file name (for example "07 spells.md"), in chapter order.</summary>
    public required IReadOnlyList<KeyValuePair<string, string>> Srd2024Chapters { get; init; }

    public IReadOnlyList<KeyValuePair<string, string>> ChaptersFor(RulesEdition edition) =>
        edition == RulesEdition.Revised2024 ? Srd2024Chapters : SrdChapters;

    private static readonly Lazy<GameContent> Embedded = new(LoadEmbedded);

    public static GameContent Load() => Embedded.Value;

    private static GameContent LoadEmbedded()
    {
        var assembly = typeof(GameContent).Assembly;
        var names = assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).ToList();

        List<KeyValuePair<string, string>> Group(string folder) =>
            names.Where(n => n.StartsWith(Prefix + folder + ".", StringComparison.Ordinal))
                 .OrderBy(n => n, StringComparer.Ordinal)
                 .Select(n => KeyValuePair.Create(n[(Prefix.Length + folder.Length + 1)..], Read(assembly, n)))
                 .ToList();

        var prompts = Group("Prompts");
        return new GameContent
        {
            DmPersona = prompts.Single(p => p.Key == "dm-persona.md").Value,
            DmGuardrails = prompts.Single(p => p.Key == "dm-guardrails.md").Value,
            DmStyle = prompts.Single(p => p.Key == "dm-style.md").Value,
            DmSheetRules = prompts.Single(p => p.Key == "dm-sheets.md").Value,
            DmImageRules = prompts.Single(p => p.Key == "dm-images.md").Value,
            DmAmbienceRules = prompts.Single(p => p.Key == "dm-ambience.md").Value,
            DmHandoutRules = prompts.Single(p => p.Key == "dm-handouts.md").Value,
            DmStoryRules = prompts.Single(p => p.Key == "dm-story.md").Value,
            DmNotebookRules = prompts.Single(p => p.Key == "dm-notebook.md").Value,
            DmCraft = prompts.Single(p => p.Key == "dm-craft.md").Value,
            DmRules = prompts.Single(p => p.Key == "dm-rules.md").Value,
            DmInstructions = Group("DmInstructions"),
            SrdChapters = Group("Srd"),
            Srd2024Chapters = Group("Srd2024"),
        };
    }

    private static string Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
