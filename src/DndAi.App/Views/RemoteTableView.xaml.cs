using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class RemoteTableView : UserControl
{
    private RemoteTableViewModel? _viewModel;

    public RemoteTableView()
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
        _viewModel = e.NewValue as RemoteTableViewModel;
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged += OnEntriesChanged;
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Scroller.ScrollToEnd());

    // A picture from this PC to go with the next message.
    private void OnAttachImage(object sender, RoutedEventArgs e)
    {
        if (DataContext is RemoteTableViewModel vm && ImagePicker.Pick(this, "Imagen para la mesa") is { } path)
            vm.AttachFileCommand.Execute(path);
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            e.Handled = true;
            if (_viewModel?.SendCommand.CanExecute(null) == true)
                _viewModel.SendCommand.Execute(null);
        }
    }
}
