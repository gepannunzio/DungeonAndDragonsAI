using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;
using UglyToad.PdfPig.DocumentLayoutAnalysis.ReadingOrderDetector;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;
using UglyToad.PdfPig.Exceptions;

namespace DndAi.Core.Rules;

/// <summary>An imported book, as the settings page lists it.</summary>
public sealed record ManualInfo(string FileName, string Title, long Bytes);

/// <summary>A book the app could not import; the message is in Spanish, for the player.</summary>
public sealed class ManualImportException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The player's own rulebooks for 2024 campaigns (for example their Player's Handbook PDF). Each one is turned into a
/// markdown file in <see cref="Directory"/>, on this computer only: the books are not open content, so the app neither
/// ships them nor sends them anywhere except to the player's own DM, a page at a time when the rules need it.
/// </summary>
public sealed class ManualLibrary
{
    public static readonly IReadOnlyList<string> Extensions = [".pdf", ".md", ".txt"];

    /// <summary>Below this many letters a book is taken to be scanned images, with no text to read.</summary>
    internal const int MinLetters = 500;

    public ManualLibrary(string directory)
    {
        Directory = directory;
    }

    public string Directory { get; }

    public IReadOnlyList<ManualInfo> List()
    {
        if (!System.IO.Directory.Exists(Directory))
            return [];
        return new DirectoryInfo(Directory).GetFiles("*.md")
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => new ManualInfo(f.Name, Path.GetFileNameWithoutExtension(f.Name), f.Length))
            .ToList();
    }

    /// <summary>The books as markdown keyed by file name, for <see cref="SrdIndex"/>.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Read() =>
        List().Select(m => KeyValuePair.Create(m.FileName, File.ReadAllText(Path.Combine(Directory, m.FileName)))).ToList();

    /// <summary>Imports a PDF, markdown or text file, replacing a book of the same name.</summary>
    /// <param name="progress">Pages done and total pages, for a PDF.</param>
    public async Task<ManualInfo> ImportAsync(string sourcePath, IProgress<(int Page, int Pages)>? progress = null, CancellationToken cancellationToken = default)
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

        if (markdown.Count(char.IsLetter) < MinLetters)
            throw new ManualImportException($"No pude sacar texto de «{Path.GetFileName(sourcePath)}». Si es un PDF escaneado (fotos de las páginas), necesitás uno con texto que se pueda seleccionar.");

        System.IO.Directory.CreateDirectory(Directory);
        var fileName = SafeName(title) + ".md";
        var path = Path.Combine(Directory, fileName);
        await File.WriteAllTextAsync(path, markdown, cancellationToken);
        return new ManualInfo(fileName, Path.GetFileNameWithoutExtension(fileName), new FileInfo(path).Length);
    }

    public void Remove(string fileName)
    {
        var path = Path.Combine(Directory, Path.GetFileName(fileName));
        if (File.Exists(path))
            File.Delete(path);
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
