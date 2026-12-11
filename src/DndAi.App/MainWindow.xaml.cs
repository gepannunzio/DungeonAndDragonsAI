using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.ViewModels;

namespace DndAi.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Closing the window closes an open lobby, so the other players' pages say so.
        Closing += (_, _) => _ = ViewModel.ShutdownAsync();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old)
                old.PropertyChanged -= OnViewModelChanged;
            if (e.NewValue is MainViewModel model)
                model.PropertyChanged += OnViewModelChanged;
        };
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsImmersive))
            SetFullScreen(ViewModel.IsImmersive);
    }

    /// <summary>How the window was before the immersive mode took the whole screen; null while it is not immersive.</summary>
    private (WindowStyle Style, ResizeMode Resize, WindowState State)? _beforeFullScreen;

    /// <summary>The immersive mode covers the whole screen, the taskbar too; leaving it puts the window back as it was.</summary>
    private void SetFullScreen(bool on)
    {
        if (on)
        {
            if (_beforeFullScreen is not null)
                return;
            _beforeFullScreen = (WindowStyle, ResizeMode, WindowState);
            // A window maximized with its frame keeps out of the taskbar: it goes back to normal first, then fills the screen.
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else if (_beforeFullScreen is { } before)
        {
            _beforeFullScreen = null;
            WindowState = WindowState.Normal;
            WindowStyle = before.Style;
            ResizeMode = before.Resize;
            WindowState = before.State == WindowState.Minimized ? WindowState.Normal : before.State;
        }
    }

    private CampaignSummary? Selected => CampaignList.SelectedItem as CampaignSummary;

    private void OnCampaignDoubleClick(object sender, MouseButtonEventArgs e) => ViewModel.OpenCampaignCommand.Execute(Selected);

    private void OnCampaignKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            ViewModel.OpenCampaignCommand.Execute(Selected);
        else if (e.Key == Key.Delete)
            ConfirmDelete(Selected);
        else if (e.Key == Key.F2)
            _ = RenameAsync(Selected);
    }

    /// <summary>The campaign a menu item or button belongs to: the item it was opened on, not whatever is selected.</summary>
    private static CampaignSummary? CampaignOf(object sender) => (sender as FrameworkElement)?.DataContext as CampaignSummary;

    private void OnOpenMenu(object sender, RoutedEventArgs e) => ViewModel.OpenCampaignCommand.Execute(CampaignOf(sender));

    private void OnRenameMenu(object sender, RoutedEventArgs e) => _ = RenameAsync(CampaignOf(sender));

    /// <summary>The «⋯» button opens the same menu as a right click, under itself.</summary>
    private void OnCampaignMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button)
            return;
        CampaignList.SelectedItem = button.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private async Task RenameAsync(CampaignSummary? campaign)
    {
        if (campaign is null)
            return;
        var name = campaign.Name;
        while (true)
        {
            var dialog = new Views.RenameDialog(name) { Owner = this };
            if (dialog.ShowDialog() != true)
                return;
            name = dialog.NewName;
            var problem = await ViewModel.RenameCampaignAsync(campaign, name);
            if (problem is null)
                return;
            MessageBox.Show(this, problem, "Renombrar campaña", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnCopyRoomInvite(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Room.OnlineLink is not { Length: > 0 } link)
            return;
        try
        {
            Clipboard.SetText(link);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Another program is holding the clipboard; the invite is still there to select and copy by hand.
        }
    }

    private void OnDeleteMenu(object sender, RoutedEventArgs e) => ConfirmDelete(CampaignOf(sender));

    private const string CampaignFilter = "Campaña de DndAi (*.dndai)|*.dndai";

    // A file to share the campaign with friends.
    private async void OnExportMenu(object sender, RoutedEventArgs e)
    {
        if (CampaignOf(sender) is not { } campaign)
            return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar campaña",
            Filter = CampaignFilter,
            DefaultExt = DndAi.Core.Campaigns.CampaignArchive.Extension,
            FileName = FileNameOf(campaign.Name, "campaña"),
        };
        if (dialog.ShowDialog(this) != true)
            return;
        var problem = await ViewModel.ExportCampaignAsync(campaign, dialog.FileName);
        MessageBox.Show(this,
            problem ?? $"Listo: «{campaign.Name}» quedó en {dialog.FileName}.\n\nPasale ese archivo a tus amigos: lo suman con «Importar…» arriba de su lista de campañas. "
                + "Va la campaña con sus imágenes y el cuaderno del DM; tus notas personales no van.",
            "Exportar campaña", MessageBoxButton.OK, problem is null ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    /// <summary>A file name made of the campaign's name, without the characters Windows refuses.</summary>
    private static string FileNameOf(string name, string fallback)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var fileName = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray()).Trim();
        return fileName.Length > 0 ? fileName : fallback;
    }

    // The story as a book: one web page the browser opens, to read, print or save as PDF (Ctrl+P).
    private async void OnBookMenu(object sender, RoutedEventArgs e)
    {
        if (CampaignOf(sender) is not { } campaign)
            return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Libro de la campaña",
            Filter = "Página web (*.html)|*.html",
            DefaultExt = ".html",
            FileName = FileNameOf(campaign.Name, "campaña") + " - libro",
        };
        if (dialog.ShowDialog(this) != true)
            return;
        string? problem;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            problem = await ViewModel.WriteCampaignBookAsync(campaign, dialog.FileName, BookFonts());
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (problem is not null)
        {
            MessageBox.Show(this, problem, "Libro de la campaña", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"El libro quedó en {dialog.FileName}. Abrilo con tu navegador; para imprimirlo o guardarlo en PDF, Ctrl+P.",
                "Libro de la campaña", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>The app's own book faces (SIL OFL 1.1, the files as they are), so the book looks the same on any PC.</summary>
    private static IReadOnlyList<DndAi.Core.Story.BookFont> BookFonts()
    {
        var fonts = new List<DndAi.Core.Story.BookFont>();
        foreach (var (family, weight, italic, file) in new[]
                 {
                     ("Cinzel", 700, false, "Cinzel-700.ttf"),
                     ("EB Garamond", 400, false, "EBGaramond-400.ttf"),
                     ("EB Garamond", 400, true, "EBGaramond-400-Italic.ttf"),
                     ("EB Garamond", 600, false, "EBGaramond-600.ttf"),
                     ("IM FELL English", 400, false, "IMFeENrm28P.ttf"),
                     ("IM FELL English", 400, true, "IMFeENit28P.ttf"),
                 })
        {
            try
            {
                if (Application.GetResourceStream(new Uri($"pack://application:,,,/Fonts/{file}")) is not { } resource)
                    continue;
                using var stream = resource.Stream;
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                fonts.Add(new DndAi.Core.Story.BookFont(family, weight, italic, memory.ToArray()));
            }
            catch (IOException)
            {
                // Without it the browser uses a book face of its own.
            }
        }
        return fonts;
    }

    // A campaign someone shared: it joins the list as a new one and opens.
    private async void OnImportCampaign(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Importar campaña", Filter = CampaignFilter, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true)
            return;
        var answer = MessageBox.Show(this,
            "¿La seguís desde donde quedó?\n\nSí: seguís la historia donde la dejaron.\nNo: la empezás desde el principio, con el mismo mundo, los mismos personajes y el mismo plan.",
            "Importar campaña", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel)
            return;
        var problem = await ViewModel.ImportCampaignAsync(dialog.FileName, fromTheStart: answer == MessageBoxResult.No);
        if (problem is not null)
            MessageBox.Show(this, problem, "Importar campaña", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ConfirmDelete(CampaignSummary? campaign)
    {
        if (campaign is null)
            return;
        var answer = MessageBox.Show(this, $"¿Borrar la campaña \"{campaign.Name}\"? No se puede deshacer.", "Borrar campaña",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Yes)
            ViewModel.DeleteCampaignCommand.Execute(campaign);
    }
}
