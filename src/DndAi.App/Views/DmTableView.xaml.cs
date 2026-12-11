using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class DmTableView : UserControl
{
    private DmTableViewModel? _viewModel;

    public DmTableView()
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
        _viewModel = e.NewValue as DmTableViewModel;
        if (_viewModel is not null)
            _viewModel.Entries.CollectionChanged += OnEntriesChanged;
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() => Scroller.ScrollToEnd());

    // A picture from this PC to go with the next message.
    private void OnAttachImage(object sender, RoutedEventArgs e)
    {
        if (DataContext is DmTableViewModel vm && ImagePicker.Pick(this, "Imagen para la mesa") is { } path)
            vm.AttachFileCommand.Execute(path);
    }

    // A picture of the place, seen from above, to lay under the board's grid.
    private void OnChooseBoardPicture(object sender, RoutedEventArgs e)
    {
        if (DataContext is DmTableViewModel vm && ImagePicker.Pick(this, "Imagen de fondo del mapa") is { } path)
            vm.BoardEditor.ChooseBackgroundCommand.Execute(path);
    }

    // A picture for the chosen creature's tokens.
    private void OnChooseTokenPortrait(object sender, RoutedEventArgs e)
    {
        if (DataContext is DmTableViewModel vm && ImagePicker.Pick(this, "Retrato de la criatura") is { } path)
            vm.BoardEditor.ChooseTokenPortraitCommand.Execute(path);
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
