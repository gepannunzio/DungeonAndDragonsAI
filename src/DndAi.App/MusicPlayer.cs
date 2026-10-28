using System.Windows.Media;
using DndAi.Core.Ambience;

namespace DndAi.App;

/// <summary>Plays the scene's music through Windows' media player (mp3 and wav), starting over at the end when it loops.</summary>
public sealed class MusicPlayer : IMusicPlayer
{
    private readonly MediaPlayer _player = new();
    private bool _loop;

    public MusicPlayer()
    {
        _player.MediaEnded += (_, _) =>
        {
            if (!_loop)
                return;
            _player.Position = TimeSpan.Zero;
            _player.Play();
        };
        // A track Windows cannot play just stays silent; the game goes on.
        _player.MediaFailed += (_, _) => _player.Close();
    }

    public void Play(string path, bool loop, double volume)
    {
        _loop = loop;
        _player.Open(new Uri(path, UriKind.Absolute));
        _player.Volume = volume;
        _player.Play();
    }

    public void SetVolume(double volume) => _player.Volume = volume;

    public void Stop()
    {
        _loop = false;
        _player.Stop();
        _player.Close();
    }
}
