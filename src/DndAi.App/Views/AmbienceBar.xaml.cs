using System.Diagnostics;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace DndAi.App.Views;

public partial class AmbienceBar : UserControl
{
    public AmbienceBar()
    {
        InitializeComponent();
    }

    /// <summary>Opens the mood's YouTube search in the browser. Only YouTube searches are opened.</summary>
    private void OnOpenYouTube(object sender, RequestNavigateEventArgs e)
    {
        e.Handled = true;
        var url = e.Uri?.AbsoluteUri;
        if (url is null || !url.StartsWith("https://www.youtube.com/results?", StringComparison.Ordinal))
            return;
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
}
