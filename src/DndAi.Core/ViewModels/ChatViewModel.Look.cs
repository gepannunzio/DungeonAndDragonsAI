using CommunityToolkit.Mvvm.ComponentModel;

namespace DndAi.Core.ViewModels;

/// <summary>
/// What the chat shows of the story's look: the last scene the DM drew, at the top of the chat, and the campaign's
/// pictures in the gallery.
/// </summary>
public sealed partial class ChatViewModel
{
    private GalleryViewModel? _gallery;

    /// <summary>Every picture of the campaign: the DM's scenes and portraits in the order the story asked for them, then the party's portraits.</summary>
    public GalleryViewModel Gallery => _gallery ??= new GalleryViewModel(() =>
        Entries.Select(e => e.Image).Concat(Party.Select(p => p.Portrait)).OfType<ChatImageViewModel>()
            .Where(i => i.ImagePath is not null)
            .Select(i => new GalleryPicture(i.ImagePath!, i.Caption, i.IsPortrait)));

    /// <summary>Scenes the DM asked for so far, in order.</summary>
    private int _scenesAsked;

    /// <summary>The order of the scene on show; a scene drawn late never covers a newer one.</summary>
    private int _sceneOnShow;

    /// <summary>The last scene the DM drew (its picture and title), shown at the top of the chat; null before the first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScene))]
    private ChatImageViewModel? _scene;

    public bool HasScene => Scene is not null;

    /// <summary>A picture of a reply: a scene shows at the top once it is drawn, if no newer scene is there already.</summary>
    private void WatchScene(ChatImageViewModel image)
    {
        // Portraits and the board's maps are not scenes of the story.
        if (image.Request.Kind != Core.Images.ImageKind.Scene)
            return;
        var order = ++_scenesAsked;
        if (image.HasImage)
        {
            ShowScene(image, order);
            return;
        }
        image.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatImageViewModel.ImagePath) && image.HasImage)
                ShowScene(image, order);
        };
    }

    private void ShowScene(ChatImageViewModel image, int order)
    {
        if (order < _sceneOnShow)
            return;
        _sceneOnShow = order;
        Scene = image;
    }

    /// <summary>A portrait the DM asked for: the token with that name wears it once it is drawn.</summary>
    private void WatchPortrait(ChatImageViewModel portrait)
    {
        if (portrait.Request.Name is null || portrait.HasImage)
            return;
        portrait.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChatImageViewModel.ImagePath) && portrait.HasImage)
            {
                Board.RefreshPictures();
                PublishToLobby();
            }
        };
    }

    /// <summary>The DM's last map picture since the last fight ended: it lies under the board while a fight lasts.</summary>
    private ChatImageViewModel? _boardMap;

    /// <summary>A map picture the DM asked for: under the board now, or under the next one, once it is drawn.</summary>
    private void UseBoardMap(ChatImageViewModel map)
    {
        _boardMap = map;
        if (!map.HasImage)
        {
            map.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ChatImageViewModel.ImagePath) && ReferenceEquals(_boardMap, map) && map.HasImage)
                {
                    ShowBoardMap();
                    PublishToLobby();
                }
            };
        }
        ShowBoardMap();
    }

    /// <summary>Lays the map picture under the board, once it exists on this PC and while there is a board.</summary>
    private void ShowBoardMap()
    {
        if (Board.State is not null && _boardMap is { HasImage: true } map)
            Board.SetBackground(System.IO.Path.GetFileName(map.Path));
    }
}
