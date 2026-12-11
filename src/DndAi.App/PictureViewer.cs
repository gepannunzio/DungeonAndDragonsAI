using System.Diagnostics;
using System.IO;
using System.Windows;
using DndAi.Core.ViewModels;

namespace DndAi.App;

/// <summary>Opens one of the DM's pictures in Windows' own viewer, full size.</summary>
public static class PictureViewer
{
    public static void Open(object sender)
    {
        if (sender is FrameworkElement { DataContext: ChatImageViewModel { ImagePath: { } path } })
            OpenPath(path);
    }

    public static void OpenPath(string path)
    {
        if (File.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
