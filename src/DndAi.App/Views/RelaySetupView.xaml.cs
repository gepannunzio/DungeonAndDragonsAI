using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class RelaySetupView : UserControl
{
    public RelaySetupView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is INotifyPropertyChanged old)
                old.PropertyChanged -= OnViewModelChanged;
            if (e.NewValue is INotifyPropertyChanged now)
                now.PropertyChanged += OnViewModelChanged;
        };
    }

    // PasswordBox.Password is not bindable, by design; copy it into the view model by hand.
    private void OnTokenChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is RelaySetupViewModel vm)
            vm.Token = TokenBox.Password;
    }

    /// <summary>The view model forgets the token once it is used; so does the box.</summary>
    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RelaySetupViewModel.Token) && sender is RelaySetupViewModel { Token.Length: 0 } && TokenBox.Password.Length > 0)
            TokenBox.Clear();
    }

    private void OnOpenLink(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }
}
