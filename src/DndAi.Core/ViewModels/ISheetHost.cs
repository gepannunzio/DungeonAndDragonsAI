using CommunityToolkit.Mvvm.Input;

namespace DndAi.Core.ViewModels;

/// <summary>
/// A screen with a full character sheet that opens in a window of its own (so it can go to a second monitor).
/// The view opens the window while <see cref="IsSheetOpen"/> is true and runs <see cref="CloseSheetCommand"/> when the
/// player closes it. Asking to open it again while it is open raises the property change again, so the window comes to the front.
/// </summary>
public interface ISheetHost : System.ComponentModel.INotifyPropertyChanged
{
    bool IsSheetOpen { get; }

    IRelayCommand CloseSheetCommand { get; }
}
