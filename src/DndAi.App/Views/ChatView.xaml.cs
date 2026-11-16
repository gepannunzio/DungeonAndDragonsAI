using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class ChatView : UserControl
{
    private ChatViewModel? _viewModel;

    public ChatView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        SheetWindowHost.Attach(this, "SheetPanel", "Hoja de personaje");
        Loaded += (_, _) =>
        {
            Scroller.ScrollToEnd();
            InputBox.Focus();
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged -= OnEntriesChanged;
        _viewModel = e.NewValue as ChatViewModel;
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged += OnEntriesChanged;
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Scroller.ScrollToEnd());

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            e.Handled = true;
            if (_viewModel?.SendCommand.CanExecute(null) == true)
                _viewModel.SendCommand.Execute(null);
        }
    }

    private void OnCopyLobbyLink(object sender, RoutedEventArgs e) => Copy(_viewModel?.Lobby.Link);

    private void OnCopyOnlineLink(object sender, RoutedEventArgs e) => Copy(_viewModel?.Lobby.OnlineLink);

    private static void Copy(string? link)
    {
        if (link is { Length: > 0 })
        {
            try
            {
                Clipboard.SetText(link);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Another app is holding the clipboard; the link is still there to select by hand.
            }
        }
    }

    private void OnPictureClick(object sender, MouseButtonEventArgs e) => PictureViewer.Open(sender);
}
