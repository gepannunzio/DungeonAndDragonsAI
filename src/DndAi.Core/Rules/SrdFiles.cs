using DndAi.Core.Campaigns;

namespace DndAi.Core.Rules;

/// <summary>Writes the embedded SRD chapters to a folder, so Claude Code can search them with its own tools.</summary>
public static class SrdFiles
{
    public static string DefaultDirectory => RulesFolders.Default.Srd2014;

    /// <summary>Creates or refreshes the 2014 files; ones that already match are left alone.</summary>
    public static string EnsureWritten(GameContent content, string directory) => Write(content.SrdChapters, directory);

    internal static string Write(IEnumerable<KeyValuePair<string, string>> chapters, string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var (name, text) in chapters)
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path) || File.ReadAllText(path) != text)
                File.WriteAllText(path, text);
        }
        return directory;
    }
}

/// <summary>
/// Where the DM's rules live on disk. Claude Code reads them there with its own tools; the API engine searches the
/// same text with <c>lookup_srd</c>. A 2014 campaign gets the SRD 5.1 folder. A 2024 campaign gets one folder with the
/// SRD 5.2 (<c>srd-5.2</c>) and the player's own books (<c>manuales</c>), which the app imports on this computer and
/// never ships or uploads.
/// </summary>
public sealed record RulesFolders(string Srd2014, string Rules2024)
{
    public static RulesFolders Default =>
        Under(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi"));

    public static RulesFolders Under(string root) => new(Path.Combine(root, "srd"), Path.Combine(root, "reglas-2024"));

    public string Srd2024 => Path.Combine(Rules2024, "srd-5.2");

    public string Manuals => Path.Combine(Rules2024, "manuales");

    /// <summary>The folder the DM may read in a campaign of this edition.</summary>
    public string For(RulesEdition edition) => edition == RulesEdition.Revised2024 ? Rules2024 : Srd2014;

    /// <summary>Writes both SRDs (leaving files that already match) and makes the books folder.</summary>
    public RulesFolders EnsureWritten(GameContent content)
    {
        SrdFiles.Write(content.SrdChapters, Srd2014);
        SrdFiles.Write(content.Srd2024Chapters, Srd2024);
        Directory.CreateDirectory(Manuals);
        return this;
    }
}
