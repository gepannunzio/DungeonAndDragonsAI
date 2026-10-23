using System.Media;
using DndAi.Core.Speech;

namespace DndAi.App;

/// <summary>Plays the DM's voice through Windows. Stopping cancels the sound at once.</summary>
public sealed class WavPlayer : IAudioPlayer
{
    public async Task PlayAsync(string wavPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var player = new SoundPlayer(wavPath);
        player.Load();
        using var stop = cancellationToken.Register(player.Stop);
        // PlaySync blocks until the end or Stop, so it runs off the UI thread.
        await Task.Run(player.PlaySync, CancellationToken.None);
        cancellationToken.ThrowIfCancellationRequested();
    }
}
