using System.IO;
using DndAi.Core.Rules;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace DndAi.App;

/// <summary>
/// Reads scanned books with what Windows already has: its PDF renderer draws each page and its text recognition (in the
/// languages installed for the user, Spanish and English on most Spanish PCs) reads it. Nothing leaves the PC.
/// </summary>
public sealed class WindowsScannedPdfReader : IScannedPdfReader
{
    /// <summary>Wide enough for small print, under the recognizer's limit.</summary>
    private const double TargetWidth = 2000;

    private readonly OcrEngine _engine;

    private WindowsScannedPdfReader(OcrEngine engine) => _engine = engine;

    /// <summary>Null when Windows has no text recognition language installed.</summary>
    public static WindowsScannedPdfReader? TryCreate()
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                ?? OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(e => e is not null);
            return engine is null ? null : new WindowsScannedPdfReader(engine);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<string>> ReadPagesAsync(string path, IProgress<(int Page, int Pages)>? progress, CancellationToken cancellationToken)
    {
        PdfDocument pdf;
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
            pdf = await PdfDocument.LoadFromFileAsync(file);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw new ManualImportException($"Windows no pudo abrir «{Path.GetFileName(path)}» para leer sus páginas.", e);
        }

        var pages = new List<string>((int)pdf.PageCount);
        for (uint i = 0; i < pdf.PageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                pages.Add(await ReadPageAsync(pdf, i));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One page that does not render should not lose the whole book.
                pages.Add("");
            }
            progress?.Report(((int)i + 1, (int)pdf.PageCount));
        }
        return pages;
    }

    private async Task<string> ReadPageAsync(PdfDocument pdf, uint index)
    {
        using var page = pdf.GetPage(index);
        var size = page.Size;
        var max = OcrEngine.MaxImageDimension;
        var scale = Math.Min(TargetWidth / Math.Max(1, size.Width), max / Math.Max(1, Math.Max(size.Width, size.Height)));
        using var stream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, new PdfPageRenderOptions
        {
            DestinationWidth = (uint)Math.Max(1, Math.Floor(size.Width * scale)),
            DestinationHeight = (uint)Math.Max(1, Math.Floor(size.Height * scale)),
        });
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await _engine.RecognizeAsync(bitmap);
        return string.Join("\n", result.Lines.Select(l => l.Text));
    }
}
