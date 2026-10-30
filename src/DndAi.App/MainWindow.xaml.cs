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
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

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
