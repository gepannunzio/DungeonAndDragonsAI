using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using DndAi.Core.Ambience;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Notebook;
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
        // Big pictures the player brings (portraits, the chat) are made smaller before they are kept or sent.
        DndAi.Core.Images.ImageFiles.Shrink = ImageShrinker.Shrink;

        var content = GameContent.Load();
        var store = new JsonCampaignStore(JsonCampaignStore.DefaultDirectory);
        var settings = new JsonSettingsStore(JsonSettingsStore.DefaultPath);
        ThemeManager.Apply(Appearance.From(settings.Load()));
        var keys = new ApiKeyProvider(settings, new DpapiSecretProtector());
        var rules = RulesFolders.Default.EnsureWritten(content);
        // Each campaign's notebook (its context folder), which the DM reads and keeps.
        var notebooks = new NotebookStore(NotebookStore.DefaultRoot);
        var dmFactory = new DungeonMasterFactory(keys, settings, store, content, new ClaudeCliRunner(), rules, ClaudeCodeDungeonMaster.DefaultWorkRoot,
            notebooks: notebooks);
        var campaigns = new CampaignFactory(content, settings, rules);

        // The DM's voice: natural voices (Supertonic) first, then the basic ones (Piper). Each engine's files are downloaded
        // the first time one of its voices speaks.
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        var voiceTemp = Path.Combine(Path.GetTempPath(), "DndAi", "voz");
        var player = new WavPlayer();
        var speaker = new VoiceRouter(
            new SupertonicSpeaker(new SupertonicInstaller(Supertonic.DefaultDirectory, http), dir => new SherpaSupertonic(dir), player, voiceTemp),
            new PiperSpeaker(new PiperInstaller(Piper.DefaultDirectory, http), new ClaudeCliRunner(), player, voiceTemp));

        // The DM's pictures: the engine and the model are downloaded the first time one is drawn. The model is large, so
        // the download has no overall timeout; the installer stops one that stalls.
        var imageEngine = new ImageEngineInstaller(StableDiffusion.DefaultDirectory, new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
        var images = new StableDiffusionGenerator(imageEngine, new ClaudeCliRunner());

        // The scene's music: free tracks downloaded the first time each one plays.
        var ambience = new AmbienceInstaller(AmbienceInstaller.DefaultDirectory, http);

        // The app's short sounds (dice, a critical, a page...), made from math and kept as WAV files the first time.
        var sounds = new DndAi.Core.Audio.SoundEffectsLibrary(DndAi.Core.Audio.SoundEffectsLibrary.DefaultDirectory);
        DndAi.Core.Audio.Sfx.Player = new SoundEffectsPlayer(sounds, settings);
        _ = Task.Run(() =>
        {
            try
            {
                sounds.MakeAll();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Each sound is tried again when it is played.
            }
        });

        // Playing from afar: the room server (relay/) the app publishes to the host's Cloudflare account on the first start,
        // or one deployed by hand, set in Configuración.
        // The books that came with the app (a "biblioteca" folder next to DndAi.exe) are installed in the library once.
        var manuals = new ManualLibrary(rules.Manuals, WindowsScannedPdfReader.TryCreate());
        _ = InstallBundledBooksAsync(manuals);

        var viewModel = new MainViewModel(store, campaigns, settings, keys, dmFactory, dmFactory, applyAppearance: ThemeManager.Apply, speaker: speaker,
            images: images, lobbyRelays: () => RelayInvite.Normalize(settings.Load().RelayUrl) is { } relay ? new RelayHost(relay) : null,
            manuals: manuals, notebooks: notebooks, ambienceSource: ambience, music: new MusicPlayer(), relayDeployer: new CloudflareRelayDeployer(http));
        var window = new MainWindow { DataContext = viewModel };
        // The app ends with this window, even with a sheet window still open on another monitor.
        MainWindow = window;
        // Something at the table needs the player while they look elsewhere: the taskbar blinks.
        AttentionFlasher.Follow(window, settings);
        window.Show();
        await viewModel.InitializeAsync();
    }

    private static async Task InstallBundledBooksAsync(ManualLibrary manuals)
    {
        try
        {
            var bundle = Path.Combine(AppContext.BaseDirectory, ManualLibrary.BundleFolderName);
            await Task.Run(() => manuals.InstallBundledAsync(bundle));
        }
        catch (Exception)
        {
            // A book that cannot be installed now is not worth stopping the app; Configuración → Biblioteca imports it by hand.
        }
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Error inesperado", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
