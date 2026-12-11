using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DndAi.Core.ViewModels;
using Microsoft.Win32;

namespace DndAi.App.Views;

/// <summary>The gallery over a screen: the clipboard, the save dialog and Windows' viewer live here; the rest in GalleryViewModel.</summary>
public partial class GalleryOverlay : UserControl
{
    public GalleryOverlay()
    {
        InitializeComponent();
        // Shown: take the keyboard, so Esc and the arrows work.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
                Dispatcher.BeginInvoke(() => Focus(), DispatcherPriority.Input);
        };
    }

    private GalleryViewModel? Gallery => DataContext as GalleryViewModel;

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Gallery is not { Selected: { } picture } gallery)
            return;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.UriSource = new Uri(picture.Path);
            bitmap.EndInit();
            bitmap.Freeze();
            Clipboard.SetImage(bitmap);
            gallery.Status = "Copiada: pegala donde quieras.";
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException or COMException or ExternalException)
        {
            gallery.Status = "No se pudo copiar la imagen. Probá de nuevo en un momento.";
        }
    }

    private void OnSaveAs(object sender, RoutedEventArgs e)
    {
        if (Gallery is not { Selected: { } picture } gallery)
            return;
        var extension = Path.GetExtension(picture.Path);
        if (extension.Length == 0)
            extension = ".png";
        var dialog = new SaveFileDialog
        {
            Title = "Guardar la imagen",
            FileName = picture.FileName,
            DefaultExt = extension,
            Filter = $"Imagen (*{extension})|*{extension}",
            AddExtension = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            gallery.SaveCopy(picture, dialog.FileName);
    }

    private void OnOpenOutside(object sender, RoutedEventArgs e)
    {
        if (Gallery is { Selected: { } picture })
            PictureViewer.OpenPath(picture.Path);
    }
}
