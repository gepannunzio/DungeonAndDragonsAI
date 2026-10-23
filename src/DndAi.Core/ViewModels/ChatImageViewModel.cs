using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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

    /// <param name="live">A new reply, not one replayed from the transcript.</param>
    public ChatImageViewModel Create(ImageRequest request, bool live)
    {
        var image = new ChatImageViewModel(request, System.IO.Path.Combine(_folder, request.Key + ".png"), IsAvailable, GenerateAsync);
        if (live && image.GenerateCommand.CanExecute(null) && _settings().ImagesEnabled)
            _ = image.GenerateCommand.ExecuteAsync(null);
        return image;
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
            await _generator.GenerateAsync(image.Request, image.Path, StableDiffusion.ParseBackend(_settings().ImageBackend), progress);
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
