using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DndAi.Core.ViewModels;

/// <summary>A picture of the campaign: a scene, a portrait, or one the DM showed at the table.</summary>
public sealed record GalleryPicture(string Path, string Caption, bool IsPortrait)
{
    /// <summary>A name to save it as: the caption without the characters Windows refuses, and the picture's own extension.</summary>
    public string FileName
    {
        get
        {
            var invalid = System.IO.Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
            var name = new string(Caption.Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimEnd('.');
            if (name.Length > 60)
                name = name[..60].TrimEnd();
            var extension = System.IO.Path.GetExtension(Path);
            return (name.Length > 0 ? name : "imagen") + (extension.Length > 0 ? extension : ".png");
        }
    }
}

public enum GalleryFilter
{
    All,
    Scenes,
    Portraits,
}

/// <summary>
/// Every picture of a campaign in a grid, in the order the story showed them: the DM's scenes and portraits, the pictures
/// shown at the table, and the party's portraits. One opens big (with the previous and next ones), and can be copied or
/// saved as a file (the App does the clipboard and the dialog). Only pictures already on this PC are listed.
/// </summary>
public sealed partial class GalleryViewModel : ObservableObject
{
    private readonly Func<IEnumerable<GalleryPicture>> _source;
    private List<GalleryPicture> _all = [];

    /// <param name="source">The screen's pictures, oldest first; missing files and repeats are left out here.</param>
    public GalleryViewModel(Func<IEnumerable<GalleryPicture>> source) => _source = source;

    /// <summary>The pictures the filter shows.</summary>
    public ObservableCollection<GalleryPicture> Pictures { get; } = [];

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAll), nameof(IsScenes), nameof(IsPortraits))]
    private GalleryFilter _filter;

    /// <summary>The picture shown big, or null for the grid.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected), nameof(Position))]
    private GalleryPicture? _selected;

    /// <summary>What happened with the last copy or save.</summary>
    [ObservableProperty]
    private string? _status;

    public bool IsAll => Filter == GalleryFilter.All;

    public bool IsScenes => Filter == GalleryFilter.Scenes;

    public bool IsPortraits => Filter == GalleryFilter.Portraits;

    public bool HasSelected => Selected is not null;

    public bool HasPictures => Pictures.Count > 0;

    /// <summary>"3 de 12" while one is shown big.</summary>
    public string Position => Selected is { } picture && Pictures.IndexOf(picture) is >= 0 and var index ? $"{index + 1} de {Pictures.Count}" : "";

    /// <summary>"8 escenas · 3 retratos", or why there are none yet.</summary>
    public string Summary
    {
        get
        {
            if (_all.Count == 0)
                return "Todavía no hay imágenes: aparecen cuando se dibuja una escena o un retrato, o cuando el DM muestra una.";
            var scenes = _all.Count(p => !p.IsPortrait);
            var portraits = _all.Count - scenes;
            return string.Join(" · ", new[]
            {
                scenes > 0 ? $"{scenes} {(scenes == 1 ? "escena" : "escenas")}" : null,
                portraits > 0 ? $"{portraits} {(portraits == 1 ? "retrato" : "retratos")}" : null,
            }.OfType<string>());
        }
    }

    [RelayCommand]
    private void Open()
    {
        Refresh();
        Selected = null;
        Status = null;
        IsOpen = true;
    }

    /// <summary>Esc and ✕: the big picture goes back to the grid first, then the gallery closes.</summary>
    [RelayCommand]
    private void Close()
    {
        Status = null;
        if (Selected is not null)
            Selected = null;
        else
            IsOpen = false;
    }

    [RelayCommand]
    private void View(GalleryPicture? picture)
    {
        Status = null;
        Selected = picture;
    }

    [RelayCommand]
    private void Next() => Step(1);

    [RelayCommand]
    private void Previous() => Step(-1);

    private void Step(int by)
    {
        if (Selected is null || Pictures.Count == 0)
            return;
        Status = null;
        var index = Pictures.IndexOf(Selected);
        Selected = Pictures[((index < 0 ? 0 : index + by) % Pictures.Count + Pictures.Count) % Pictures.Count];
    }

    [RelayCommand]
    private void ShowAll() => SetFilter(GalleryFilter.All);

    [RelayCommand]
    private void ShowScenes() => SetFilter(GalleryFilter.Scenes);

    [RelayCommand]
    private void ShowPortraits() => SetFilter(GalleryFilter.Portraits);

    private void SetFilter(GalleryFilter filter)
    {
        Filter = filter;
        Apply();
    }

    /// <summary>Reads the screen's pictures again (a new one may have been drawn since).</summary>
    public void Refresh()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _all = _source().Where(p => p.Path.Length > 0 && File.Exists(p.Path) && seen.Add(System.IO.Path.GetFullPath(p.Path))).ToList();
        Apply();
        OnPropertyChanged(nameof(Summary));
    }

    private void Apply()
    {
        Pictures.Clear();
        foreach (var picture in _all.Where(p => Filter switch
                 {
                     GalleryFilter.Scenes => !p.IsPortrait,
                     GalleryFilter.Portraits => p.IsPortrait,
                     _ => true,
                 }))
            Pictures.Add(picture);
        if (Selected is not null && !Pictures.Contains(Selected))
            Selected = null;
        OnPropertyChanged(nameof(HasPictures));
        OnPropertyChanged(nameof(Position));
    }

    /// <summary>Saves a copy of the picture where the player chose (the App's dialog); says how it went in <see cref="Status"/>.</summary>
    public void SaveCopy(GalleryPicture picture, string target)
    {
        try
        {
            File.Copy(picture.Path, target, overwrite: true);
            Status = $"Guardada como {System.IO.Path.GetFileName(target)}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Status = "No se pudo guardar la imagen ahí. Probá en otra carpeta.";
        }
    }

    /// <summary>The caption for a line of text shown with a picture: its first line, cut to a title's length.</summary>
    public static string CaptionOf(string text)
    {
        var line = text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return line.Length > 80 ? line[..79].TrimEnd() + "…" : line;
    }
}
