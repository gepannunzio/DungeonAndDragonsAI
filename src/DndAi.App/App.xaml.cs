using System.Windows;
using System.Windows.Threading;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.ViewModels;

namespace DndAi.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        var content = GameContent.Load();
        var store = new JsonCampaignStore(JsonCampaignStore.DefaultDirectory);
        var settings = new JsonSettingsStore(JsonSettingsStore.DefaultPath);
        ThemeManager.Apply(Appearance.From(settings.Load()));
        var keys = new ApiKeyProvider(settings, new DpapiSecretProtector());
        var srd = SrdFiles.EnsureWritten(content, SrdFiles.DefaultDirectory);
        var dmFactory = new DungeonMasterFactory(keys, settings, store, content, new ClaudeCliRunner(), srd, ClaudeCodeDungeonMaster.DefaultWorkRoot);
        var campaigns = new CampaignFactory(content, settings, srd);

        var viewModel = new MainViewModel(store, campaigns, settings, keys, dmFactory, dmFactory, applyAppearance: ThemeManager.Apply);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.InitializeAsync();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Error inesperado", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
