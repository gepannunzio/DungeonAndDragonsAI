using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class RemoteDmView : UserControl
{
    private RemoteDmViewModel? _viewModel;

    public RemoteDmView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged -= OnEntriesChanged;
        _viewModel = e.NewValue as RemoteDmViewModel;
        if (_viewModel is not null)
        {
            _viewModel.Entries.CollectionChanged += OnEntriesChanged;
            Dispatcher.BeginInvoke(() => Scroller.ScrollToEnd());
        }
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Scroller.ScrollToEnd());

    // A picture from this PC to go with the next message; it goes up to the host's PC first.
    private void OnAttachImage(object sender, RoutedEventArgs e)
    {
        if (DataContext is RemoteDmViewModel vm && ImagePicker.Pick(this, "Imagen para la mesa") is { } path)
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
