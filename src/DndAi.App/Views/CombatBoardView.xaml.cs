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

    // The human DM's editor paints the square clicked; the layer keeps the mouse until the button is let go, so a quick
    // stroke paints every square it crosses, even past a token or off the map and back. With the ruler or an area on, the
    // press starts it instead, at the exact spot (an area snaps to a corner or an edge).
    private void OnCellMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CombatBoardViewModel { HasTool: true } measuring)
        {
            var at = e.GetPosition(CellLayer);
            measuring.PointerDown(at.X / CombatBoardViewModel.CellSize, at.Y / CombatBoardViewModel.CellSize);
            CellLayer.CaptureMouse();
            e.Handled = true;
            return;
        }
        if (sender is FrameworkElement { DataContext: BoardCellViewModel cell } && DataContext is CombatBoardViewModel { TakesCellClicks: true } board)
        {
            board.ClickCell(cell.Col, cell.Row);
            if (board.IsStroking)
                CellLayer.CaptureMouse();
            e.Handled = true;
        }
    }

    private void OnCellLayerMouseMove(object sender, MouseEventArgs e)
    {
        if (!CellLayer.IsMouseCaptured || DataContext is not CombatBoardViewModel board)
            return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CellLayer.ReleaseMouseCapture();
            return;
        }
        var at = e.GetPosition(CellLayer);
        if (board.HasTool)
        {
            board.PointerMove(at.X / CombatBoardViewModel.CellSize, at.Y / CombatBoardViewModel.CellSize);
            return;
        }
        if (at.X < 0 || at.Y < 0)
            return;
        board.DragCell((int)(at.X / CombatBoardViewModel.CellSize), (int)(at.Y / CombatBoardViewModel.CellSize));
    }

    private void OnBoardMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (CellLayer.IsMouseCaptured)
            CellLayer.ReleaseMouseCapture();
        else if (DataContext is CombatBoardViewModel board)
        {
            board.EndStroke();
            board.PointerUp();
        }
    }

    private void OnCellLayerMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (CellLayer.IsMouseCaptured)
            CellLayer.ReleaseMouseCapture();
    }

    // Letting go anywhere (or the window losing the mouse) ends the stroke, which the DM's editor then keeps once, or leaves
    // the ruler or the area where it was.
    private void OnCellLayerLostCapture(object sender, MouseEventArgs e)
    {
        if (DataContext is CombatBoardViewModel board)
        {
            board.EndStroke();
            board.PointerUp();
        }
    }

    // Dragging a token: it follows the mouse, then snaps to the square it was dropped on.
    private FrameworkElement? _dragged;
    private Point _dragStart;

    // Where on the token it was picked up: a big creature lands by its own top-left square, not the one under the mouse.
    private Point _grab;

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
        _grab = e.GetPosition(element);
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
        var half = CombatBoardViewModel.CellSize / 2;
        var col = (int)Math.Floor((drop.X - _grab.X + half) / CombatBoardViewModel.CellSize);
        var row = (int)Math.Floor((drop.Y - _grab.Y + half) / CombatBoardViewModel.CellSize);
        if (element.DataContext is BoardTokenViewModel token && DataContext is CombatBoardViewModel board)
            board.TryMove(token, col, row);
        e.Handled = true;
    }
}
