using System.Windows;
using Microsoft.Win32;

namespace DndAi.App.Views;

/// <summary>The file dialog for a picture of the player's own (a portrait, or one for the chat).</summary>
public static class ImagePicker
{
    public static string? Pick(DependencyObject from, string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = "Imágenes (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
            Multiselect = false,
        };
        return dialog.ShowDialog(Window.GetWindow(from)) == true ? dialog.FileName : null;
    }
}
