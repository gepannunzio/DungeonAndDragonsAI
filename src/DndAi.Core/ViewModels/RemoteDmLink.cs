using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The remote DM's line to the host's app, which keeps the campaign: commands go one at a time and in order (a line, then the
/// board it speaks of), a command too big for one request goes in pieces, and pictures come and go through the room.
/// </summary>
public sealed class RemoteDmLink
{
    private readonly Func<LobbyDmCommand, CancellationToken, Task<LobbyDmResult>> _send;
    private readonly Func<string, CancellationToken, Task<byte[]?>> _image;
    private readonly Func<byte[], CancellationToken, Task<string?>> _upload;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();

    /// <summary>The largest command sent whole; a bigger one goes in pieces of <see cref="LobbyHost.ChunkPiece"/>.</summary>
    public const int MaxWhole = 12_000;

    /// <param name="send">Sends one command to the host (the "dm" request).</param>
    /// <param name="image">Brings a picture of the table from the host's PC.</param>
    /// <param name="upload">Takes a picture from this PC to the host's (for a line); returns its name there.</param>
    /// <param name="folder">Where the copy of the table's pictures is kept on this PC.</param>
    public RemoteDmLink(Func<LobbyDmCommand, CancellationToken, Task<LobbyDmResult>> send, Func<string, CancellationToken, Task<byte[]?>> image,
        Func<byte[], CancellationToken, Task<string?>> upload, string folder, string notebookRoot)
    {
        _send = send;
        _image = image;
        _upload = upload;
        _root = folder;
        Folder = folder;
        NotebookRoot = notebookRoot;
    }

    private readonly string _root;

    /// <summary>Where this table's pictures are kept on this PC: one folder per campaign, once it came.</summary>
    public string Folder { get; private set; }

    public void UseCampaign(Guid id) => Folder = Path.Combine(_root, "dm-" + id.ToString("N"));

    /// <summary>Where the copy of the campaign's notebook is kept on this PC while this DM runs the game.</summary>
    public string NotebookRoot { get; }

    /// <summary>Something the host refused or a dropped connection, in Spanish, for the table's status line.</summary>
    public event Action<string>? Failed;

    /// <summary>Who plays whom, as the host's table says it.</summary>
    public string Players { get; set; } = "";

    /// <summary>The players at the table with their green dots, as the DM's player app last heard (the host's people but the DM).</summary>
    public IReadOnlyList<LobbyPerson> People { get; set; } = [];

    /// <summary>Tells the host this DM is writing (null: the table; a character: its private channel). Set by the DM's player app.</summary>
    public Func<bool, string?, Task>? Typing { get; set; }

    public Task TypingAsync(bool on, string? channel) => Typing?.Invoke(on, channel) ?? Task.CompletedTask;

    public CancellationToken Stopping => _stop.Token;

    public void Stop() => _stop.Cancel();

    /// <summary>Sends a command now, waiting for its turn after the ones queued before it.</summary>
    public async Task<LobbyDmResult> SendAsync(LobbyDmCommand command, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return await SendLockedAsync(command, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Runs work that talks to the host while nothing else does (a sync, or a line and where it went).</summary>
    public async Task<T> ExclusiveAsync<T>(Func<Func<LobbyDmCommand, Task<LobbyDmResult>>, Task<T>> work)
    {
        await _gate.WaitAsync(_stop.Token);
        try
        {
            return await work(c => SendLockedAsync(c, _stop.Token));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Sends a command after the ones before it without waiting; a refusal shows in the status line.</summary>
    public void Queue(LobbyDmCommand command, Action<LobbyDmResult>? done = null) => _ = QueueAsync(command, done);

    private async Task QueueAsync(LobbyDmCommand command, Action<LobbyDmResult>? done)
    {
        try
        {
            var result = await SendAsync(command, _stop.Token);
            if (result.Error is { } error)
                Failed?.Invoke(error);
            done?.Invoke(result);
        }
        catch (LobbyException ex)
        {
            Failed?.Invoke(ex.Message);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<LobbyDmResult> SendLockedAsync(LobbyDmCommand command, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(command, LobbyRpc.Json);
        if (json.Length <= MaxWhole)
            return await _send(command, cancellationToken);
        if (json.Length > LobbyHost.MaxChunked)
            return new("Es demasiado para mandarlo a la PC del anfitrión.");
        LobbyDmResult last = new();
        for (var offset = 0; offset < json.Length; offset += LobbyHost.ChunkPiece)
        {
            var piece = json.Substring(offset, Math.Min(LobbyHost.ChunkPiece, json.Length - offset));
            last = await _send(new LobbyDmCommand("chunk", piece, Offset: offset, Total: json.Length), cancellationToken);
            if (last.Error is not null)
                return last;
        }
        return last;
    }

    /// <summary>Claude on the host's PC, for this DM's table (its <c>assistant</c>): the request goes whole and the answer comes back.</summary>
    public async Task<string> AssistAsync(Dm.AssistantRequest request, CancellationToken cancellationToken)
    {
        LobbyDmResult result;
        try
        {
            result = await SendAsync(new LobbyDmCommand("assist-raw", JsonSerializer.Serialize(request, LobbyRpc.Json)), cancellationToken);
        }
        catch (LobbyException ex)
        {
            throw new Dm.DmModelException(ex.Message, ex);
        }
        return result.Error is { } error ? throw new Dm.DmModelException(error) : result.Text ?? "";
    }

    /// <summary>A picture drawn by the image engine on the host's PC; returns where it is on this PC, or why not.</summary>
    /// <param name="map">The board's map (drawn from straight above), not a scene.</param>
    public async Task<(string? Path, string? Error)> DrawAsync(string prompt, string title, CancellationToken cancellationToken = default,
        Images.ImageKind kind = Images.ImageKind.Scene)
    {
        try
        {
            var name = kind switch { Images.ImageKind.Map => "map", Images.ImageKind.Region => "region", _ => null };
            var result = await SendAsync(new LobbyDmCommand("draw", prompt, Label: title, Name: name), cancellationToken);
            if (result.Error is { } error)
                return (null, error);
            return result.Text is { } key && await FetchAsync(key, cancellationToken: cancellationToken) is { } path
                ? (path, null) : (null, "No pude traer la imagen de la PC del anfitrión.");
        }
        catch (LobbyException ex)
        {
            return (null, ex.Message);
        }
    }

    /// <summary>Brings a picture of the table to this PC once; returns where it is, or null.</summary>
    public async Task<string?> FetchAsync(string key, string? local = null, CancellationToken cancellationToken = default)
    {
        if (!Images.ImageFiles.FileName().IsMatch(key))
            return null;
        var path = local ?? Path.Combine(Folder, key);
        if (local is null && File.Exists(path))
            return path;
        var part = "";
        try
        {
            if (await _image(key, cancellationToken) is not { } bytes)
                return null;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Written apart and then put in place, so the screen never reads half a picture and a newer one replaces it whole.
            part = Images.ImageFiles.PartOf(path);
            await File.WriteAllBytesAsync(part, bytes, cancellationToken);
            Images.ImageFiles.Replace(part, path);
            return path;
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException)
        {
            Images.ImageFiles.TryDelete(part);
            return null;
        }
        catch (OperationCanceledException)
        {
            Images.ImageFiles.TryDelete(part);
            throw;
        }
    }

    /// <summary>Takes a picture to the host's PC and keeps a copy here under the same name; returns the name, or null.</summary>
    public async Task<string?> UploadAsync(byte[] bytes, CancellationToken cancellationToken = default)
    {
        if (await _upload(bytes, cancellationToken) is not { } key || !Images.ImageFiles.FileName().IsMatch(key))
            return null;
        Directory.CreateDirectory(Folder);
        await File.WriteAllBytesAsync(Path.Combine(Folder, key), bytes, cancellationToken);
        return key;
    }

    /// <summary>The campaign as the host keeps it, brought in pieces.</summary>
    public async Task<Campaign> LoadCampaignAsync(CancellationToken cancellationToken = default)
    {
        var text = new System.Text.StringBuilder();
        while (true)
        {
            var piece = await SendAsync(new LobbyDmCommand("campaign", Offset: text.Length), cancellationToken);
            if (piece.Error is { } error)
                throw new LobbyException(error);
            text.Append(piece.Text);
            if (piece.Total is not { } total || text.Length >= total || string.IsNullOrEmpty(piece.Text))
                break;
        }
        Campaign? campaign;
        try
        {
            campaign = JsonSerializer.Deserialize<Campaign>(text.ToString(), CampaignCopy.Options);
        }
        catch (JsonException)
        {
            campaign = null;
        }
        if (campaign is null)
            throw new LobbyException("La campaña llegó mal. Volvé a entrar.");
        UseCampaign(campaign.Id);
        return campaign;
    }
}

/// <summary>How the host sends the remote DM its campaign: the saved file's JSON, on one line.</summary>
public static class CampaignCopy
{
    public static readonly JsonSerializerOptions Options = new(JsonCampaignStore.JsonOptions) { WriteIndented = false };

    /// <summary>The longest piece of the campaign one answer carries.</summary>
    public const int Piece = 60_000;
}
