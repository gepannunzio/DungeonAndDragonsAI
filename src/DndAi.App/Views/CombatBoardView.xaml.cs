using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class CombatBoardView : UserControl
{
    public CombatBoardView()
    {
        InitializeComponent();
    }

    // The human DM's editor paints the square clicked.
    private void OnCellMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: BoardCellViewModel cell } && DataContext is CombatBoardViewModel { TakesCellClicks: true } board)
        {
            board.ClickCell(cell.Col, cell.Row);
            e.Handled = true;
        }
    }

    // Keeping the button down paints every square the mouse goes over.
    private void OnCellMouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BoardCellViewModel cell } || DataContext is not CombatBoardViewModel { TakesCellClicks: true } board)
            return;
        if (e.LeftButton == MouseButtonState.Pressed)
            board.DragCell(cell.Col, cell.Row);
        else
            board.EndStroke();
    }

    private void OnBoardMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CombatBoardViewModel board)
            board.EndStroke();
    }

    // Dragging a token: it follows the mouse, then snaps to the square it was dropped on.
    private FrameworkElement? _dragged;
    private Point _dragStart;

    private void OnTokenMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BoardTokenViewModel token } element || DataContext is not CombatBoardViewModel board)
            return;
        board.PickToken(token);
        // Shows why when the token cannot move right now (DM waiting on a roll, not its turn).
        if (!board.BeginDrag(token))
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
        if (element.DataContext is BoardTokenViewModel token && DataContext is CombatBoardViewModel board)
            board.TryMove(token, col, row);
        e.Handled = true;
    }
}
