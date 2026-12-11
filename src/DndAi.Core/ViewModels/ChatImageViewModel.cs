using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Characters;
using DndAi.Core.Images;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

/// <summary>A picture the DM asked for, under its reply in the chat: made already, being made, or waiting for the player to ask.</summary>
public sealed partial class ChatImageViewModel : ObservableObject
{
    private readonly Func<ChatImageViewModel, Task> _generate;

    internal ChatImageViewModel(ImageRequest request, string path, bool canMake, Func<ChatImageViewModel, Task> generate)
    {
        Request = request;
        Path = path;
        CanMake = canMake;
        _generate = generate;
        _imagePath = File.Exists(path) ? path : null;
    }

    public ImageRequest Request { get; }

    /// <summary>A picture that is only shown (a DM's at a table a person runs): no engine, no button to make it.</summary>
    public static ChatImageViewModel ForFile(string path, string caption) =>
        new(new ImageRequest(ImageKind.Scene, "", caption.Length > 60 ? caption[..60] : caption), path, false, _ => Task.CompletedTask);

    /// <summary>A character's own portrait, a picture the player brought: shown, and used to draw that character in scenes.</summary>
    public static ChatImageViewModel OwnPortrait(string path, string name) =>
        new(new ImageRequest(ImageKind.Portrait, "", name.Length > 60 ? name[..60] : name) { Name = name }, path, false, _ => Task.CompletedTask);

    /// <summary>The picture has arrived on this PC: show it.</summary>
    public void Refresh() => ImagePath = File.Exists(Path) ? Path : null;

    /// <summary>Where the picture is saved, whether it was made yet or not.</summary>
    public string Path { get; }

    /// <summary>Whether this machine has an image engine at all.</summary>
    public bool CanMake { get; }

    public string Caption => Request.Caption;

    public bool IsPortrait => Request.Kind == ImageKind.Portrait;

    /// <summary>The PNG once it exists.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    [NotifyPropertyChangedFor(nameof(ShowsPlaceholder))]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    private string? _imagePath;

    public bool HasImage => ImagePath is not null;

    /// <summary>Not made yet: the chat shows the caption and the button to make it.</summary>
    public bool ShowsPlaceholder => !HasImage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateCommand))]
    private bool _isGenerating;

    /// <summary>A download, the drawing, or what went wrong.</summary>
    [ObservableProperty]
    private string? _status;

    private bool CanGenerate() => CanMake && !HasImage && !IsGenerating;

    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private Task GenerateAsync() => _generate(this);
}

/// <summary>
/// Makes the chat's pictures for one campaign and keeps them in its folder. A reply that comes in while playing is drawn
/// at once if the player turned that on; replies replayed when the campaign opens only show the pictures already made.
/// </summary>
public sealed class ImageStudio
{
    private readonly IImageGenerator? _generator;
    private readonly Func<AppSettings> _settings;
    private readonly string _folder;

    /// <summary>The latest portrait of each named character, by normalized name.</summary>
    private readonly Dictionary<string, ChatImageViewModel> _portraits = [];

    /// <param name="generator">Null when this machine cannot make pictures; the chat then shows only their captions.</param>
    public ImageStudio(IImageGenerator? generator, Func<AppSettings> settings, string folder)
    {
        _generator = generator;
        _settings = settings;
        _folder = folder;
    }

    public static ImageStudio None { get; } = new(null, () => new AppSettings(), System.IO.Path.GetTempPath());

