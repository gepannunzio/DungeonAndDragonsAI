using System.Text;
using DndAi.Core.Campaigns;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using UglyToad.PdfPig.DocumentLayoutAnalysis.ReadingOrderDetector;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;

namespace DndAi.Core.Rules;

/// <summary>What kind of book it is, so the DM and the assistant look in the right ones.</summary>
public enum BookKind
{
    /// <summary>Rules for players and DMs (a Player's Handbook, a rules compendium).</summary>
    Rules,

    /// <summary>Advice for running the game (a Dungeon Master's guide, books of tables, NPCs, villains or locations).</summary>
    DmAdvice,

    /// <summary>Creatures and their stat blocks.</summary>
    Monsters,

    /// <summary>Magic items and treasure.</summary>
    Items,

    /// <summary>A published adventure or campaign.</summary>
    Adventure,

    /// <summary>A setting: a world, its places and peoples.</summary>
    Setting,

    Other,
}

/// <summary>Which rules a book is for. Rules books of the other edition are left out of a campaign's rules lookups.</summary>
public enum BookEdition
{
    Any,
    Classic2014,
    Revised2024,
}

/// <summary>An imported book, as the settings page lists it.</summary>
public sealed record ManualInfo(string FileName, string Title, long Bytes)
{
    public BookKind Kind { get; init; } = BookKind.Rules;

    public BookEdition Edition { get; init; } = BookEdition.Any;

    /// <summary>Whether a campaign of <paramref name="edition"/> reads it: everything but the other edition's rules.</summary>
    public bool IsFor(RulesEdition edition) =>
        Kind != BookKind.Rules || Edition == BookEdition.Any || Edition == (edition == RulesEdition.Revised2024 ? BookEdition.Revised2024 : BookEdition.Classic2014);
}

