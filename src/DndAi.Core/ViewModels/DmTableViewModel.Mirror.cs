using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Notebook;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The remote DM's side: this table runs on the copy of the campaign the host sent, exactly as on the host's PC, and every
/// line, roll, board and approval also goes to the host's app (which keeps the campaign and publishes it to the players).
/// What the host's table gets (players' lines, rolls, requests, new characters, portraits) comes back with <see cref="SyncAsync"/>.
/// </summary>
public sealed partial class DmTableViewModel
{
    private readonly RemoteDmLink? _remote;

    /// <summary>How many of the host's lines this copy has taken, and which of them were this DM's own.</summary>
    private int _hostSeen;

    private readonly HashSet<int> _mine = [];

    /// <summary>The last of the players' requests this copy took.</summary>
    private long _lastEvent;

    private readonly Dictionary<string, string> _portraitVersions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// One portrait file at a time on this PC: a sync bringing a portrait from the host and this DM keeping the one they just
    /// sent would otherwise write the same file at once (Windows refuses the second), and the newest must be written last.
    /// </summary>
    private readonly SemaphoreSlim _portraitFiles = new(1, 1);

    private bool _syncing;
    private bool _syncAgain;

    /// <summary>This table runs the game from a player's PC: the campaign, the room and Claude are on the host's.</summary>
    public bool IsRemoteDm => _remote is not null;

    public string RemoteDmBanner => _remote is null ? "" :
        "Dirigís desde tu PC: la campaña, la sala y Claude siguen en la PC del anfitrión, que guarda todo lo que hacés acá.";

    private void StartMirror(RemoteDmLink remote)
    {
        _hostSeen = Campaign.Table.Count;
        remote.Failed += message => Status = message;
        Notebook.Saved += SendNotebook;
    }

