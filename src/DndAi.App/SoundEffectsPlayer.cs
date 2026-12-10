using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using DndAi.Core.Audio;
using DndAi.Core.Settings;

namespace DndAi.App;

/// <summary>
/// Plays the app's short sounds (made by <see cref="SoundSynth"/> and kept as WAV files) through Windows' media player, a few at
/// a time, at the volume the player chose, or not at all when they turned them off.
/// </summary>
public sealed class SoundEffectsPlayer : ISoundEffectsPlayer
{
    /// <summary>More sounds at once than this are dropped: a burst of rolls does not become noise.</summary>
    private const int MaxPlaying = 6;

    private readonly SoundEffectsLibrary _library;
    private readonly ISettingsStore _settings;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Stack<MediaPlayer> _free = new();
    private readonly Random _random = new();
    private int _playing;

    public SoundEffectsPlayer(SoundEffectsLibrary library, ISettingsStore settings)
    {
        _library = library;
        _settings = settings;
    }

    public void Play(SoundEffect effect)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(() => Play(effect));
            return;
        }
        AppSettings settings;
        string path;
        try
        {
            settings = _settings.Load();
            if (!settings.SoundEffectsEnabled || settings.SoundEffectsVolume <= 0 || _playing >= MaxPlaying)
                return;
            path = _library.PathOf(effect, _random.Next(SoundSynth.DiceVariants));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // No sound is better than a broken game.
            return;
        }
        var player = _free.Count > 0 ? _free.Pop() : New();
        _playing++;
        player.Volume = Math.Clamp(settings.SoundEffectsVolume, 0, 1);
        player.Open(new Uri(path, UriKind.Absolute));
        player.Play();
    }

    private MediaPlayer New()
    {
        var player = new MediaPlayer();
        player.MediaEnded += (_, _) => Done(player);
        player.MediaFailed += (_, _) => Done(player);
        return player;
    }

    private void Done(MediaPlayer player)
    {
        player.Close();
        _playing = Math.Max(0, _playing - 1);
        _free.Push(player);
    }
}
