using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Images;
using DndAi.Core.Look;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The party's region map on a screen (<see cref="RegionMap"/>): the picture, its places, the land nobody explored faded, and
/// the journal's places that are on no map yet. Players and a Claude DM's chat only look at it; a person who runs the table
/// (<see cref="CanEdit"/>) picks the picture, pins the places, says which ones the party knows, and shows it to the players.
/// </summary>
public sealed partial class RegionMapViewModel : ObservableObject
{
    /// <summary>The map is laid out this wide (and as high as the picture's shape says), whatever the picture's size.</summary>
    public const double LayoutWidth = 1000;

    /// <summary>Until the picture says its shape: the region pictures Claude asks for are 1024 by 768.</summary>
    public const double DefaultHeight = 750;

    /// <param name="canEdit">The DM's own map, at a table a person runs.</param>
    /// <param name="seeThrough">Hidden places show, and the unexplored land is only half covered: the DM's view.</param>
    public RegionMapViewModel(bool canEdit = false, bool seeThrough = false)
    {
        CanEdit = canEdit;
        SeeThrough = seeThrough;
        Places.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasPlaces));
    }

    public bool CanEdit { get; }

    public bool SeeThrough { get; }

    /// <summary>Where a picture of the table is on this PC, by its file name; null when it is not here (yet).</summary>
    public Func<string, string?>? FindPicture { get; set; }

    /// <summary>
    /// The DM's: keeps a picture from this PC (its path) with the table's pictures and gives its file name, or why not.
    /// </summary>
    public Func<string, Task<(string? File, string? Error)>>? KeepPicture { get; set; }

    /// <summary>The DM changed the map: the table keeps it and shows it (or sends it to the host's PC).</summary>
    public event Action<RegionMap>? Edited;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMap), nameof(Heading), nameof(FogOn), nameof(ShownOn), nameof(MapTitle), nameof(ShowsEmptyHint),
        nameof(ShareText))]
    private RegionMap _map = RegionMap.Empty;

    /// <summary>There is a picture to show (perhaps still being drawn or brought).</summary>
    public bool HasMap => Map.Picture is not null;

    public string Heading => Map.Title.Length > 0 ? Map.Title : "Mapa de la región";

    /// <summary>The DM can pick a picture; until then the overlay says how.</summary>
    public bool ShowsEmptyHint => !HasMap;

    /// <summary>The DM's reminder of who sees the map; null for everyone else, and before there is a map.</summary>
    public string? ShareText => !CanEdit || !HasMap ? null
        : Map.Shown ? "Los jugadores lo ven." : "Solo lo ves vos hasta que marques «Mostrar el mapa a los jugadores».";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture), nameof(IsWaiting))]
    private string? _picturePath;

    public bool HasPicture => PicturePath is not null;

    /// <summary>The map is asked for but its picture is not on this PC yet: being drawn, or on its way from the host.</summary>
    public bool IsWaiting => HasMap && !HasPicture;

    /// <summary>The layout's size: <see cref="LayoutWidth"/> wide and as high as the picture's shape says.</summary>
    public double Width => LayoutWidth;

    [ObservableProperty]
    private double _height = DefaultHeight;

    /// <summary>The land nobody explored, to lay over the picture (<see cref="RegionFog"/>); null when nothing is covered.</summary>
    [ObservableProperty]
    private LightMap? _fog;

    public ObservableCollection<RegionPlaceViewModel> Places { get; } = [];

    public bool HasPlaces => Places.Count > 0;

    /// <summary>The journal's places that are on no map yet (a Claude DM's table).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnplaced))]
    private IReadOnlyList<string> _unplaced = [];

    public bool HasUnplaced => Unplaced.Count > 0;

    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Something new came (the picture, a place) since the player last looked: the button shows it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ButtonText))]
    private bool _hasNews;

    public string ButtonText => HasNews ? "Mapa •" : "Mapa";

    [ObservableProperty]
    private string? _status;

    [RelayCommand]
    private void Open()
    {
        Refresh();
        IsOpen = true;
        HasNews = false;
    }

    [RelayCommand]
    private void Close() => IsOpen = false;

    private string? _pictureSeen;
    private DateTime _pictureWritten;

    /// <summary>
    /// The map as its owner keeps it now (the chat's replay, the host's table, the players' view). Places the players do not
    /// know show only to the DM. <paramref name="quietly"/>: the first map of a screen, or a replay, is no news.
    /// </summary>
    public void Show(RegionMap map, bool quietly = false)
    {
        if (map.SameAs(Map))
            return;
        var news = !quietly && map.Picture is not null
            && (map.Picture != Map.Picture || map.Places.Count(p => p.Known) > Map.Places.Count(p => p.Known));
        Map = map;
        RebuildPlaces();
        Refresh();
        if (news && !IsOpen)
            HasNews = true;
    }

    /// <summary>Looks for the picture again (it was just drawn or brought) and redraws the fog.</summary>
    public void Refresh()
    {
        var path = Map.Picture is { } picture ? FindPicture?.Invoke(picture) : null;
        var written = path is null ? default : SafeWriteTime(path);
        if (path != _pictureSeen || written != _pictureWritten)
        {
            _pictureSeen = path;
            _pictureWritten = written;
            Height = path is not null && ImageFiles.Dimensions(path) is var (w, h) ? Math.Round(LayoutWidth * h / w) : DefaultHeight;
            // Same path, new picture: the screen must load it again.
            PicturePath = null;
            PicturePath = path;
            foreach (var place in Places)
                place.Lay(Width, Height);
        }
        Fog = RegionFog.For(Map, Width, Height, SeeThrough);
    }

    private static DateTime SafeWriteTime(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    /// <summary>Tells which of the journal's places are on no map yet.</summary>
    public void SetUnplaced(IEnumerable<JournalEntry> journal)
    {
        var unplaced = journal.Where(e => e.Kind == JournalKind.Place && !Map.Places.Any(p => RegionMap.Same(p.Name, e.Name)))
            .Select(e => e.Name).ToList();
        if (!unplaced.SequenceEqual(Unplaced))
            Unplaced = unplaced;
    }

    private void RebuildPlaces()
    {
        var selected = SelectedPlace?.Name;
        Places.Clear();
        foreach (var place in Map.Places.Where(p => p.Known || SeeThrough))
            Places.Add(new RegionPlaceViewModel(this, place, Width, Height));
        SelectedPlace = selected is null ? null : Places.FirstOrDefault(p => RegionMap.Same(p.Name, selected));
    }

    // --- The DM's changes ------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private RegionPlaceViewModel? _selectedPlace;

    public bool HasSelection => SelectedPlace is not null;

    partial void OnSelectedPlaceChanged(RegionPlaceViewModel? oldValue, RegionPlaceViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.IsSelected = false;
        if (newValue is not null)
            newValue.IsSelected = true;
    }

    /// <summary>The title the DM gives the map.</summary>
    public string MapTitle
    {
        get => Map.Title;
        set
        {
            var title = value.Trim();
            if (title.Length > RegionMap.MaxTitle)
                title = title[..RegionMap.MaxTitle].TrimEnd();
            if (CanEdit && title != Map.Title)
                Commit(Map with { Title = title });
        }
    }

    /// <summary>The players see only the land around the places they know.</summary>
    public bool FogOn
    {
        get => Map.Fog;
        set
        {
            if (CanEdit && value != Map.Fog)
                Commit(Map with { Fog = value });
        }
    }

    /// <summary>The players see the map (the DM prepares it first).</summary>
    public bool ShownOn
    {
        get => Map.Shown;
        set
        {
            if (CanEdit && value != Map.Shown)
                Commit(Map with { Shown = value });
        }
    }

    /// <summary>The DM's picture from this PC: the map's new picture, and the old places go.</summary>
    [RelayCommand]
    private async Task ChoosePictureAsync(string? path)
    {
        if (!CanEdit || string.IsNullOrWhiteSpace(path) || KeepPicture is null)
            return;
        Status = "Guardando la imagen…";
        var (file, error) = await KeepPicture(path);
        if (file is null)
        {
            Status = error ?? "No pude guardar la imagen.";
            return;
        }
        UsePicture(file, Map.Title.Length > 0 ? Map.Title : Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>A picture of the table's (the DM's, or one Claude drew) as the map's: the old places go with the old picture.</summary>
    public void UsePicture(string file, string title)
    {
        if (!CanEdit)
            return;
        title = title.Trim();
        Status = Map.Places.Count > 0 ? "Imagen nueva: los lugares eran de la otra, así que se fueron." : null;
        SelectedPlace = null;
        Commit(Map.WithPicture(file, title.Length > RegionMap.MaxTitle ? title[..RegionMap.MaxTitle].TrimEnd() : title), rebuild: true);
    }

    /// <summary>A click on the map: a new place there (hidden until the party finds it), chosen so the DM names it.</summary>
    public void AddPlaceAt(double x, double y)
    {
        if (!CanEdit || !HasMap)
            return;
        if (Map.Places.Count >= RegionMap.MaxPlaces)
        {
            Status = $"El mapa ya tiene {RegionMap.MaxPlaces} lugares.";
            return;
        }
        var number = Map.Places.Count + 1;
        while (Map.Places.Any(p => RegionMap.Same(p.Name, $"Lugar {number}")))
            number++;
        var pin = RegionPin.At(x, y);
        var place = new RegionPlace($"Lugar {number}", pin.X, pin.Y) { Known = false };
        Status = null;
        var added = new RegionPlaceViewModel(this, place, Width, Height);
        Places.Add(added);
        SelectedPlace = added;
        Commit(Map with { Places = [.. Map.Places, place] });
    }

    /// <summary>A place dragged to another spot.</summary>
    public void MovePlace(RegionPlaceViewModel place, double x, double y)
    {
        if (!CanEdit)
            return;
        var pin = RegionPin.At(x, y);
        Change(place, p => p with { X = pin.X, Y = pin.Y });
        place.Place = place.Place with { X = pin.X, Y = pin.Y };
        place.Lay(Width, Height);
    }

    [RelayCommand]
    private void RemovePlace()
    {
        if (!CanEdit || SelectedPlace is not { } place)
            return;
        SelectedPlace = null;
        Places.Remove(place);
        Commit(Map with { Places = Map.Places.Where(p => !RegionMap.Same(p.Name, place.Name)).ToList() });
    }

    internal void Rename(RegionPlaceViewModel place, string name)
    {
        var clean = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length > RegionPlace.MaxName)
            clean = clean[..RegionPlace.MaxName].TrimEnd();
        if (clean.Length == 0 || RegionMap.Same(clean, place.Name)
            || Map.Places.Any(p => RegionMap.Same(p.Name, clean)))
        {
            if (clean.Length > 0 && !RegionMap.Same(clean, place.Name))
                Status = $"Ya hay un lugar llamado «{clean}».";
            place.Refresh();
            return;
        }
        Status = null;
        Change(place, p => p with { Name = clean });
        place.Place = place.Place with { Name = clean };
        place.Refresh();
    }

    internal void SetNote(RegionPlaceViewModel place, string note)
    {
        var clean = note.Trim();
        if (clean.Length > RegionPlace.MaxNote)
            clean = clean[..RegionPlace.MaxNote].TrimEnd();
        if (clean == place.Place.Note)
            return;
        Change(place, p => p with { Note = clean });
        place.Place = place.Place with { Note = clean };
        place.Refresh();
    }

    internal void SetKnown(RegionPlaceViewModel place, bool known)
    {
        if (known == place.Place.Known)
            return;
        Change(place, p => p with { Known = known });
        place.Place = place.Place with { Known = known };
        place.Refresh();
    }

    private void Change(RegionPlaceViewModel place, Func<RegionPlace, RegionPlace> change)
    {
        var index = Map.Places.ToList().FindIndex(p => RegionMap.Same(p.Name, place.Name));
        if (index < 0)
            return;
        var places = Map.Places.ToList();
        places[index] = change(places[index]);
        Commit(Map with { Places = places });
    }

    /// <summary>Keeps the DM's change: the screen shows it now, and the table saves and publishes it.</summary>
    private void Commit(RegionMap map, bool rebuild = false)
    {
        Map = map;
        if (rebuild)
            RebuildPlaces();
        Refresh();
        Edited?.Invoke(map);
    }
}

