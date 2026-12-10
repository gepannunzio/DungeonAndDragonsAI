using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Ambience;
using DndAi.Core.Settings;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The scene's music in the chat bar: plays a track for the mood the DM set, on and on, and offers a YouTube search for the
/// mood to players who prefer their own music. The player can mute it, skip to another track and change the volume.
/// </summary>
public sealed partial class AmbienceViewModel : ObservableObject
{
    private readonly IAmbienceSource? _source;
    private readonly IMusicPlayer? _player;
    private readonly ISettingsStore? _settings;
    private readonly Random _random;
    private int _version;
    private bool _volumeChanged;

    /// <param name="source">Downloads the tracks; none (with no <paramref name="player"/>) only shows the mood and the link.</param>
    public AmbienceViewModel(IAmbienceSource? source, IMusicPlayer? player, ISettingsStore? settings, Random? random = null)
    {
        _source = source;
        _player = player;
        _settings = settings;
        _random = random ?? Random.Shared;
        _volume = Math.Clamp(Settings.AmbienceVolume, 0, 1);
        _progress = new Progress<string>(message => Status = message);
    }

    // Made on the UI thread, so download messages come back on it.
    private readonly Progress<string> _progress;

    private AppSettings Settings => _settings?.Load() ?? new AppSettings();

    public bool CanPlay => _source is not null && _player is not null;

    /// <summary>The mood the DM set last. Null until it sets one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMood), nameof(MoodText), nameof(YouTubeUrl))]
    [NotifyCanExecuteChangedFor(nameof(NextTrackCommand))]
    private AmbienceMood? _mood;

    /// <summary>The track playing, or the one that would play when the music is off.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TrackText))]
    private AmbienceTrack? _track;

    /// <summary>A download in progress or a problem with the music. Empty while all is well.</summary>
    [ObservableProperty]
    private string? _status;

    /// <summary>Silenced from the chat bar for this session; the settings turn it off for good.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuteText))]
    private bool _isMuted;

    [ObservableProperty]
    private double _volume;

    public bool HasMood => Mood is not null && Mood.Id != AmbienceLibrary.Silence;

    public string? MoodText => HasMood ? "🎵 " + Mood!.Name : null;

    public string? TrackText => Track is null ? null : $"{Track.Title} · {Track.Author}";

    public string? YouTubeUrl => HasMood ? AmbienceLibrary.YouTubeUrl(Mood!) : null;

    public string MuteText => IsMuted ? "Activar música" : "Silenciar música";

    private bool Playing => CanPlay && !IsMuted && Settings.AmbienceEnabled;

    /// <summary>Sets the scene's mood. The same mood again keeps the track playing; silence stops the music.</summary>
    public Task SetMoodAsync(AmbienceMood? mood)
    {
        if (mood is null || mood.Id == Mood?.Id)
            return Task.CompletedTask;
        Mood = mood;
        return PlayAsync(Pick(mood, avoid: null));
    }

    private bool CanSkip() => HasMood && AmbienceLibrary.ForMood(Mood!.Id).Count > 1;

    [RelayCommand(CanExecute = nameof(CanSkip))]
    private Task NextTrackAsync() => PlayAsync(Pick(Mood!, avoid: Track));

    [RelayCommand]
    private Task ToggleMuteAsync()
    {
        IsMuted = !IsMuted;
        return PlayAsync(Track);
    }

    partial void OnVolumeChanged(double value)
    {
        _volumeChanged = true;
        _player?.SetVolume(Math.Clamp(value, 0, 1));
    }

    /// <summary>Whether the music is playing softer while the DM speaks.</summary>
    public bool IsDucked { get; private set; }

    /// <summary>Plays softer while the DM speaks, if the player wants it (on by default).</summary>
    public void SetDucked(bool ducked)
    {
        ducked &= Settings.DuckMusicForVoice;
        if (ducked == IsDucked)
            return;
        IsDucked = ducked;
        _player?.SetDucked(ducked);
    }

    /// <summary>Follows the narrator: softer while it speaks.</summary>
    public void Follow(NarratorViewModel narrator) =>
        narrator.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NarratorViewModel.IsSpeaking))
                SetDucked(narrator.IsSpeaking);
        };

    /// <summary>Leaving the table: the music stops and the volume is kept for next time.</summary>
    public void Stop()
    {
        _version++;
        _player?.Stop();
        if (_volumeChanged && _settings is not null)
        {
            _settings.Save(_settings.Load() with { AmbienceVolume = Math.Clamp(Volume, 0, 1) });
            _volumeChanged = false;
        }
    }

    private AmbienceTrack? Pick(AmbienceMood mood, AmbienceTrack? avoid)
    {
        var tracks = AmbienceLibrary.ForMood(mood.Id).Where(t => t != avoid).ToList();
        return tracks.Count == 0 ? null : tracks[_random.Next(tracks.Count)];
    }

    private async Task PlayAsync(AmbienceTrack? track)
    {
        var version = ++_version;
        Track = track;
        _player?.Stop();
        if (track is null || !Playing)
        {
            Status = null;
            return;
        }
        try
        {
            var path = await _source!.EnsureAsync(track, _progress);
            // The DM may have moved on while the track was downloading.
            if (version != _version)
                return;
            _player!.Play(path, track.Loop, Math.Clamp(Volume, 0, 1));
            Status = null;
        }
        catch (AmbienceException ex)
        {
            if (version == _version)
                Status = ex.Message;
        }
        catch (IOException)
        {
            if (version == _version)
                Status = "No pude guardar la música en esta PC.";
        }
    }
}
