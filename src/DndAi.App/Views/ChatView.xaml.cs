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

    // Dragging a token: it follows the mouse, then snaps to the square it was dropped on.
    private FrameworkElement? _dragged;
    private Point _dragStart;

    private void OnTokenMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BoardTokenViewModel token } element || _viewModel is null)
            return;
        // Shows why when the token cannot move right now (DM waiting on a roll, not its turn).
        if (!_viewModel.Board.BeginDrag(token))
            return;
        _dragged = element;
        _dragStart = e.GetPosition(TokenLayer);
        element.CaptureMouse();
        Panel.SetZIndex(VisualTreeHelper.GetParent(element) as UIElement ?? element, 1);
        e.Handled = true;
    }

    private void OnTokenMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragged is null || !ReferenceEquals(sender, _dragged))
            return;
        var delta = e.GetPosition(TokenLayer) - _dragStart;
        _dragged.RenderTransform = new TranslateTransform(delta.X, delta.Y);
    }

    private void OnTokenMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragged is null || !ReferenceEquals(sender, _dragged))
            return;
        var element = _dragged;
        _dragged = null;
        element.ReleaseMouseCapture();
        element.RenderTransform = Transform.Identity;
        Panel.SetZIndex(VisualTreeHelper.GetParent(element) as UIElement ?? element, 0);

        var drop = e.GetPosition(TokenLayer);
        var col = (int)Math.Floor(drop.X / CombatBoardViewModel.CellSize);
        var row = (int)Math.Floor(drop.Y / CombatBoardViewModel.CellSize);
        if (element.DataContext is BoardTokenViewModel token && _viewModel is not null)
            _viewModel.Board.TryMove(token, col, row);
        e.Handled = true;
    }
}
