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

    /// <summary>The portrait of a character, by full name or first name ("Bram" for "Bram Hierro"), or null.</summary>
    public ChatImageViewModel? PortraitOf(string name)
    {
        var wanted = Weapons.Normalize(name.Trim());
        if (wanted.Length == 0)
            return null;
        if (_portraits.TryGetValue(wanted, out var portrait))
            return portrait;
        static string First(string n) => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? n;
        return _portraits.Where(p => First(p.Key) == wanted || p.Key == First(wanted)).Select(p => p.Value).LastOrDefault();
    }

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
