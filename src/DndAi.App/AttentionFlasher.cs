using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DndAi.Core.Audio;
using DndAi.Core.Settings;

namespace DndAi.App;

/// <summary>
/// When something at the table needs the player (<see cref="Attention"/>) while every window of the app is behind others, the
/// app blinks in the taskbar until it comes to the front and chimes once, if the player wants it (<see cref="AppSettings.AttentionAlerts"/>).
/// </summary>
public static class AttentionFlasher
{
    /// <summary>A burst of messages chimes once.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(10);

    private static DateTime _lastChime = DateTime.MinValue;

    public static void Follow(Window window, ISettingsStore settings) =>
        Attention.Requested += _ => window.Dispatcher.BeginInvoke(() => Alert(window, settings));

    private static void Alert(Window window, ISettingsStore settings)
    {
        if (Application.Current.Windows.Cast<Window>().Any(w => w.IsActive) || !Wanted(settings))
            return;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        var info = new FlashInfo
        {
            Size = (uint)Marshal.SizeOf<FlashInfo>(),
            Window = handle,
            Flags = FlashAll | FlashUntilForeground,
        };
        FlashWindowEx(ref info);
        var now = DateTime.UtcNow;
        if (now - _lastChime < Quiet)
            return;
        _lastChime = now;
        Sfx.Play(SoundEffect.Attention);
    }

    private static bool Wanted(ISettingsStore settings)
    {
        try
        {
            return settings.Load().AttentionAlerts;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private const uint FlashAll = 3;
    private const uint FlashUntilForeground = 12;

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);
}
