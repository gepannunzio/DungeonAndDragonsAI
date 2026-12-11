using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Rules;
using DndAi.Core.Settings;
using DndAi.Core.Speech;

namespace DndAi.Core.ViewModels;

/// <summary>The groups the settings page is split into, one shown at a time.</summary>
public enum SettingsPage
{
    Look,
    Sound,
    Images,
    DungeonMaster,
    Rules,
    Online,
}

/// <summary>One entry of the settings page's side list: "Apariencia", with what it holds under it.</summary>
public sealed record SettingsSection(SettingsPage Page, string Name, string Hint);

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _store;
    private readonly ApiKeyProvider _keys;
    private readonly Action _onClose;
    private readonly Func<string?, string?> _findClaude;
    private readonly Action<Appearance> _applyAppearance;
    private readonly Appearance _savedAppearance;
    private readonly Action? _setupRelay;

    /// <param name="applyAppearance">Switches the app's look; called as the player picks a theme or a font, so they see it before saving.</param>
    public SettingsViewModel(ISettingsStore store, ApiKeyProvider keys, Action onClose, Func<string?, string?>? findClaude = null,
        Action<Appearance>? applyAppearance = null, ISpeaker? speaker = null, IImageGenerator? images = null, string? testImagePath = null,
        ManualLibrary? manuals = null, Action? setupRelay = null)
    {
        _setupRelay = setupRelay;
        Manuals = manuals is null ? null : new ManualsViewModel(manuals);
        _store = store;
        _keys = keys;
        _onClose = onClose;
        _findClaude = findClaude ?? (path => ClaudeCliLocator.Find(path));
        _applyAppearance = applyAppearance ?? (_ => { });
        var settings = _store.Load();
        _savedAppearance = Appearance.From(settings);
        _sheetFont = UiFonts.ById(settings.SheetFont);
        _speaker = speaker;
        _voiceEnabled = settings.VoiceEnabled;
        _voice = Voices.FirstOrDefault(v => v.Id == settings.VoiceId) ?? Voices.FirstOrDefault();
        _voiceRate = Math.Clamp(settings.VoiceRate, 0.5, 2.0);
        _chatFont = UiFonts.ById(settings.ChatFont);
        _chatFontSize = Appearance.ClampChatFontSize(settings.ChatFontSize);
        _liveNarration = settings.LiveNarration;
        _npcVoices = settings.NpcVoices;
        _suggestActions = settings.SuggestActions;
        _boardFog = settings.BoardFog;
        _duckMusicForVoice = settings.DuckMusicForVoice;
        _soundEffectsEnabled = settings.SoundEffectsEnabled;
        _soundEffectsVolume = Math.Clamp(settings.SoundEffectsVolume, 0, 1);
        _attentionAlerts = settings.AttentionAlerts;
        _visualEffects = settings.VisualEffects;
        _dice3D = settings.Dice3D;
        _images = images;
        _testImagePath = testImagePath ?? Path.Combine(Path.GetTempPath(), "DndAi", "prueba-imagen.png");
        _imagesEnabled = settings.ImagesEnabled;
        _ambienceEnabled = settings.AmbienceEnabled;
        _ambienceVolume = Math.Clamp(settings.AmbienceVolume, 0, 1);
        _imageBackend = ImageBackends.First(o => o.Value == StableDiffusion.ParseBackend(settings.ImageBackend));
        _model = settings.Model;
        _engine = EngineOptions.First(o => o.Value == settings.Engine);
        _claudeExecutablePath = settings.ClaudeExecutablePath ?? "";
        _relayUrl = settings.RelayUrl;
        HasApiKey = _keys.GetApiKey() is not null;
        UpdateClaudeStatus();
        _section = Sections[0];
    }

    public IReadOnlyList<SettingsSection> Sections { get; } =
    [
        new(SettingsPage.Look, "Apariencia", "Las letras de la hoja y del chat, y su tamaño"),
        new(SettingsPage.Sound, "Voz, música y sonidos", "La voz del DM, la música, los efectos y los avisos"),
        new(SettingsPage.Images, "Imágenes", "Los dibujos del DM"),
        new(SettingsPage.DungeonMaster, "Dungeon Master", "Claude Code o API, y el modelo"),
        new(SettingsPage.Rules, "Biblioteca", "Tus libros: reglas, guías del DM, monstruos, aventuras"),
        new(SettingsPage.Online, "Jugar online", "El servidor de salas para tus amigos"),
    ];

    /// <summary>The group shown on the right.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowLook), nameof(ShowSound), nameof(ShowImages), nameof(ShowDungeonMaster), nameof(ShowRules), nameof(ShowOnline))]
    private SettingsSection _section;

    public bool ShowLook => Section.Page == SettingsPage.Look;

    public bool ShowSound => Section.Page == SettingsPage.Sound;

    public bool ShowImages => Section.Page == SettingsPage.Images;

    public bool ShowDungeonMaster => Section.Page == SettingsPage.DungeonMaster;

    public bool ShowRules => Section.Page == SettingsPage.Rules;

    public bool ShowOnline => Section.Page == SettingsPage.Online;

    /// <summary>Shows one group, such as the Dungeon Master's when Claude is missing.</summary>
    public void Show(SettingsPage page) => Section = Sections.First(s => s.Page == page);

    /// <summary>The player's own 2024 rulebooks; null when the app was started without a books folder (tests).</summary>
    public ManualsViewModel? Manuals { get; }

    public IReadOnlyList<Option<DmEngine>> EngineOptions { get; } =
    [
        new(DmEngine.ClaudeCode, "Claude Code (usa tu suscripción de Claude, sin API key)"),
        new(DmEngine.Api, "API de Anthropic (API key, se paga por uso)"),
    ];

    public IReadOnlyList<Option<string>> ModelOptions { get; } =
    [
        new("claude-opus-5-5", "Claude Opus 5.5 (mejor narración)"),
        new("claude-sonnet-5-5", "Claude Sonnet 5.5 (más rápido y económico)"),
        new("claude-haiku-5-5", "Claude Haiku 5.5 (el más rápido)"),
    ];

    public IReadOnlyList<UiFont> Fonts => UiFonts.All;

    private readonly ISpeaker? _speaker;

    public bool HasVoice => _speaker is not null;

    public IReadOnlyList<VoiceInfo> Voices => _speaker?.Voices ?? [];

    [ObservableProperty]
    private bool _voiceEnabled;

    [ObservableProperty]
    private VoiceInfo? _voice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VoiceRateText))]
    private double _voiceRate;

    public string VoiceRateText => $"{VoiceRate:0.0#}x";

    /// <summary>A download in progress, or what went wrong with the voice test.</summary>
    [ObservableProperty]
    private string? _voiceStatus;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestVoiceCommand))]
    private bool _isTestingVoice;

    private bool CanTestVoice() => HasVoice && !IsTestingVoice;

    /// <summary>Reads a line with the chosen voice and speed, before saving. The first time it downloads the voice.</summary>
    [RelayCommand(CanExecute = nameof(CanTestVoice))]
    private async Task TestVoiceAsync()
    {
        IsTestingVoice = true;
        VoiceStatus = "Preparando la voz...";
        if (_speaker is IReportsSpeechProgress reporting)
            reporting.Progress = new Progress<string>(message => VoiceStatus = message);
        try
        {
            VoiceStatus = "Hablando...";
            await _speaker!.SpeakAsync("La puerta de la taberna se abre con un crujido. Adentro, el fuego ilumina caras que se dan vuelta para mirarte.",
                Voice?.Id, VoiceRate);
            VoiceStatus = null;
        }
        catch (SpeechException ex)
        {
            VoiceStatus = ex.Message;
        }
        finally
        {
            IsTestingVoice = false;
        }
    }

    /// <summary>Play the music for the mood the DM sets.</summary>
    [ObservableProperty]
    private bool _ambienceEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AmbienceVolumeText))]
    private double _ambienceVolume;

    public string AmbienceVolumeText => $"{AmbienceVolume * 100:0}%";

    private readonly IImageGenerator? _images;
    private readonly string _testImagePath;

    public bool HasImages => _images is not null;

    /// <summary>Draw each picture the DM asks for as soon as the reply comes in.</summary>
    [ObservableProperty]
    private bool _imagesEnabled;

    public IReadOnlyList<Option<Images.ImageBackend>> ImageBackends { get; } =
    [
        new(Images.ImageBackend.Cuda, "Placa NVIDIA (más rápido)"),
        new(Images.ImageBackend.Vulkan, "Otra placa (AMD o Intel)"),
    ];

    [ObservableProperty]
    private Option<Images.ImageBackend> _imageBackend;

    /// <summary>The first download is large; said before the player starts it.</summary>
    public string ImageDownloadText =>
        $"La primera imagen baja el motor y el modelo (unos {StableDiffusion.Gigabytes(StableDiffusion.DownloadBytes)}) una sola vez. Después funciona sin internet.";

    [ObservableProperty]
    private string? _imageStatus;

    /// <summary>The test picture, once drawn.</summary>
    [ObservableProperty]
    private string? _testImage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestImageCommand))]
    private bool _isTestingImage;

    private bool CanTestImage() => HasImages && !IsTestingImage;

    /// <summary>Downloads the engine if needed and draws one picture with the chosen card, before saving.</summary>
    [RelayCommand(CanExecute = nameof(CanTestImage))]
    private async Task TestImageAsync()
    {
        IsTestingImage = true;
        TestImage = null;
        ImageStatus = "Preparando...";
        try
        {
            await _images!.GenerateAsync(TestPicture, _testImagePath, ImageBackend.Value, progress: new Progress<string>(message =>
            {
                if (IsTestingImage)
                    ImageStatus = message;
            }));
            ImageStatus = null;
            TestImage = _testImagePath;
        }
        catch (ImageException ex)
        {
            ImageStatus = ex.Message;
        }
        finally
        {
            IsTestingImage = false;
        }
    }

    public static readonly ImageRequest TestPicture = new(ImageKind.Scene,
        "A cozy medieval tavern at night, a crackling fireplace, adventurers around a wooden table with maps and candles, warm orange light");

    /// <summary>The font for what is written on the character sheet.</summary>
    [ObservableProperty]
    private UiFont _sheetFont;

    /// <summary>The font for the DM's narration and the player's lines.</summary>
    [ObservableProperty]
    private UiFont _chatFont;

    /// <summary>How big the chat's text is, in points; the player sees it change as they move the slider.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChatFontSizeText))]
    private double _chatFontSize;

    public double MinChatFontSize => Appearance.MinChatFontSize;

    public double MaxChatFontSize => Appearance.MaxChatFontSize;

    public string ChatFontSizeText => $"{ChatFontSize:0} pt";

    private Appearance CurrentAppearance =>
        new(UiThemes.DefaultId, SheetFont.Id, ChatFont.Id, Appearance.ClampChatFontSize(ChatFontSize), VisualEffects, Dice3D);

    /// <summary>The candlelight at the edges, letters that unfold, the dramatic moments; the player sees it change at once.</summary>
    [ObservableProperty]
    private bool _visualEffects;

    partial void OnVisualEffectsChanged(bool value) => _applyAppearance(CurrentAppearance);

    /// <summary>The tray's dice tumble in 3D and land on their number (with the visual effects on).</summary>
    [ObservableProperty]
    private bool _dice3D;

    partial void OnDice3DChanged(bool value) => _applyAppearance(CurrentAppearance);

    partial void OnSheetFontChanged(UiFont value) => _applyAppearance(CurrentAppearance);

    partial void OnChatFontChanged(UiFont value) => _applyAppearance(CurrentAppearance);

    partial void OnChatFontSizeChanged(double value) => _applyAppearance(CurrentAppearance);

    /// <summary>Show the DM's reply (and start reading it) while it is being written.</summary>
    [ObservableProperty]
    private bool _liveNarration;

    /// <summary>The characters who speak get natural voices of their own.</summary>
    [ObservableProperty]
    private bool _npcVoices;

    /// <summary>The DM ends each reply with a few ideas of what to do (playing alone).</summary>
    [ObservableProperty]
    private bool _suggestActions;

    /// <summary>Claude's board hides what the party does not see (fog of war).</summary>
    [ObservableProperty]
    private bool _boardFog;

    /// <summary>The music plays softer while the DM speaks.</summary>
    [ObservableProperty]
    private bool _duckMusicForVoice;

    /// <summary>The app's short sounds: dice, a critical, a page, a level up...</summary>
    [ObservableProperty]
    private bool _soundEffectsEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SoundEffectsVolumeText))]
    private double _soundEffectsVolume;

    public string SoundEffectsVolumeText => $"{SoundEffectsVolume * 100:0}%";

    /// <summary>Blink in the taskbar and chime when something needs the player and the app is behind other windows.</summary>
    [ObservableProperty]
    private bool _attentionAlerts;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesClaudeCode))]
    [NotifyPropertyChangedFor(nameof(UsesApi))]
    private Option<DmEngine> _engine;

    public bool UsesClaudeCode => Engine.Value == DmEngine.ClaudeCode;

    public bool UsesApi => Engine.Value == DmEngine.Api;

    /// <summary>Optional path to claude.exe. Empty searches PATH and the usual install folders.</summary>
    [ObservableProperty]
    private string _claudeExecutablePath;

    /// <summary>The room server for playing from afar (relay/worker.js on the host's free Cloudflare account). Empty: only the local network.</summary>
    [ObservableProperty]
    private string _relayUrl;

    /// <summary>Where Claude Code was found, or what to do when it was not.</summary>
    [ObservableProperty]
    private string _claudeStatus = "";

    [ObservableProperty]
    private bool _claudeFound;

    /// <summary>A new key typed by the player. Empty keeps the saved one.</summary>
    [ObservableProperty]
    private string _apiKey = "";

    [ObservableProperty]
    private string _model;

    [ObservableProperty]
    private bool _hasApiKey;

    [ObservableProperty]
    private string? _status;

    partial void OnClaudeExecutablePathChanged(string value) => UpdateClaudeStatus();

    private void UpdateClaudeStatus()
    {
        var path = string.IsNullOrWhiteSpace(ClaudeExecutablePath) ? null : ClaudeExecutablePath.Trim();
        var found = _findClaude(path);
        ClaudeFound = found is not null;
        ClaudeStatus = found is not null
            ? $"Claude Code encontrado: {found}"
            : path is not null
                ? "No existe un archivo en esa ruta."
                : "No encontré Claude Code. Instalalo desde claude.ai/code, abrí una terminal, ejecutá \"claude\" e iniciá sesión. Si ya lo tenés, indicá la ruta a claude.exe.";
    }

    [RelayCommand]
    private void CheckClaude() => UpdateClaudeStatus();

    [RelayCommand]
    private void Save()
    {
        if (!string.IsNullOrWhiteSpace(ApiKey))
        {
            if (!ApiKey.Trim().StartsWith("sk-ant-", StringComparison.Ordinal))
            {
                Status = "Esa no parece una API key de Anthropic (empiezan con \"sk-ant-\").";
                Show(SettingsPage.DungeonMaster);
                return;
            }
            _keys.SetApiKey(ApiKey);
            ApiKey = "";
        }
        var relay = Lobby.RelayInvite.Normalize(RelayUrl);
        if (!string.IsNullOrWhiteSpace(RelayUrl) && relay is null)
        {
            Status = "La dirección del servidor de salas no es válida. Tiene que ser como https://dndai-relay.tu-usuario.workers.dev.";
            Show(SettingsPage.Online);
            return;
        }
        _store.Save(_store.Load() with
        {
            Model = Model,
            Engine = Engine.Value,
            ClaudeExecutablePath = string.IsNullOrWhiteSpace(ClaudeExecutablePath) ? null : ClaudeExecutablePath.Trim(),
            Theme = UiThemes.DefaultId,
            SheetFont = SheetFont.Id,
            ChatFont = ChatFont.Id,
            VoiceEnabled = VoiceEnabled,
            VoiceId = Voice?.Id ?? new AppSettings().VoiceId,
            VoiceRate = VoiceRate,
            RelayUrl = relay ?? "",
            ImagesEnabled = ImagesEnabled,
            AmbienceEnabled = AmbienceEnabled,
            AmbienceVolume = AmbienceVolume,
            ImageBackend = StableDiffusion.BackendId(ImageBackend.Value),
            ChatFontSize = Appearance.ClampChatFontSize(ChatFontSize),
            LiveNarration = LiveNarration,
            NpcVoices = NpcVoices,
            SuggestActions = SuggestActions,
            BoardFog = BoardFog,
            DuckMusicForVoice = DuckMusicForVoice,
            SoundEffectsEnabled = SoundEffectsEnabled,
            SoundEffectsVolume = Math.Clamp(SoundEffectsVolume, 0, 1),
            AttentionAlerts = AttentionAlerts,
            VisualEffects = VisualEffects,
            Dice3D = Dice3D,
        });
        HasApiKey = _keys.GetApiKey() is not null;
        Status = "Guardado.";
        _onClose();
    }

    [RelayCommand]
    private void ForgetApiKey()
    {
        _keys.SetApiKey(null);
        HasApiKey = _keys.GetApiKey() is not null;
        Status = HasApiKey ? "Se borró la key guardada; se usa la variable ANTHROPIC_API_KEY." : "Se borró la API key.";
    }

    /// <summary>Whether the app can publish the room server itself (Cloudflare API token), instead of pasting an address.</summary>
    public bool CanSetupRelay => _setupRelay is not null;

    /// <summary>Leaves these settings unsaved and opens the room server setup.</summary>
    [RelayCommand]
    private void SetupRelay()
    {
        if (CurrentAppearance != _savedAppearance)
            _applyAppearance(_savedAppearance);
        _setupRelay?.Invoke();
    }

    /// <summary>Leaves without saving, and puts back the look that was saved.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (CurrentAppearance != _savedAppearance)
            _applyAppearance(_savedAppearance);
        _onClose();
    }
}
