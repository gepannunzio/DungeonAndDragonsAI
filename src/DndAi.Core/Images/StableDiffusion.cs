using System.Globalization;
using System.IO.Compression;
using System.Net;
using DndAi.Core.Dm;

namespace DndAi.Core.Images;

/// <summary>Which build of the image engine runs: CUDA for NVIDIA cards, Vulkan for the rest.</summary>
public enum ImageBackend
{
    Cuda,
    Vulkan,
}

/// <param name="Bytes">The file's exact size, to tell a finished download from a cut one.</param>
public sealed record ImageModelFile(string Name, string Url, long Bytes);

/// <summary>
/// The image engine is stable-diffusion.cpp (MIT, leejet/stable-diffusion.cpp) running FLUX.2 klein 4B (Apache 2.0)
/// on the player's graphics card. Klein can take reference images, which is how a scene keeps the party's faces from
/// their portraits. It runs with no internet once its files are there. Nothing is shipped with the app: the
/// engine and the model are downloaded the first time a picture is made. Every file is pinned to a release or a commit.
/// </summary>
public static class StableDiffusion
{
    public const string Release = "master-940-1da55eb";

    private const string ReleaseUrl = "https://github.com/leejet/stable-diffusion.cpp/releases/download/" + Release;

    public static string EngineUrl(ImageBackend backend) =>
        $"{ReleaseUrl}/sd-master-1da55eb-bin-win-{(backend == ImageBackend.Cuda ? "cuda12" : "vulkan")}-x64.zip";

    /// <summary>The CUDA libraries the CUDA build needs, released next to it.</summary>
    public const string CudaRuntimeUrl = ReleaseUrl + "/cudart-sd-bin-win-cu12-x64.zip";

    /// <summary>FLUX.2 klein 4B: the diffusion model, its text encoder (Qwen3 4B) and the FLUX.2 autoencoder. About 7.1 GB.</summary>
    public static readonly ImageModelFile DiffusionModel = new("flux-2-klein-4b-Q8_0.gguf",
        "https://huggingface.co/leejet/FLUX.2-klein-4B-GGUF/resolve/3b1f5a9dc3abb32238b053aeb3d823c30afdacbd/flux-2-klein-4b-Q8_0.gguf", 4300629440);

    public static readonly ImageModelFile TextEncoder = new("Qwen3-4B-Q4_K_M.gguf",
        "https://huggingface.co/unsloth/Qwen3-4B-GGUF/resolve/22c9fc8a8c7700b76a1789366280a6a5a1ad1120/Qwen3-4B-Q4_K_M.gguf", 2497281312);

    public static readonly ImageModelFile Autoencoder = new("flux2-vae.safetensors",
        "https://huggingface.co/Comfy-Org/flux2-klein-4B/resolve/533c4cbc3d3b89af1743d9466c434e89810391c0/split_files/vae/flux2-vae.safetensors", 336211292);

    public static readonly IReadOnlyList<ImageModelFile> ModelFiles = [DiffusionModel, TextEncoder, Autoencoder];

    /// <summary>What a first download takes on disk, with room for the engine.</summary>
    public static long DownloadBytes => ModelFiles.Sum(f => f.Bytes) + 1_000_000_000L;

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "imagenes-motor");

    public static ImageBackend ParseBackend(string? id) =>
        string.Equals(id, "vulkan", StringComparison.OrdinalIgnoreCase) ? ImageBackend.Vulkan : ImageBackend.Cuda;

    public static string BackendId(ImageBackend backend) => backend == ImageBackend.Vulkan ? "vulkan" : "cuda";

    internal static string Gigabytes(long bytes) => (bytes / 1e9).ToString("0.0", CultureInfo.GetCultureInfo("es-AR")) + " GB";
}

/// <summary>A problem making a picture, in Spanish for the player. It never stops the game: the story is still in the chat.</summary>
public sealed class ImageException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Downloads the image engine and model into a folder, once. Cut downloads pick up where they stopped.</summary>
public sealed class ImageEngineInstaller
{
    private const string ReadyMarker = ".listo";
    private static readonly TimeSpan StallTimeout = TimeSpan.FromMinutes(1);

