using System.Windows.Media;
using System.Windows.Threading;
using DndAi.Core.Ambience;

namespace DndAi.App;

/// <summary>
/// Plays the scene's music through Windows' media player (mp3 and wav), starting over at the end when it loops. A new piece
/// fades in while the old one fades out, and the music plays softer while the DM's voice speaks.
/// </summary>
public sealed class MusicPlayer : IMusicPlayer
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);
    private const double FadeSeconds = 2.5;
    private const double StopSeconds = 0.8;
    private const double DuckSeconds = 0.5;

    /// <summary>How loud the music plays under the voice, against its volume.</summary>
    private const double DuckedLevel = 0.35;

    private sealed class Piece
    {
        public MediaPlayer Player { get; } = new();

        /// <summary>From 0 (silent) to 1 (the music's volume), moving towards <see cref="Target"/>.</summary>
        public double Level { get; set; }

        public double Target { get; set; } = 1;

        public double Seconds { get; set; } = FadeSeconds;

        public bool Loop { get; set; }
    }

    private readonly List<Piece> _pieces = [];
    private readonly DispatcherTimer _timer;
    private double _volume = 0.3;
    private double _duck = 1;
    private double _duckTarget = 1;

    public MusicPlayer()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Tick };
        _timer.Tick += (_, _) => Step();
    }

    public void Play(string path, bool loop, double volume)
    {
        _volume = volume;
        foreach (var old in _pieces)
        {
            old.Target = 0;
            old.Seconds = FadeSeconds;
            old.Loop = false;
        }
        var piece = new Piece { Loop = loop };
        piece.Player.MediaEnded += (_, _) =>
        {
            if (!piece.Loop)
                return;
            piece.Player.Position = TimeSpan.Zero;
            piece.Player.Play();
        };
        // A track Windows cannot play just stays silent; the game goes on.
        piece.Player.MediaFailed += (_, _) => Remove(piece);
        piece.Player.Volume = 0;
        piece.Player.Open(new Uri(path, UriKind.Absolute));
        piece.Player.Play();
        _pieces.Add(piece);
        _timer.Start();
    }

    public void SetVolume(double volume)
    {
        _volume = volume;
        Apply();
    }

    public void SetDucked(bool ducked)
    {
        _duckTarget = ducked ? DuckedLevel : 1;
        _timer.Start();
    }

    public void Stop()
    {
        foreach (var piece in _pieces)
        {
            piece.Target = 0;
            piece.Seconds = StopSeconds;
            piece.Loop = false;
        }
        _timer.Start();
    }

    private void Step()
    {
        var seconds = Tick.TotalSeconds;
        _duck = Approach(_duck, _duckTarget, seconds / DuckSeconds * (1 - DuckedLevel));
        foreach (var piece in _pieces.ToList())
        {
            piece.Level = Approach(piece.Level, piece.Target, seconds / piece.Seconds);
            if (piece.Level <= 0 && piece.Target <= 0)
                Remove(piece);
        }
        Apply();
        if (_pieces.All(p => p.Level == p.Target) && _duck == _duckTarget)
            _timer.Stop();
    }

    private void Apply()
    {
        foreach (var piece in _pieces)
            piece.Player.Volume = Math.Clamp(piece.Level * _volume * _duck, 0, 1);
    }

    private static double Approach(double value, double target, double step) =>
        value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);

    private void Remove(Piece piece)
    {
        piece.Loop = false;
        piece.Player.Stop();
        piece.Player.Close();
        _pieces.Remove(piece);
    }
}
