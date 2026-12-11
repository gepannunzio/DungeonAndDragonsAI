using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

/// <summary>
/// The region map over a screen. View-only work lives here: the file dialog, the DM's double click that pins a place, dragging
/// a place, and keeping a name being typed when the DM clicks elsewhere; the rest is in RegionMapViewModel.
/// </summary>
public partial class RegionMapOverlay : UserControl
{
    // A press that moves less than this (in the map's own units, 1000 wide) is a click, not a drag.
    private const double DragStart = 4;

    private RegionPlaceViewModel? _dragged;
    private Point _dragFrom;
    private bool _moved;

    public RegionMapOverlay()
    {
        InitializeComponent();
        // Shown: take the keyboard, so Esc works.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
                Dispatcher.BeginInvoke(() => Focus(), DispatcherPriority.Input);
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private RegionMapViewModel? Map => DataContext as RegionMapViewModel;

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || Map is not { } map)
            return;
        Close(map);
        e.Handled = true;
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        if (Map is { } map)
            Close(map);
    }

    // Taking the focus first keeps what was typed in a box: its binding saves when the box loses the focus.
    private void Close(RegionMapViewModel map)
    {
        Focus();
        map.CloseCommand.Execute(null);
    }

    private void OnBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box)
            return;
        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }

    private void OnChoosePicture(object sender, RoutedEventArgs e)
    {
        if (Map is { CanEdit: true } map && ImagePicker.Pick(this, "Mapa de la región") is { } path)
            map.ChoosePictureCommand.Execute(path);
    }

    // A click on the land lets go of the chosen place; the DM's double click pins a new one there and lets them name it.
    private void OnMapDown(object sender, MouseButtonEventArgs e)
    {
        if (Map is not { } map)
            return;
        Focus();
        e.Handled = true;
        if (e.ClickCount != 2 || !map.CanEdit)
        {
            map.SelectedPlace = null;
            return;
        }
        var at = e.GetPosition(MapSurface);
        map.AddPlaceAt(at.X / map.Width * 100, at.Y / map.Height * 100);
        if (map.SelectedPlace is null)
            return;
        Dispatcher.BeginInvoke(() =>
        {
            PlaceName.Focus();
            PlaceName.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void OnPinDown(object sender, MouseButtonEventArgs e)
    {
        if (Map is not { } map || sender is not FrameworkElement { DataContext: RegionPlaceViewModel place } pin)
            return;
        Focus();
        map.SelectedPlace = place;
        e.Handled = true;
        if (!map.CanEdit)
            return;
        _dragged = place;
        _dragFrom = e.GetPosition(MapSurface);
        _moved = false;
        pin.CaptureMouse();
    }

    private void OnPinMove(object sender, MouseEventArgs e)
    {
        if (_dragged is not { } place || Map is not { } map || e.LeftButton != MouseButtonState.Pressed)
            return;
        var at = e.GetPosition(MapSurface);
        if (!_moved && (at - _dragFrom).Length < DragStart)
            return;
        _moved = true;
        place.Left = Math.Clamp(at.X, 0, map.Width);
        place.Top = Math.Clamp(at.Y, 0, map.Height);
    }

    private void OnPinUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragged is null)
            return;
        (sender as UIElement)?.ReleaseMouseCapture();
        e.Handled = true;
    }

    // The drag ends however the mouse lets go (released, or taken by another window): the place stays where it was dropped.
    private void OnPinLost(object sender, MouseEventArgs e)
    {
        if (_dragged is not { } place || Map is not { } map)
            return;
        _dragged = null;
        if (_moved)
            map.MovePlace(place, place.Left / map.Width * 100, place.Top / map.Height * 100);
        _moved = false;
    }
}
