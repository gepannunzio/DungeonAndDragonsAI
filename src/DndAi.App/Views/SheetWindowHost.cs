using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

/// <summary>
/// Opens a screen's full sheet in a window of its own while its view model's <see cref="ISheetHost.IsSheetOpen"/> is true,
/// so the player can keep it on a second monitor next to the game. Closing the window closes the sheet, and leaving the
/// screen closes the window. The window's place and size are kept for the next one while the app runs.
/// </summary>
public sealed class SheetWindowHost
{
    private static Rect? _lastBounds;
    private static WindowState _lastState = WindowState.Normal;

    private readonly UserControl _view;
    private readonly string _templateKey;
    private readonly string _title;
    private ISheetHost? _host;
    private SheetWindow? _window;
    private bool _closing;

    private SheetWindowHost(UserControl view, string templateKey, string title)
    {
        _view = view;
        _templateKey = templateKey;
        _title = title;
        view.DataContextChanged += (_, e) => Watch(e.NewValue as ISheetHost);
        view.Unloaded += (_, _) => CloseWindow();
        view.Loaded += (_, _) => Watch(view.DataContext as ISheetHost);
        Watch(view.DataContext as ISheetHost);
    }

    /// <summary>Gives the view its sheet window; <paramref name="templateKey"/> names a DataTemplate in the view's resources.</summary>
    public static SheetWindowHost Attach(UserControl view, string templateKey, string title) => new(view, templateKey, title);

    private void Watch(ISheetHost? host)
    {
        if (ReferenceEquals(host, _host))
        {
            Sync();
            return;
        }
        if (_host is not null)
            _host.PropertyChanged -= OnChanged;
        CloseWindow();
        _host = host;
        if (_host is not null)
            _host.PropertyChanged += OnChanged;
        Sync();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ISheetHost.IsSheetOpen))
            _view.Dispatcher.BeginInvoke(Sync);
    }

    private void Sync()
    {
        if (_host is null || !_view.IsLoaded || !_host.IsSheetOpen)
        {
            CloseWindow();
            return;
        }
        if (_window is not null)
        {
            if (_window.WindowState == WindowState.Minimized)
                _window.WindowState = _lastState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            _window.Activate();
            return;
        }
        if (_view.TryFindResource(_templateKey) is not DataTemplate template)
            return;
        var window = new SheetWindow(_host, template, _title);
        if (_lastBounds is { } bounds && OnSomeScreen(bounds))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = bounds.Left;
            window.Top = bounds.Top;
            window.Width = bounds.Width;
            window.Height = bounds.Height;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }
        window.Closing += (_, _) => Remember(window);
        window.Closed += (_, _) => OnClosed(window);
        _window = window;
        window.Show();
        if (_lastState == WindowState.Maximized)
            window.WindowState = WindowState.Maximized;
    }

    private static bool OnSomeScreen(Rect bounds) =>
        bounds.Width > 100 && bounds.Height > 100
        && new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
            .IntersectsWith(new Rect(bounds.Left + 40, bounds.Top + 10, 80, 30));

    private static void Remember(Window window)
    {
        _lastState = window.WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
        var bounds = window.WindowState == WindowState.Normal
            ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
            : window.RestoreBounds;
        if (!bounds.IsEmpty)
            _lastBounds = bounds;
    }

    private void OnClosed(SheetWindow window)
    {
        if (!ReferenceEquals(window, _window))
            return;
        _window = null;
        // The player closed the window: the sheet is closed in the screen too (it was the app that closed it otherwise).
        if (!_closing && _host is { IsSheetOpen: true } host && host.CloseSheetCommand.CanExecute(null))
            host.CloseSheetCommand.Execute(null);
    }

    private void CloseWindow()
    {
        if (_window is not { } window)
            return;
        _closing = true;
        try
        {
            window.Close();
        }
        finally
        {
            _closing = false;
            _window = null;
        }
    }
}