/// <summary>A book the app could not import; the message is in Spanish, for the player.</summary>
public sealed class ManualImportException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reads a scanned PDF (pictures of the pages, no text) with optical character recognition, page by page. The app uses the
/// one built into Windows, on the player's PC; tests use a fake.
/// </summary>
public interface IScannedPdfReader
{
    /// <summary>One text per page, in order. Progress reports pages done and total pages.</summary>
    Task<IReadOnlyList<string>> ReadPagesAsync(string path, IProgress<(int Page, int Pages)>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// The player's own books (rulebooks, Dungeon Master's guides, monster books, adventures). Each one is turned into a markdown
/// file in <see cref="Directory"/>, on this computer only: the books are not open content, so the app neither ships them nor
/// sends them anywhere except to the player's own Claude, a page at a time when it needs one. Kind and edition of each book
/// are kept in <see cref="IndexFile"/>; a book without an entry gets them guessed from its name.
/// </summary>
public sealed class ManualLibrary
{
    public static readonly IReadOnlyList<string> Extensions = [".pdf", ".md", ".txt"];

    public const string IndexFile = "biblioteca.json";

    /// <summary>Below this many letters a book is taken to be scanned images, with no text to read.</summary>
    internal const int MinLetters = 500;

    private static readonly System.Text.Json.JsonSerializerOptions IndexJson = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly IScannedPdfReader? _scans;

    /// <param name="scans">Reads scanned PDFs; none refuses them as before.</param>
    public ManualLibrary(string directory, IScannedPdfReader? scans = null)
    {
        Directory = directory;
        _scans = scans;
    }

    public string Directory { get; }

    /// <summary>Whether scanned PDFs can be read on this PC.</summary>
    public bool CanReadScans => _scans is not null;

    public IReadOnlyList<ManualInfo> List()
    {
        if (!System.IO.Directory.Exists(Directory))
            return [];
        var index = LoadIndex();
        return new DirectoryInfo(Directory).GetFiles("*.md")
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f =>
            {
                var title = Path.GetFileNameWithoutExtension(f.Name);
                var entry = index.TryGetValue(f.Name, out var e) ? e : new BookEntry(Guess(title), GuessEdition(title));
                return new ManualInfo(f.Name, title, f.Length) { Kind = entry.Kind, Edition = entry.Edition };
            })
            .ToList();
    }

    /// <summary>The books as markdown keyed by file name, for <see cref="SrdIndex"/>; with an edition, only the ones it reads.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Read(RulesEdition? edition = null, Func<ManualInfo, bool>? where = null) =>
        List().Where(m => edition is null || m.IsFor(edition.Value)).Where(m => where?.Invoke(m) ?? true)
            .Select(m => KeyValuePair.Create(m.FileName, File.ReadAllText(Path.Combine(Directory, m.FileName)))).ToList();

    /// <summary>The library as the DM reads it: one line per book with its kind and edition, or empty when there are none.</summary>
    public string Catalog(RulesEdition edition)
    {
        var books = List().Where(m => m.IsFor(edition)).ToList();
        if (books.Count == 0)
            return "";
        var sb = new StringBuilder();
        foreach (var book in books)
            sb.AppendLine($"- `{book.FileName}`: {book.Title} ({KindName(book.Kind)}{(book.Edition == BookEdition.Any ? "" : book.Edition == BookEdition.Revised2024 ? ", 2024 rules" : ", 2014 rules")})");
        return sb.ToString().TrimEnd();
    }

    public static string KindName(BookKind kind) => kind switch
    {
        BookKind.Rules => "rules",
        BookKind.DmAdvice => "advice for the DM",
        BookKind.Monsters => "monsters",
        BookKind.Items => "magic items and treasure",
        BookKind.Adventure => "adventure",
        BookKind.Setting => "setting",
        _ => "other",
    };

    /// <summary>Imports a PDF, markdown or text file, replacing a book of the same name.</summary>
    /// <param name="progress">Pages done and total pages, for a PDF.</param>
    /// <param name="folderHint">The folder it came from (inside an imported folder), which helps guess its kind.</param>
    public async Task<ManualInfo> ImportAsync(string sourcePath, IProgress<(int Page, int Pages)>? progress = null, CancellationToken cancellationToken = default,
        string? folderHint = null)
    {
        var title = Path.GetFileNameWithoutExtension(sourcePath).Trim();
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        if (!Extensions.Contains(extension))
            throw new ManualImportException($"«{Path.GetFileName(sourcePath)}» no es un PDF, .md ni .txt.");
        if (!File.Exists(sourcePath))
            throw new ManualImportException($"No encontré «{Path.GetFileName(sourcePath)}».");

        var markdown = extension == ".pdf"
            ? await Task.Run(() => ManualPdf.ToMarkdown(sourcePath, title, progress, cancellationToken), cancellationToken)
            : Plain(await File.ReadAllTextAsync(sourcePath, cancellationToken), title, extension);

        if (markdown.Count(char.IsLetter) < MinLetters && extension == ".pdf" && _scans is not null)
            markdown = ScannedMarkdown(title, await Task.Run(() => _scans.ReadPagesAsync(sourcePath, progress, cancellationToken), cancellationToken));

        if (markdown.Count(char.IsLetter) < MinLetters)
            throw new ManualImportException(_scans is null
                ? $"No pude sacar texto de «{Path.GetFileName(sourcePath)}». Si es un PDF escaneado (fotos de las páginas), necesitás uno con texto que se pueda seleccionar."
                : $"No pude sacar texto de «{Path.GetFileName(sourcePath)}», ni leyendo sus páginas como imágenes.");

        System.IO.Directory.CreateDirectory(Directory);
        var fileName = SafeName(title) + ".md";
        var path = Path.Combine(Directory, fileName);
        await File.WriteAllTextAsync(path, markdown, cancellationToken);
        var hint = $"{folderHint} {title}";
        SetEntry(fileName, new BookEntry(Guess(hint), GuessEdition(hint)));
        return List().First(m => m.FileName == fileName);
    }

    /// <summary>The folder next to the app's executable whose books are installed on start.</summary>
    public const string BundleFolderName = "biblioteca";

    /// <summary>The bundled books already installed once (a book the player removes later does not come back).</summary>
    public const string InstalledFile = "instalados.txt";

    /// <summary>The bundle's kinds and editions as last applied, so a changed one reaches books installed before.</summary>
    public const string AppliedBundleIndexFile = "biblioteca-paquete.json";

    /// <summary>
    /// Installs the books that came with the app: every PDF, .md and .txt in <paramref name="bundleFolder"/> and its subfolders
    /// (already converted books, or a downloaded Drive folder dropped there) that was not installed before. A
    /// <c>biblioteca.json</c> in the bundle gives the kind and edition of its books. Runs on start; a book that fails is
    /// skipped and not tried again. Returns how many books were added.
    /// </summary>
    public async Task<int> InstallBundledAsync(string bundleFolder, CancellationToken cancellationToken = default)
    {
        var files = FilesIn(bundleFolder);
        if (files.Count == 0)
            return 0;
        var installed = LoadInstalled();
        var bundleIndex = LoadIndexAt(bundleFolder);
        var added = 0;
        foreach (var file in files)
        {
            var key = Path.GetRelativePath(bundleFolder, file).Replace('\\', '/');
            if (installed.Contains(key))
                continue;
            try
            {
                if (!Has(file))
                {
                    var folder = Path.GetRelativePath(bundleFolder, Path.GetDirectoryName(file) ?? bundleFolder);
                    var book = await ImportAsync(file, null, cancellationToken, folder == "." ? null : folder);
                    if (bundleIndex.TryGetValue(book.FileName, out var entry))
                        SetEntry(book.FileName, entry);
                    added++;
                }
            }
            catch (ManualImportException)
            {
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            installed.Add(key);
            SaveInstalled(installed);
        }
        ApplyChangedEntries(bundleIndex);
        return added;
    }

    /// <summary>
    /// Gives the books already in the library the kind and edition the bundle's index now says, for every entry that is new or
    /// changed since the last start; what the player chose in Configuración stays until the bundle changes that same book.
    /// </summary>
    private void ApplyChangedEntries(Dictionary<string, BookEntry> bundleIndex)
    {
        if (bundleIndex.Count == 0)
            return;
        try
        {
            var appliedPath = Path.Combine(Directory, AppliedBundleIndexFile);
            var applied = File.Exists(appliedPath)
                ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, BookEntry>>(File.ReadAllText(appliedPath), IndexJson) ?? []
                : [];
            var index = LoadIndex();
            var changed = false;
            foreach (var (fileName, entry) in bundleIndex)
            {
                if (applied.TryGetValue(fileName, out var before) && before == entry)
                    continue;
                if (File.Exists(Path.Combine(Directory, fileName)) && (!index.TryGetValue(fileName, out var current) || current != entry))
                {
                    index[fileName] = entry;
                    changed = true;
                }
            }
            if (changed)
                SaveIndex(index);
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(appliedPath, System.Text.Json.JsonSerializer.Serialize(bundleIndex, IndexJson));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
        }
    }

    private HashSet<string> LoadInstalled()
    {
        var path = Path.Combine(Directory, InstalledFile);
        try
        {
            return File.Exists(path)
                ? File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private void SaveInstalled(HashSet<string> installed)
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllLines(Path.Combine(Directory, InstalledFile), installed.Order(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The books in a folder and its subfolders (a downloaded Drive folder, say), in a stable order.</summary>
    public static IReadOnlyList<string> FilesIn(string folder) =>
        System.IO.Directory.Exists(folder)
            ? System.IO.Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList()
            : [];

    /// <summary>Whether a book with this file's name is already in the library (a folder imported again skips it).</summary>
    public bool Has(string sourcePath) => File.Exists(Path.Combine(Directory, SafeName(Path.GetFileNameWithoutExtension(sourcePath).Trim()) + ".md"));

    /// <summary>Changes what kind of book it is and its edition.</summary>
    public void Classify(string fileName, BookKind kind, BookEdition edition) => SetEntry(Path.GetFileName(fileName), new BookEntry(kind, edition));

    public void Remove(string fileName)
    {
        var path = Path.Combine(Directory, Path.GetFileName(fileName));
        if (File.Exists(path))
            File.Delete(path);
        var index = LoadIndex();
        if (index.Remove(Path.GetFileName(fileName)))
            SaveIndex(index);
    }

    /// <summary>Guesses a book's kind from its name and folder (English or Spanish titles).</summary>
    public static BookKind Guess(string name)
    {
        var n = Fold(name);
        bool Has(params string[] words) => words.Any(w => n.Contains(w, StringComparison.Ordinal));
        if (Has("monstru", "monster", "bestiar", "criatura", "creature", "volo", "mordenkainen", "tome of foes", "multiverse"))
            return BookKind.Monsters;
        if (Has("dungeon master", "dungeon's master", "game master", "gamemaster", "gm book", "dm guide", "dmg", "guia del dm", "guia del master", "pantalla", "screen", "tablas", "tables", "encuentro", "encounter", "villain", "villano", "npc", "pnj", "town", "ciudad", "location", "lugar", "roleplaying", "consejo", "tips"))
            return BookKind.DmAdvice;
        if (Has("objetos magicos", "objeto magico", "magic item", "tesoro", "treasure", "botin", "loot"))
            return BookKind.Items;
        if (Has("aventura", "adventure", "curse of", "maldicion", "lost mine", "mina perdida", "tomb of", "tumba", "descent", "descenso", "storm king", "out of the abyss", "waterdeep", "rise of tiamat", "hoard of", "ghosts of", "candlekeep", "radiant citadel", "phandelver", "strixhaven", "spelljammer"))
            return BookKind.Adventure;
        if (Has("setting", "ambientacion", "eberron", "ravnica", "theros", "wildemount", "exandria", "reinos olvidados", "forgotten realms", "sword coast", "costa de la espada", "faerun", "ravenloft", "greyhawk", "dragonlance", "planescape", "spelljammer"))
            return BookKind.Setting;
        if (Has("jugador", "player", "handbook", "reglas", "rules", "compendio", "compendium", "basico", "basic", "srd", "xanathar", "tasha", "casi todo", "clases", "class", "conjuro", "spell", "dragon"))
            return BookKind.Rules;
        return BookKind.Other;
    }

    /// <summary>Guesses the edition from a year in the name; "5e" alone is the 2014 one.</summary>
    public static BookEdition GuessEdition(string name)
    {
        var n = Fold(name);
        if (n.Contains("2024", StringComparison.Ordinal) || n.Contains("5.5", StringComparison.Ordinal) || n.Contains("2025", StringComparison.Ordinal))
            return BookEdition.Revised2024;
        if (n.Contains("2014", StringComparison.Ordinal) || System.Text.RegularExpressions.Regex.IsMatch(n, @"\b5e\b"))
            return BookEdition.Classic2014;
        return BookEdition.Any;
    }

    private static string Fold(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c == '_' ? ' ' : c));
        }
        return sb.ToString();
    }

    private sealed record BookEntry(BookKind Kind, BookEdition Edition);

    private Dictionary<string, BookEntry> LoadIndex() => LoadIndexAt(Directory);

    private static Dictionary<string, BookEntry> LoadIndexAt(string directory)
    {
        try
        {
            var path = Path.Combine(directory, IndexFile);
            return File.Exists(path)
                ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, BookEntry>>(File.ReadAllText(path), IndexJson) ?? []
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private void SaveIndex(Dictionary<string, BookEntry> index)
    {
        System.IO.Directory.CreateDirectory(Directory);
        var path = Path.Combine(Directory, IndexFile);
        File.WriteAllText(path + ".tmp", System.Text.Json.JsonSerializer.Serialize(index, IndexJson));
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private void SetEntry(string fileName, BookEntry entry)
    {
        var index = LoadIndex();
        index[fileName] = entry;
        SaveIndex(index);
    }

    /// <summary>A scanned book's pages as markdown: the OCR text of each page under its <c>[p. N]</c> marker.</summary>
    internal static string ScannedMarkdown(string title, IReadOnlyList<string> pages)
    {
        var sb = new StringBuilder();
        sb.Append("# ").AppendLine(title).AppendLine();
        sb.AppendLine("The player's own copy of this book, read from scanned pages on their computer (expect some misread words). `[p. N]` marks where page N of the PDF starts.").AppendLine();
        for (var i = 0; i < pages.Count; i++)
        {
            sb.AppendLine($"[p. {i + 1}]").AppendLine();
            var text = pages[i].Replace("\r\n", "\n").Trim();
            if (text.Length > 0)
                sb.AppendLine(text).AppendLine();
        }
        return sb.ToString();
    }

    private static string Plain(string text, string title, string extension)
    {
        text = text.Replace("\r\n", "\n");
        return extension == ".md" && text.TrimStart().StartsWith("# ", StringComparison.Ordinal) ? text : $"# {title}\n\n{text}";
    }

    internal static string SafeName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var name = new string(title.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim(' ', '.');
        return name.Length == 0 ? "manual" : name.Length > 80 ? name[..80].TrimEnd(' ', '.') : name;
    }
}

/// <summary>
/// Turns a PDF into markdown the DM can search: text in reading order (two-column pages included), lines in a larger
/// font as headings, and a <c>[p. N]</c> marker per page so the DM can find its place again.
/// </summary>
internal static class ManualPdf
{
    /// <summary>A line at least this much bigger than the page's body text is a heading; twice as big is a chapter.</summary>
    private const double HeadingRatio = 1.2, ChapterRatio = 1.6;

    public static string ToMarkdown(string path, string title, IProgress<(int Page, int Pages)>? progress, CancellationToken cancellationToken)
    {
        PdfDocument document;
        try
        {
            document = PdfDocument.Open(path);
        }
        catch (PdfDocumentEncryptedException e)
        {
            throw new ManualImportException($"«{Path.GetFileName(path)}» tiene contraseña. Abrilo, guardalo sin protección e importalo de nuevo.", e);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new ManualImportException($"No pude abrir «{Path.GetFileName(path)}» como PDF.", e);
        }

        using (document)
        {
            var sb = new StringBuilder();
            sb.Append("# ").AppendLine(title).AppendLine();
            sb.AppendLine("The player's own copy of this book, imported on their computer. `[p. N]` marks where page N of the PDF starts.").AppendLine();
            var bodySize = 0.0;
            for (var number = 1; number <= document.NumberOfPages; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    AppendPage(sb, document.GetPage(number), number, ref bodySize);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // One unreadable page should not lose the whole book.
                    sb.AppendLine($"[p. {number}]").AppendLine();
                }
                progress?.Report((number, document.NumberOfPages));
            }
            return sb.ToString();
        }
    }

    private static void AppendPage(StringBuilder sb, Page page, int number, ref double bodySize)
    {
        sb.AppendLine($"[p. {number}]").AppendLine();
        var words = page.GetWords(NearestNeighbourWordExtractor.Instance).ToList();
        if (words.Count == 0)
            return;

        // The body size is the most common letter size; a page with little text (a chapter opener) keeps the last one.
        var letters = words.SelectMany(w => w.Letters).Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
        if (letters.Count >= 200 || bodySize <= 0)
            bodySize = letters.GroupBy(l => Math.Round(l.PointSize * 2) / 2).OrderByDescending(g => g.Count()).First().Key;

        var blocks = UnsupervisedReadingOrderDetector.Instance.Get(DocstrumBoundingBoxes.Instance.GetBlocks(words));
        foreach (var block in blocks)
        {
            var paragraph = new StringBuilder();
            string? heading = null;
            var headingLevel = 0;

            void FlushParagraph()
            {
                if (paragraph.Length > 0)
                    sb.AppendLine(Escape(paragraph.ToString())).AppendLine();
                paragraph.Clear();
            }

            void FlushHeading()
            {
                if (heading is not null)
                    sb.Append(new string('#', headingLevel)).Append(' ').AppendLine(heading).AppendLine();
                heading = null;
            }

            foreach (var line in block.TextLines)
            {
                var text = string.Join(' ', line.Words.Select(w => w.Text)).Trim();
                if (text.Length == 0)
                    continue;
                var size = line.Words.SelectMany(w => w.Letters).Where(l => !string.IsNullOrWhiteSpace(l.Value)).Select(l => l.PointSize).DefaultIfEmpty(bodySize).Average();
                var level = bodySize > 0 && text.Length <= 80 && text.Any(char.IsLetter)
                    ? size >= bodySize * ChapterRatio ? 2 : size >= bodySize * HeadingRatio ? 3 : 0
                    : 0;

                if (level > 0)
                {
                    FlushParagraph();
                    // A title that wraps onto a second line stays one heading.
                    if (heading is not null && level == headingLevel)
                        heading += " " + text;
                    else
                    {
                        FlushHeading();
                        heading = text;
                        headingLevel = level;
                    }
                    continue;
                }

                FlushHeading();
                if (paragraph.Length > 0 && paragraph[^1] == '-' && char.IsLower(text[0]))
                    paragraph.Length--; // a word split at the end of the line
                else if (paragraph.Length > 0)
                    paragraph.Append(' ');
                paragraph.Append(text);
            }
            FlushHeading();
            FlushParagraph();
        }
    }

    /// <summary>Keeps body text from reading as markdown headings or heading underlines.</summary>
    private static string Escape(string text) =>
        text.StartsWith('#') || (text.Length >= 3 && (text.All(c => c == '-') || text.All(c => c == '='))) ? "\\" + text : text;
}