    public static string DefaultRoot =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "imagenes");

    public bool IsAvailable => _generator is not null;

    /// <summary>Where this campaign's pictures are kept.</summary>
    public string Folder => _folder;

    /// <param name="live">A new reply, not one replayed from the transcript.</param>
    public ChatImageViewModel Create(ImageRequest request, bool live)
    {
        var image = new ChatImageViewModel(request, System.IO.Path.Combine(_folder, request.Key + ".png"), IsAvailable, GenerateAsync);
        // A later portrait of the same character replaces the earlier one, as when the story changes their looks.
        if (request.Name is { } name)
            _portraits[Weapons.Normalize(name.Trim())] = image;
        if (live && image.GenerateCommand.CanExecute(null) && _settings().ImagesEnabled)
            _ = image.GenerateCommand.ExecuteAsync(null);
        return image;
    }

    /// <summary>The picture the player brought for this character (exact name), or null.</summary>
    public ChatImageViewModel? OwnPortraitOf(string name) =>
        name.Trim().Length > 0 && Core.Images.ImageFiles.FindOwnPortrait(_folder, name) is { } path ? ChatImageViewModel.OwnPortrait(path, name.Trim()) : null;

    /// <summary>Keeps a picture the player brought as this character's portrait; it wins over the DM's from now on.</summary>
    public ChatImageViewModel SetOwnPortrait(string name, byte[] bytes)
    {
        Core.Images.ImageFiles.SaveOwnPortrait(_folder, name, bytes);
        return OwnPortraitOf(name)!;
    }

    private readonly Dictionary<string, DateTime> _ownShown = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Keeps a joined player's own portrait for their character, called from the room's thread; returns why not, or null.
    /// The sheets show it on the next <see cref="ShowOwnPortraits"/>.
    /// </summary>
    public string? SaveOwnPortraitFor(IEnumerable<string> party, string seat, byte[] bytes)
    {
        if (!party.Any(n => string.Equals(n, seat, StringComparison.OrdinalIgnoreCase)))
            return "No encuentro ese personaje en la campaña.";
        try
        {
            Core.Images.ImageFiles.SaveOwnPortrait(_folder, seat, bytes);
            return null;
        }
        catch (Core.Images.ImageImportException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Puts each character's own portrait on their sheet when it is new or was replaced since the last look. True when one
    /// changed, so the table shows it to the players.
    /// </summary>
    public bool ShowOwnPortraits(IEnumerable<CharacterSheetViewModel> sheets)
    {
        var changed = false;
        foreach (var sheet in sheets)
        {
            if (OwnPortraitOf(sheet.Character.Name) is not { } own)
                continue;
            DateTime written;
            try
            {
                written = File.GetLastWriteTimeUtc(own.Path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            if (sheet.Portrait?.Path == own.Path && _ownShown.TryGetValue(sheet.Character.Name, out var seen) && seen == written)
                continue;
            _ownShown[sheet.Character.Name] = written;
            sheet.Portrait = own;
            changed = true;
        }
        return changed;
    }

    /// <summary>Keeps a picture someone brought for the chat; returns it to show.</summary>
    /// <summary>A picture of this campaign by its file name ("1a2b3c4d.png", "subido-….jpg"), or null when there is none.</summary>
    public string? PathOf(string fileName)
    {
        if (ReferenceEquals(this, None) || !Core.Images.ImageFiles.FileName().IsMatch(fileName))
            return null;
        var path = System.IO.Path.Combine(_folder, fileName);
        return File.Exists(path) ? path : null;
    }

    public ChatImageViewModel SaveUpload(byte[] bytes, string caption)
    {
        var file = Core.Images.ImageFiles.SaveUpload(_folder, bytes);
        return ChatImageViewModel.ForFile(System.IO.Path.Combine(_folder, file), caption);
    }

    /// <summary>
    /// The portrait of a character, by full name or first name ("Bram" for "Bram Hierro"), or null. A picture the player
    /// brought comes first.
    /// </summary>
    public ChatImageViewModel? PortraitOf(string name)
    {
        if (OwnPortraitOf(name) is { } own)
            return own;
        var wanted = Weapons.Normalize(name.Trim());
        if (wanted.Length == 0)
            return null;
        if (_portraits.TryGetValue(wanted, out var portrait))
            return portrait;
        static string First(string n) => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? n;
        return _portraits.Where(p => First(p.Key) == wanted || p.Key == First(wanted)).Select(p => p.Value).LastOrDefault();
    }

    /// <summary>
    /// The name a creature's portrait is kept under (as an own portrait), so every token of that creature ("Trasgo 1",
    /// "Trasgo 2") wears it. A token with no creature from the bestiary goes by its own name.
    /// </summary>
    public static string CreaturePortraitName(string creature) => "criatura " + creature.Trim();

    /// <summary>The creature a token's portrait goes with: its bestiary creature, or its name.</summary>
    public static string CreatureOf(Combat.BoardToken token) => token.Creature is { Length: > 0 } creature ? creature : token.Name;

    /// <summary>
    /// A board token's face on this PC: its character's portrait or any portrait with its name ("Goblin 2" takes the goblin's),
    /// else the one the DM brought for its creature. Null for its initials.
    /// </summary>
    public string? TokenPortrait(Combat.BoardToken token) =>
        PortraitOf(token.Name)?.ImagePath
        ?? (token.Side != Combat.TokenSide.Party ? OwnPortraitOf(CreaturePortraitName(CreatureOf(token)))?.ImagePath : null);

    /// <summary>Takes a character's or creature's own portrait away.</summary>
    public void RemoveOwnPortrait(string name) => Core.Images.ImageFiles.RemoveOwnPortrait(_folder, name);

    /// <summary>
    /// The portraits a scene is drawn from. A portrait that was asked for but not drawn yet is drawn first, so the
    /// characters look the same in the scene.
    /// </summary>
    private async Task<IReadOnlyList<string>> ReferencesAsync(ChatImageViewModel scene)
    {
        var paths = new List<string>();
        foreach (var name in scene.Request.Characters)
        {
            if (PortraitOf(name) is not { } portrait || ReferenceEquals(portrait, scene))
                continue;
            if (!portrait.HasImage)
            {
                if (portrait.GenerateCommand.ExecutionTask is { IsCompleted: false } running)
                    await running;
                else if (portrait.GenerateCommand.CanExecute(null))
                {
                    scene.Status = $"Dibujando primero el retrato de {name}...";
                    await portrait.GenerateCommand.ExecuteAsync(null);
                }
            }
            if (portrait.HasImage && !paths.Contains(portrait.Path))
                paths.Add(portrait.Path);
        }
        return paths;
    }

    private async Task GenerateAsync(ChatImageViewModel image)
    {
        if (_generator is null)
            return;
        image.IsGenerating = true;
        image.Status = "Preparando...";
        // Made on the UI thread, so the download and drawing messages come back on it.
        var progress = new Progress<string>(message =>
        {
            if (image.IsGenerating)
                image.Status = message;
        });
        try
        {
            var references = await ReferencesAsync(image);
            image.Status = "Preparando...";
            await _generator.GenerateAsync(image.Request, image.Path, StableDiffusion.ParseBackend(_settings().ImageBackend), references, progress);
            image.IsGenerating = false;
            image.Status = null;
            image.ImagePath = image.Path;
        }
        catch (ImageException ex)
        {
            image.IsGenerating = false;
            image.Status = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            image.IsGenerating = false;
            image.Status = "No pude hacer la imagen: " + ex.Message;
        }
        finally
        {
            image.IsGenerating = false;
        }
    }

    /// <summary>Deletes a campaign's pictures along with it.</summary>
    public static void DeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
            // A picture still open somewhere; it stays, which is harmless.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