/// <summary>A place on the region map, where the screen draws it.</summary>
public sealed partial class RegionPlaceViewModel : ObservableObject
{
    private readonly RegionMapViewModel _map;

    public RegionPlaceViewModel(RegionMapViewModel map, RegionPlace place, double width, double height)
    {
        _map = map;
        _place = place;
        Lay(width, height);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(Note), nameof(Known), nameof(HasNote), nameof(IsHidden))]
    private RegionPlace _place;

    public string Name
    {
        get => Place.Name;
        set => _map.Rename(this, value ?? "");
    }

    public string Note
    {
        get => Place.Note;
        set => _map.SetNote(this, value ?? "");
    }

    /// <summary>The party knows it (players see only these).</summary>
    public bool Known
    {
        get => Place.Known;
        set => _map.SetKnown(this, value);
    }

    public bool HasNote => Place.Note.Length > 0;

    /// <summary>Only the DM sees it.</summary>
    public bool IsHidden => !Place.Known;

    public bool CanEdit => _map.CanEdit;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>The pin's point on the laid-out map.</summary>
    [ObservableProperty]
    private double _left;

    [ObservableProperty]
    private double _top;

    internal void Lay(double width, double height)
    {
        Left = Place.X / 100 * width;
        Top = Place.Y / 100 * height;
    }

    /// <summary>The boxes show the name and note as kept (a refused name goes back).</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(Known));
        OnPropertyChanged(nameof(HasNote));
        OnPropertyChanged(nameof(IsHidden));
    }

    [RelayCommand]
    private void Select() => _map.SelectedPlace = this;
}
