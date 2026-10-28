using System.Windows;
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
            ConfirmDelete();
    }

    private void OnOpenMenu(object sender, RoutedEventArgs e) => ViewModel.OpenCampaignCommand.Execute(Selected);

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

    private void OnDeleteMenu(object sender, RoutedEventArgs e) => ConfirmDelete();

    private void ConfirmDelete()
    {
        if (Selected is not { } campaign)
            return;
        var answer = MessageBox.Show(this, $"¿Borrar la campaña \"{campaign.Name}\"? No se puede deshacer.", "Borrar campaña",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Yes)
            ViewModel.DeleteCampaignCommand.Execute(campaign);
    }
}
