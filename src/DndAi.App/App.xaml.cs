using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.Speech;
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

        // The DM's voice: Piper and the voice are downloaded the first time they are needed.
        var piper = new PiperInstaller(Piper.DefaultDirectory, new HttpClient { Timeout = TimeSpan.FromMinutes(10) });
        var speaker = new PiperSpeaker(piper, new ClaudeCliRunner(), new WavPlayer(), Path.Combine(Path.GetTempPath(), "DndAi", "voz"));

        // The DM's pictures: the engine and the model are downloaded the first time one is drawn. The model is large, so
        // the download has no overall timeout; the installer stops one that stalls.
        var imageEngine = new ImageEngineInstaller(StableDiffusion.DefaultDirectory, new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
        var images = new StableDiffusionGenerator(imageEngine, new ClaudeCliRunner());

        var viewModel = new MainViewModel(store, campaigns, settings, keys, dmFactory, dmFactory, applyAppearance: ThemeManager.Apply, speaker: speaker,
            images: images);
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
