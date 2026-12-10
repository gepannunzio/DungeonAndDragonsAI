namespace DndAi.Core.Ambience;

/// <summary>A problem with the music, in Spanish for the player. It never stops the game.</summary>
public sealed class AmbienceException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Gets a track's file on this PC, downloading it the first time.</summary>
public interface IAmbienceSource
{
    Task<string> EnsureAsync(AmbienceTrack track, IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Plays one piece of music at a time, on and on when it loops. Implemented by the app with Windows' media player, which fades
/// from one piece to the next.
/// </summary>
public interface IMusicPlayer
{
    void Play(string path, bool loop, double volume);

    void SetVolume(double volume);

    void Stop();

    /// <summary>Plays softer while the DM speaks (<paramref name="ducked"/>), and back to the volume after.</summary>
    void SetDucked(bool ducked)
    {
    }
}

/// <summary>Downloads the library's tracks into a folder (<c>%AppData%\DndAi\ambiente</c>), each one once, and only those.</summary>
public sealed class AmbienceInstaller : IAmbienceSource
{
    /// <summary>A track smaller than this is an error page, not music.</summary>
    private const long MinBytes = 100_000;

    private readonly HttpClient _http;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public AmbienceInstaller(string root, HttpClient http)
    {
        Root = root;
        _http = http;
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "ambiente");

    public string Root { get; }

    public string PathOf(AmbienceTrack track) => Path.Combine(Root, track.FileName);

    public async Task<string> EnsureAsync(AmbienceTrack track, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!AmbienceLibrary.Tracks.Contains(track))
            throw new AmbienceException("Esa música no es de la biblioteca de la app.");
        var path = PathOf(track);
        if (File.Exists(path))
            return path;
        await _lock.WaitAsync(cancellationToken);
        var partial = path + ".part";
        try
        {
            if (File.Exists(path))
                return path;
            progress?.Report($"Bajando «{track.Title}» (una sola vez)...");
            Directory.CreateDirectory(Root);
            using var request = new HttpRequestMessage(HttpMethod.Get, track.Url);
            request.Headers.UserAgent.ParseAdd("DndAi/1.0");
            using (var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken))
            {
                if (!response.IsSuccessStatusCode)
                    throw new AmbienceException($"No pude bajar «{track.Title}» ({(int)response.StatusCode}).");
                await using var file = File.Create(partial);
                await response.Content.CopyToAsync(file, cancellationToken);
            }
            if (new FileInfo(partial).Length < MinBytes)
                throw new AmbienceException($"«{track.Title}» no se bajó bien.");
            File.Move(partial, path, overwrite: true);
            return path;
        }
        catch (HttpRequestException ex)
        {
            throw new AmbienceException("No pude bajar la música. Revisá la conexión.", ex);
        }
        finally
        {
            if (File.Exists(partial))
                File.Delete(partial);
            _lock.Release();
        }
    }
}