    /// <summary>Brings the campaign's notebook and what is new at the host; the table is ready after it.</summary>
    public async Task StartRemoteAsync()
    {
        if (_remote is null)
            return;
        if (_notebookStore is not null)
        {
            try
            {
                foreach (var section in NotebookSections.All)
                {
                    var read = await _remote.SendAsync(new LobbyDmCommand("notebook-read", Section: section), _remote.Stopping);
                    if (read.Error is null)
                        _notebookStore.Write(Campaign.Id, section, read.Text ?? "");
                }
                Notebook.Refresh();
            }
            catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException)
            {
                Status = $"No pude traer el cuaderno: {ex.Message}";
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
        await SyncAsync();
        await BringBoardPictureAsync();
        await BringRegionPictureAsync();
    }

    /// <summary>The board's picture is on the host's PC: this DM's app brings it before drawing it.</summary>
    private async Task BringBoardPictureAsync()
    {
        if (_remote is null || BoardEditor.State?.Background is not { } key || _images.PathOf(key) is not null)
            return;
        try
        {
            if (await _remote.FetchAsync(key, cancellationToken: _remote.Stopping) is not null)
                BoardEditor.Board.RefreshPictures();
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>The host's table has something new: lines, the players' requests, characters, portraits.</summary>
    public async Task SyncAsync()
    {
        if (_remote is null)
            return;
        if (_syncing)
        {
            _syncAgain = true;
            return;
        }
        _syncing = true;
        try
        {
            bool more;
            do
            {
                _syncAgain = false;
                var sync = await _remote.ExclusiveAsync(async send =>
                {
                    var answer = await send(new LobbyDmCommand("sync", Offset: _hostSeen, Ack: _lastEvent, Members: Campaign.Party.Count));
                    if (answer.Error is { } error)
                    {
                        Status = error;
                        return null;
                    }
                    var got = JsonSerializer.Deserialize<RemoteDmSync>(answer.Text ?? "null", LobbyRpc.Json);
                    if (got is not null)
                        await TakeLinesAsync(got);
                    return got;
                });
                if (sync is null)
                    return;
                // Outside the line to the host: approving or answering a request sends lines of its own.
                foreach (var e in sync.Events.Where(e => e.Seq > _lastEvent).OrderBy(e => e.Seq))
                {
                    _lastEvent = e.Seq;
                    HandleEvent(e.Message);
                }
                await TakePortraitsAsync(sync.Portraits);
                _remote.Players = sync.Players;
                OnPropertyChanged(nameof(Players));
                more = sync.More;
            }
            while (more || _syncAgain);
        }
        catch (Exception ex) when (ex is LobbyException or JsonException)
        {
            Status = ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>The host's new lines (not this DM's own), in its order, with their pictures, and the characters that joined.</summary>
    private async Task TakeLinesAsync(RemoteDmSync sync)
    {
        foreach (var character in sync.NewMembers)
        {
            if (Campaign.Party.Any(c => string.Equals(c.Name, character.Name, StringComparison.OrdinalIgnoreCase)))
                continue;
            var sheet = new CharacterSheetViewModel(character);
            Campaign.Party.Add(character);
            Party.Add(sheet);
            Channels.Insert(Channels.Count - 1, new TableChannelViewModel(character.Name, character.Name));
            if (!ReferenceEquals(_images, ImageStudio.None))
                sheet.OwnPortraitChooser = path => SendPortraitAsync(sheet, path);
        }
        if (sync.NewMembers.Count > 0)
        {
            OnPropertyChanged(nameof(HasParty));
            OnPropertyChanged(nameof(HandoutTargets));
            SelectedMember ??= Party.FirstOrDefault();
        }
        for (var i = 0; i < sync.Messages.Count; i++)
        {
            if (_mine.Remove(sync.From + i))
                continue;
            var message = sync.Messages[i];
            foreach (var key in new[] { message.Image, message.Handout?.Image }.OfType<string>())
                await _remote!.FetchAsync(key, cancellationToken: _remote.Stopping);
            Replay(message);
            Show(message);
            if (message.Kind is TableMessageKind.Sheet or TableMessageKind.LevelUp
                && (message.Sheet?.Name ?? message.NewSheet?.Name) is { } name && SheetOf(name) is { } changed)
            {
                if (SelectedMember == changed)
                    SheetEditor.Load(changed.Character);
                BoardEditor.SyncCharacter(changed.Character);
            }
        }
        _hostSeen = Math.Max(_hostSeen, sync.From + sync.Messages.Count);
    }

    /// <summary>The portraits the players brought, as the host keeps them.</summary>
    private async Task TakePortraitsAsync(IReadOnlyDictionary<string, string> portraits)
    {
        var changed = false;
        foreach (var (name, file) in portraits)
        {
            if (_portraitVersions.GetValueOrDefault(name) == file || file.Split('|') is not [var key, _])
                continue;
            await _portraitFiles.WaitAsync(_remote!.Stopping);
            try
            {
                if (await _remote.FetchAsync(key, Path.Combine(_remote.Folder, key), _remote.Stopping) is null)
                    continue;
            }
            finally
            {
                _portraitFiles.Release();
            }
            _portraitVersions[name] = file;
            changed = true;
        }
        if (changed)
        {
            _images.ShowOwnPortraits(Party);
            BoardEditor.Board.RefreshPictures();
        }
    }

    /// <summary>A line of this DM's goes to the host's table, which keeps it and shows it to the players.</summary>
    private void SendLine(TableMessage message)
    {
        var json = JsonSerializer.Serialize(message, LobbyRpc.Json);
        _ = SendExclusiveAsync(async send =>
        {
            var answer = await send(new LobbyDmCommand("post", json));
            if (answer.Index is { } index)
                _mine.Add(index);
            else if (answer.Error is { } error)
                Status = $"La PC del anfitrión no tomó la línea: {error}";
        }, error => Status = $"La PC del anfitrión no tomó la línea: {error}");
    }

    private async Task SendExclusiveAsync(Func<Func<LobbyDmCommand, Task<LobbyDmResult>>, Task> work, Action<string>? failed = null)
    {
        try
        {
            await _remote!.ExclusiveAsync(async send =>
            {
                await work(send);
                return 0;
            });
        }
        catch (LobbyException ex)
        {
            (failed ?? (m => Status = m))(ex.Message);
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>A picture from this PC for the DM's next message: it goes to the host's PC first, where the line will be kept.</summary>
    private async Task AttachRemoteFileAsync(string path)
    {
        try
        {
            var bytes = ImageFiles.Read(path);
            Status = "Subiendo la imagen…";
            if (await _remote!.UploadAsync(bytes, _remote.Stopping) is not { } key)
            {
                Status = "No pude subir la imagen.";
                return;
            }
            AttachedImage = ChatImageViewModel.ForFile(Path.Combine(_remote.Folder, key), Path.GetFileNameWithoutExtension(path));
            Status = null;
        }
        catch (ImageImportException ex)
        {
            Status = ex.Message;
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException)
        {
            Status = $"No pude subir la imagen: {ex.Message}";
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>A portrait the DM brings for a character: kept on the host's PC, which shows it to that character's player.</summary>
    private async Task<string?> SendPortraitAsync(CharacterSheetViewModel sheet, string path)
    {
        try
        {
            var bytes = ImageFiles.Read(path);
            if (await _remote!.UploadAsync(bytes, _remote.Stopping) is not { } key)
                return "No pude subir la imagen.";
            var answer = await _remote.SendAsync(new LobbyDmCommand("portrait", Image: key, Character: sheet.Character.Name), _remote.Stopping);
            if (answer.Error is { } error)
                return error;
            await _portraitFiles.WaitAsync(_remote.Stopping);
            try
            {
                sheet.Portrait = _images.SetOwnPortrait(sheet.Character.Name, bytes);
            }
            finally
            {
                _portraitFiles.Release();
            }
            BoardEditor.Board.RefreshPictures();
            return null;
        }
        catch (ImageImportException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return $"No pude subir la imagen: {ex.Message}";
        }
    }

    /// <summary>
    /// A portrait the DM brings for a creature's tokens (or takes away, with no path): kept on the host's PC, which shows it to the
    /// players, and here.
    /// </summary>
    private async Task<string?> SendCreaturePortraitAsync(string creature, string? path)
    {
        try
        {
            var bytes = path is null ? null : ImageFiles.Read(path);
            string? key = null;
            if (bytes is not null && (key = await _remote!.UploadAsync(bytes, _remote.Stopping)) is null)
                return "No pude subir la imagen.";
            var answer = await _remote!.SendAsync(new LobbyDmCommand("creature-portrait", Image: key, Name: creature), _remote.Stopping);
            if (answer.Error is { } error)
                return error;
            var name = ImageStudio.CreaturePortraitName(creature);
            await _portraitFiles.WaitAsync(_remote.Stopping);
            try
            {
                if (bytes is null)
                    _images.RemoveOwnPortrait(name);
                else
                    _images.SetOwnPortrait(name, bytes);
            }
            finally
            {
                _portraitFiles.Release();
            }
            BoardEditor.Board.RefreshPictures();
            return null;
        }
        catch (ImageImportException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return $"No pude subir la imagen: {ex.Message}";
        }
    }

    /// <summary>Claude's picture for the remote DM is drawn on the host's PC and brought here.</summary>
    private async Task DrawRemoteAsync(string prompt)
    {
        var title = Question.Trim();
        title = title.Length > 60 ? title[..60] : title;
        prompt = prompt.Length > ImageRequest.MaxPromptLength ? prompt[..ImageRequest.MaxPromptLength] : prompt;
        var waiting = ChatImageViewModel.ForFile(Path.Combine(_remote!.Folder, "dibujando.png"), title);
        waiting.Status = "Dibujando en la PC del anfitrión…";
        Image = waiting;
        var (path, error) = await _remote.DrawAsync(prompt, title, _remote.Stopping, PictureKind);
        if (path is null)
        {
            waiting.Status = null;
            AssistantStatus = error;
            return;
        }
        if (Image == waiting)
            Image = ChatImageViewModel.ForFile(path, title);
    }

    /// <summary>A notebook section this DM changed goes to the host's PC, in pieces.</summary>
    private void SendNotebook(NotebookSection section, string text)
    {
        text = text.Replace("\r\n", "\n");
        _ = SendExclusiveAsync(async send =>
        {
            var offset = 0;
            do
            {
                var piece = text.Substring(offset, Math.Min(LobbyHost.NotebookPiece, text.Length - offset));
                var answer = await send(new LobbyDmCommand("notebook-write", piece, Section: section, Offset: offset, Total: text.Length));
                if (answer.Error is { } error)
                {
                    Notebook.Status = $"No se guardó en la PC del anfitrión: {error}";
                    _ = RestoreNotebookAsync(section);
                    return;
                }
                offset += piece.Length;
            }
            while (offset < text.Length);
            Notebook.Status = "Guardado en la PC del anfitrión.";
        }, error =>
        {
            Notebook.Status = $"No se guardó en la PC del anfitrión: {error}";
            _ = RestoreNotebookAsync(section);
        });
    }

    /// <summary>A section the host did not take goes back to what the host keeps, so this copy never differs from it.</summary>
    private async Task RestoreNotebookAsync(NotebookSection section)
    {
        if (_remote is null || _notebookStore is null)
            return;
        try
        {
            var read = await _remote.SendAsync(new LobbyDmCommand("notebook-read", Section: section), _remote.Stopping);
            _notebookStore.Write(Campaign.Id, section, read.Text ?? "");
            var status = Notebook.Status;
            Notebook.Refresh();
            Notebook.Status = status;
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
        }
    }

    /// <summary>This DM gives the role back: the host runs the game again.</summary>
    [RelayCommand]
    private async Task ReleaseDmRoleAsync()
    {
        if (_remote is null)
            return;
        Notebook.Save();
        try
        {
            var answer = await _remote.SendAsync(new LobbyDmCommand("release"), _remote.Stopping);
            Status = answer.Error;
        }
        catch (LobbyException ex)
        {
            Status = ex.Message;
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>The role ended (given back, or the host took it): nothing more goes to the host from this copy.</summary>
    public void StopRemote()
    {
        if (_remote is null)
            return;
        Notebook.Saved -= SendNotebook;
        Notes.Flush();
        _remote.Stop();
        // The copy of the notebook (spoilers included) does not stay on this PC once the role is over.
        if (_notebookStore is not null)
        {
            try
            {
                var folder = _notebookStore.Folder(Campaign.Id);
                if (Directory.Exists(folder))
                    Directory.Delete(folder, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
