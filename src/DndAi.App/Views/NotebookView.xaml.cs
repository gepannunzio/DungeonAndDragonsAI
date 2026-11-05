using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DndAi.Core.ViewModels;

namespace DndAi.App.Views;

public partial class NotebookView : UserControl
{
    public NotebookView()
    {
        InitializeComponent();
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        if (DataContext is not NotebookViewModel { Folder: { } folder } notebook)
            return;
        notebook.Save();
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }
}
