using System.Windows;
using System.Windows.Controls;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;
using Microsoft.Win32;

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

    private void OnImportManuals(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel { Manuals: { } manuals } || !manuals.ImportCommand.CanExecute(null))
            return;
        var dialog = new OpenFileDialog
        {
            Title = "Importar manuales de D&D 5.5e",
            Filter = "Manuales (*.pdf;*.md;*.txt)|" + string.Join(";", ManualLibrary.Extensions.Select(x => "*" + x)),
            Multiselect = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            manuals.ImportCommand.Execute(dialog.FileNames);
    }
}
