using CommunityToolkit.Mvvm.ComponentModel;

namespace DndAi.Core.ViewModels;

/// <summary>
/// What the chat shows of the story's look: the last scene the DM drew, at the top of the chat.
/// </summary>
public sealed partial class ChatViewModel
{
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
        if (image.IsPortrait)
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
}
