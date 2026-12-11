using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DndAi.Core.ViewModels;

/// <summary>A page that tells a story and can fill the screen with it (F11): the chat with Claude, or a table joined from afar.</summary>
public interface IImmersivePage
{
    ImmersiveViewModel Immersive { get; }
}

/// <summary>
/// The immersive mode of a page (F11): the window fills the screen and the page keeps only the story, the board, the input box
/// and, folded in a corner, the sheet and the dice. The main window turns it on and off (<see cref="MainViewModel.IsImmersive"/>).
/// </summary>
public sealed partial class ImmersiveViewModel : ObservableObject
{
    /// <summary>A tray that gets a roll ready while the page is immersive unfolds by itself, so «Tirar» is there to press.</summary>
    public ImmersiveViewModel(DiceTrayViewModel dice)
    {
        dice.Prepared += () =>
        {
            if (IsOn)
                IsTrayOpen = true;
        };
    }

    /// <summary>Whether the page is showing only its story.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChrome))]
    private bool _isOn;

    /// <summary>The page's usual controls (header buttons, panels) are shown: the mode is off.</summary>
    public bool ShowsChrome => !IsOn;

    /// <summary>The dice tray unfolded in the corner.</summary>
    [ObservableProperty]
    private bool _isTrayOpen;

    partial void OnIsOnChanged(bool value)
    {
        if (!value)
            IsTrayOpen = false;
    }

    [RelayCommand]
    private void ToggleTray() => IsTrayOpen = IsOn && !IsTrayOpen;
}