    private readonly HttpClient _http;
    private readonly Func<string, long> _freeSpace;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly IReadOnlyList<ImageModelFile> _files;

    /// <param name="http">Should have no overall timeout: the model takes a long while to download. A stalled download is stopped after a minute.</param>
    /// <param name="freeSpace">Free bytes on the drive of a folder; tests pass their own.</param>
    /// <param name="files">The model's files; tests pass small ones with the same names.</param>
    public ImageEngineInstaller(string root, HttpClient http, Func<string, long>? freeSpace = null, IReadOnlyList<ImageModelFile>? files = null)
    {
        _files = files ?? StableDiffusion.ModelFiles;
        Root = root;
        _http = http;
        _freeSpace = freeSpace ?? (path => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace);
    }

    public string Root { get; }

    public string EngineDirectory(ImageBackend backend) => Path.Combine(Root, "motor-" + StableDiffusion.BackendId(backend));

    public string ModelPath(ImageModelFile file) => Path.Combine(Root, "modelo", file.Name);

    /// <summary>The engine's command-line program. Newer releases call it sd-cli.exe, older ones sd.exe.</summary>
    public string? Executable(ImageBackend backend)
    {
        var folder = EngineDirectory(backend);
        if (!File.Exists(Path.Combine(folder, ReadyMarker)))
            return null;
        foreach (var name in new[] { "sd-cli.exe", "sd.exe" })
        {
            var found = Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories).FirstOrDefault();
            if (found is not null)
                return found;
        }
        return null;
    }

    public bool IsReady(ImageBackend backend) =>
        Executable(backend) is not null && _files.All(f => IsComplete(ModelPath(f), f.Bytes));

    private static bool IsComplete(string path, long bytes) => File.Exists(path) && new FileInfo(path).Length == bytes;

    /// <summary>Gets whatever is missing. Reports what it is doing, in Spanish, for the picture's status line.</summary>
    public async Task EnsureAsync(ImageBackend backend, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (IsReady(backend))
            return;
        await _lock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Root);
            var missing = _files.Where(f => !IsComplete(ModelPath(f), f.Bytes)).ToList();
            var needed = missing.Sum(f => f.Bytes - PartialLength(ModelPath(f))) + (Executable(backend) is null ? 1_000_000_000L : 0);
            if (needed > 0 && _freeSpace(Root) < needed + 500_000_000L)
                throw new ImageException($"No hay lugar para el motor de imágenes: necesita unos {StableDiffusion.Gigabytes(needed)} libres en el disco de {Root}.");

            if (Executable(backend) is null)
                await InstallEngineAsync(backend, progress, cancellationToken);
            for (var i = 0; i < missing.Count; i++)
            {
                var file = missing[i];
                var label = $"Bajando el modelo de imágenes, parte {i + 1} de {missing.Count} ({StableDiffusion.Gigabytes(file.Bytes)}, una sola vez)";
                await DownloadAsync(file.Url, ModelPath(file), label, progress, cancellationToken, file.Bytes);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task InstallEngineAsync(ImageBackend backend, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var folder = EngineDirectory(backend);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        var zips = new List<(string Url, string Label)> { (StableDiffusion.EngineUrl(backend), "Bajando el motor de imágenes (una sola vez)") };
        if (backend == ImageBackend.Cuda)
            zips.Add((StableDiffusion.CudaRuntimeUrl, "Bajando las librerías de NVIDIA (una sola vez)"));
        foreach (var (url, label) in zips)
        {
            var zip = Path.Combine(Root, Path.GetFileName(new Uri(url).LocalPath));
            await DownloadAsync(url, zip, label, progress, cancellationToken);
            try
            {
                ZipFile.ExtractToDirectory(zip, folder, overwriteFiles: true);
            }
            catch (InvalidDataException ex)
            {
                throw new ImageException("El motor de imágenes se bajó dañado. Probá de nuevo.", ex);
            }
            finally
            {
                File.Delete(zip);
            }
        }
        // Written last, so an engine cut halfway through is never taken for a finished one.
        File.WriteAllText(Path.Combine(folder, ReadyMarker), StableDiffusion.Release);
        if (Executable(backend) is null)
            throw new ImageException("El motor de imágenes se bajó, pero no encontré sd-cli.exe adentro.");
    }

    private static long PartialLength(string path) => File.Exists(path + ".part") ? new FileInfo(path + ".part").Length : 0;

    /// <summary>
    /// Downloads to a ".part" file and renames it when done. A ".part" left by a cut download is continued, not started over.
    /// </summary>
    private async Task DownloadAsync(string url, string path, string label, IProgress<string>? progress, CancellationToken cancellationToken, long? expected = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var partial = path + ".part";
        var have = PartialLength(path);
        if (expected is { } size && have > size)
        {
            File.Delete(partial);
            have = 0;
        }
        progress?.Report(label + "...");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (have > 0)
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                File.Delete(partial);
                throw new ImageException("Una descarga quedó a medias y no se pudo seguir. Probá de nuevo.");
            }
            if (!response.IsSuccessStatusCode)
                throw new ImageException($"No pude bajar {Path.GetFileName(path)} ({(int)response.StatusCode}). Revisá la conexión y probá de nuevo.");
            // A server that ignores the range sends the whole file again.
            var append = have > 0 && response.StatusCode == HttpStatusCode.PartialContent;
            if (!append)
                have = 0;
            var total = expected ?? (response.Content.Headers.ContentLength is { } length ? have + length : (long?)null);

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var file = new FileStream(partial, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                var written = have;
                var shown = -1;
                while (true)
                {
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    stall.CancelAfter(StallTimeout);
                    int read;
                    try
                    {
                        read = await source.ReadAsync(buffer, stall.Token);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new ImageException("La descarga se trabó. Revisá la conexión y probá de nuevo: sigue desde donde quedó.");
                    }
                    if (read == 0)
                        break;
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    written += read;
                    if (total is > 0 && (int)(written * 100 / total.Value) is var percent && percent != shown)
                    {
                        shown = percent;
                        progress?.Report($"{label}... {percent}%");
                    }
                }
            }
            if (expected is { } want && new FileInfo(partial).Length != want)
            {
                if (new FileInfo(partial).Length > want)
                    File.Delete(partial);
                throw new ImageException($"La descarga de {Path.GetFileName(path)} quedó incompleta. Probá de nuevo: sigue desde donde quedó.");
            }
            File.Move(partial, path, overwrite: true);
        }
        catch (HttpRequestException ex)
        {
            throw new ImageException("No pude bajar el motor de imágenes. Revisá la conexión y probá de nuevo.", ex);
        }
        catch (IOException ex)
        {
            throw new ImageException($"No pude guardar {Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }
}

/// <summary>Makes the pictures the DM asks for.</summary>
public interface IImageGenerator
{
    /// <summary>Makes the picture and saves it as a PNG at <paramref name="outputPath"/>. The first time, it downloads the engine.</summary>
    /// <param name="references">Portraits of the characters in the picture, so they look the same as in them.</param>
    Task GenerateAsync(ImageRequest request, string outputPath, ImageBackend backend, IReadOnlyList<string>? references = null,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}

/// <summary>Runs stable-diffusion.cpp's command-line program, one picture at a time, since they all share the graphics card.</summary>
public sealed class StableDiffusionGenerator : IImageGenerator
{
    /// <summary>Said before every prompt, so all the pictures in a campaign look like one book's illustrations.</summary>
    public const string SceneStyle = "Fantasy tabletop roleplaying game illustration, painterly digital art, cinematic lighting, rich detail, no text, no letters. ";

    public const string PortraitStyle = "Fantasy tabletop roleplaying game character portrait, painterly digital art, head and shoulders, dramatic lighting, dark plain background, no text, no letters. ";

    /// <summary>A board's picture: the place from straight above, empty, so the grid and the tokens go on it.</summary>
    public const string MapStyle = "Top-down battle map for a fantasy tabletop roleplaying game, seen from directly above, flat orthographic view, painterly digital art, even soft lighting, clear floor, walls and doors, no people, no creatures, no grid, no text, no letters. ";

    /// <summary>The party's map of the land: drawn like an old map, with no writing (the app writes the places' names).</summary>
    public const string RegionStyle = "Hand-drawn fantasy map of a region for a tabletop roleplaying game, seen from above, ink and watercolor on aged parchment, coasts, rivers, forests, hills, mountains, roads and small settlements drawn as little pictures, no labels, no text, no letters, no compass rose. ";

    /// <summary>Said when the scene has portraits to follow.</summary>
    public const string ReferenceNote = "The people from the reference images appear in this scene with the same faces, hair, clothes and gear. ";

    private readonly ImageEngineInstaller _installer;
    private readonly IClaudeCliRunner _runner;
    private readonly SemaphoreSlim _gpu = new(1, 1);

    /// <param name="runner">Runs the engine; the same process runner the DM engine uses.</param>
    public StableDiffusionGenerator(ImageEngineInstaller installer, IClaudeCliRunner runner)
    {
        _installer = installer;
        _runner = runner;
    }

    public static (int Width, int Height) Size(ImageKind kind) => kind switch
    {
        ImageKind.Portrait => (640, 832),
        // Boards are wider than tall more often than not, but not by as much as a scene; the board stretches it to its grid.
        ImageKind.Map or ImageKind.Region => (1024, 768),
        _ => (1024, 576),
    };

    /// <summary>The art style said before the prompt.</summary>
    public static string StyleOf(ImageKind kind) => kind switch
    {
        ImageKind.Portrait => PortraitStyle,
        ImageKind.Map => MapStyle,
        ImageKind.Region => RegionStyle,
        _ => SceneStyle,
    };

    public async Task GenerateAsync(ImageRequest request, string outputPath, ImageBackend backend, IReadOnlyList<string>? references = null,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        var portraits = (references ?? []).Where(File.Exists).ToList();
        await _installer.EnsureAsync(backend, progress, cancellationToken);
        if (!_gpu.Wait(0))
        {
            progress?.Report("Esperando a que termine la otra imagen...");
            await _gpu.WaitAsync(cancellationToken);
        }
        try
        {
            progress?.Report("Dibujando...");
            var exe = _installer.Executable(backend)!;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
            var temporary = outputPath + ".tmp.png";
            var (width, height) = Size(request.Kind);
            var style = StyleOf(request.Kind);
            var arguments = new List<string>
            {
                "--diffusion-model", _installer.ModelPath(StableDiffusion.DiffusionModel),
                "--llm", _installer.ModelPath(StableDiffusion.TextEncoder),
                "--vae", _installer.ModelPath(StableDiffusion.Autoencoder),
                "--prompt", style + (portraits.Count > 0 ? ReferenceNote : "") + request.Prompt,
                "--cfg-scale", "1.0",
                "--steps", "4",
                "--width", width.ToString(CultureInfo.InvariantCulture),
                "--height", height.ToString(CultureInfo.InvariantCulture),
                "--seed", request.Seed.ToString(CultureInfo.InvariantCulture),
                // Keeps the weights in system memory and moves them to the card as needed, so 6 GB cards work too.
                "--offload-to-cpu",
                "--diffusion-fa",
                "--output", temporary,
            };
            foreach (var portrait in portraits)
                arguments.AddRange(["--ref-image", portrait]);
            ClaudeCliResult result;
            try
            {
                result = await _runner.RunAsync(new ClaudeCliRequest(exe, arguments, "", Path.GetDirectoryName(exe)!), cancellationToken);
            }
            catch (DmModelException ex) when (ex.Retryable)
            {
                throw new ImageException("La imagen tardó demasiado y la corté. Probá de nuevo.", ex);
            }
            catch (DmModelException ex)
            {
                throw new ImageException("No pude arrancar el motor de imágenes.", ex);
            }
            if (result.ExitCode != 0 || !File.Exists(temporary))
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
                var hint = backend == ImageBackend.Cuda ? " Si tu placa no es NVIDIA, elegí \"Otra placa\" en Configuración." : "";
                throw new ImageException("No pude dibujar la imagen." + hint + LastLine(result));
            }
            File.Move(temporary, outputPath, overwrite: true);
        }
        finally
        {
            _gpu.Release();
        }
    }

    private static string LastLine(ClaudeCliResult result)
    {
        var text = result.Stderr.Trim().Length > 0 ? result.Stderr : result.Stdout;
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return line is null ? "" : " (" + (line.Length > 200 ? line[..200] : line) + ")";
    }
}
