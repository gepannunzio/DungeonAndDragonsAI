namespace DndAi.Core.Rules;

/// <summary>Writes the embedded SRD chapters to a folder, so Claude Code can search them with its own tools.</summary>
public static class SrdFiles
{
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "srd");

    /// <summary>Creates or refreshes the files; ones that already match are left alone.</summary>
    public static string EnsureWritten(GameContent content, string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var (name, text) in content.SrdChapters)
        {
            var path = Path.Combine(directory, name);
            if (!File.Exists(path) || File.ReadAllText(path) != text)
                File.WriteAllText(path, text);
        }
        return directory;
    }
}
