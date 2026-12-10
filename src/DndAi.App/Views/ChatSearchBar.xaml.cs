using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class ChatSearchBar : UserControl
{
    public ChatSearchBar()
    {
        InitializeComponent();
        // Opening the search puts the cursor in its box.
        IsVisibleChanged += (_, _) => FocusBox();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ChatSearchViewModel old)
                old.PropertyChanged -= OnSearchChanged;
            if (e.NewValue is ChatSearchViewModel search)
                search.PropertyChanged += OnSearchChanged;
        };
    }

    private void OnSearchChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatSearchViewModel.IsOpen))
            FocusBox();
    }

    private void FocusBox()
    {
        if (DataContext is ChatSearchViewModel { IsOpen: true })
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                Box.Focus();
                Box.SelectAll();
            });
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ChatSearchViewModel search)
            return;
        switch (e.Key)
        {
            case Key.Enter when Keyboard.Modifiers == ModifierKeys.Shift:
                search.PreviousCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Enter:
                search.NextCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                search.CloseCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
