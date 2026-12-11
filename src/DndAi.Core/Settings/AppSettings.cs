using System.Text.Json;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;

namespace DndAi.Core.Settings;

public sealed record AppSettings
{
    /// <summary>Engine for new campaigns. Claude Code uses the player's Claude subscription instead of a paid API key.</summary>
    public DmEngine Engine { get; init; } = DmEngine.ClaudeCode;

    /// <summary>Path to the <c>claude</c> executable when it is not on PATH. Empty means search for it.</summary>
    public string? ClaudeExecutablePath { get; init; }

    /// <summary>The API key, encrypted by an <see cref="ISecretProtector"/>. Never stored in plain text.</summary>
    public string? ProtectedApiKey { get; init; }

    public string Model { get; init; } = AnthropicDmModelClient.DefaultModel;

    /// <summary>Theme id from <see cref="UiThemes"/>.</summary>
    public string Theme { get; init; } = UiThemes.DefaultId;

    /// <summary>Font id from <see cref="UiFonts"/> for what is written on the character sheet. Empty keeps the theme's.</summary>
    public string SheetFont { get; init; } = UiFonts.ThemeDefault;

    /// <summary>Font id from <see cref="UiFonts"/> for the chat. Empty keeps the theme's.</summary>
    public string ChatFont { get; init; } = UiFonts.ThemeDefault;

    /// <summary>Whether the DM reads its replies aloud.</summary>
    public bool VoiceEnabled { get; init; } = true;

    /// <summary>The DM's voice, from <see cref="Speech.Supertonic.Voices"/> or <see cref="Speech.Piper.Voices"/>.</summary>
    public string VoiceId { get; init; } = "supertonic:" + Speech.Supertonic.DefaultVoiceId;

    /// <summary>How fast the DM speaks: 1 is normal, 0.5 to 2.</summary>
    public double VoiceRate { get; init; } = 1.0;

    /// <summary>
    /// Whether the DM's pictures are drawn as soon as a reply asks for one. Off by default, because the first picture
    /// downloads several gigabytes; with it off, each picture has a button to draw it.
    /// </summary>
    public bool ImagesEnabled { get; init; }

    /// <summary>Whether the app plays the music for the mood the DM sets.</summary>
    public bool AmbienceEnabled { get; init; } = true;

    /// <summary>How loud the music plays, from 0 to 1. Low, so the DM's voice is heard over it.</summary>
    public double AmbienceVolume { get; init; } = 0.3;

    /// <summary>Whether the music plays softer while the DM's voice speaks.</summary>
    public bool DuckMusicForVoice { get; init; } = true;

    /// <summary>Whether the DM's reply shows (and starts being read) while it is being written, instead of all at once at the end.</summary>
    public bool LiveNarration { get; init; } = true;

    /// <summary>Whether the characters who speak in the DM's replies get natural voices of their own (with a natural narrator voice).</summary>
    public bool NpcVoices { get; init; } = true;

    /// <summary>Whether the DM ends each reply with a few things the player's character could do (playing alone; off by default).</summary>
    public bool SuggestActions { get; init; }

    /// <summary>
    /// Whether the board Claude runs hides what the party does not see: behind walls, around corners, and whoever stands there
    /// (fog of war). The board of a table a person runs has the DM's own fog instead.
    /// </summary>
    public bool BoardFog { get; init; } = true;

    /// <summary>Whether the app plays its short sounds (dice, a critical, a page, a level up...).</summary>
    public bool SoundEffectsEnabled { get; init; } = true;

    /// <summary>How loud those sounds play, from 0 to 1.</summary>
    public double SoundEffectsVolume { get; init; } = 0.6;

    /// <summary>Whether the app blinks in the taskbar and chimes when something needs the player and the window is behind others.</summary>
    public bool AttentionAlerts { get; init; } = true;

    /// <summary>
    /// Whether the app shows its visual effects: the candlelight at the window's edges, letters that unfold, the screen losing
    /// its color at 0 hit points, the level-up and victory banners.
    /// </summary>
    public bool VisualEffects { get; init; } = true;

    /// <summary>Whether the dice tray rolls 3D dice that tumble and land on their number (only with <see cref="VisualEffects"/>).</summary>
    public bool Dice3D { get; init; } = true;

    /// <summary>Size of the chat's text, in points (the DM's narration; the rest scales with it).</summary>
    public double ChatFontSize { get; init; } = 18;

    /// <summary>"cuda" for NVIDIA cards, "vulkan" for other cards (<see cref="Images.StableDiffusion.ParseBackend"/>).</summary>
    public string ImageBackend { get; init; } = "cuda";

    /// <summary>How big the full character sheet is drawn: 1 fits the window's width, from <see cref="ViewModels.SheetZoomViewModel.Min"/> to <see cref="ViewModels.SheetZoomViewModel.Max"/>.</summary>
    public double SheetZoom { get; init; } = 1.0;

    /// <summary>Whether the campaign list on the left is hidden.</summary>
    public bool SidebarHidden { get; init; }

    /// <summary>The room server (relay/worker.js) the host deployed to play from afar, such as "https://dndai-relay.ana.workers.dev". Empty: only the local network.</summary>
    public string RelayUrl { get; init; } = "";

    /// <summary>
    /// Whether the app already offered to publish the room server (on the first start without one). Once offered, it is only
    /// done again from Configuración → Jugar online.
    /// </summary>
    public bool RelaySetupOffered { get; init; }

    /// <summary>The name this player gave the last time they joined someone else's table.</summary>
    public string PlayerName { get; init; } = "";

    /// <summary>The last invite this player used, so coming back to the same table is one click.</summary>
    public string LastInvite { get; init; } = "";
}

/// <summary>Encrypts secrets at rest. On Windows the app uses DPAPI, which ties them to the user's account.</summary>
public interface ISecretProtector
{
    string Protect(string plainText);

    string Unprotect(string protectedText);
}

public interface ISettingsStore
{
    AppSettings Load();

    void Save(AppSettings settings);
}

public sealed class JsonSettingsStore : ISettingsStore
{
    private readonly string _path;

    public JsonSettingsStore(string path)
    {
        _path = path;
    }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "settings.json");

    public AppSettings Load()
    {
        if (!File.Exists(_path))
            return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonCampaignStore.JsonOptions) ?? new AppSettings();
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, JsonCampaignStore.JsonOptions));
    }
}

/// <summary>Reads and writes the API key through the protector, with the ANTHROPIC_API_KEY variable as a fallback.</summary>
public sealed class ApiKeyProvider
{
    private readonly ISettingsStore _store;
    private readonly ISecretProtector _protector;
    private readonly Func<string?> _environment;

    public ApiKeyProvider(ISettingsStore store, ISecretProtector protector, Func<string?>? environment = null)
    {
        _store = store;
        _protector = protector;
        _environment = environment ?? (() => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"));
    }

    public string? GetApiKey()
    {
        var saved = _store.Load().ProtectedApiKey;
        if (!string.IsNullOrEmpty(saved))
        {
            try
            {
                return _protector.Unprotect(saved);
            }
            catch (Exception)
            {
                // A key encrypted for another Windows user cannot be read; fall through.
            }
        }
        var env = _environment();
        return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
    }

    public void SetApiKey(string? apiKey)
    {
        var settings = _store.Load();
        _store.Save(settings with
        {
            ProtectedApiKey = string.IsNullOrWhiteSpace(apiKey) ? null : _protector.Protect(apiKey.Trim()),
        });
    }
}
