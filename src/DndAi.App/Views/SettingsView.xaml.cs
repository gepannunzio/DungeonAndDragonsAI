using System.Windows;
using System.Windows.Controls;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    // PasswordBox.Password is not bindable, by design; copy it into the view model by hand.
    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm)
            vm.ApiKey = KeyBox.Password;
    }
}
