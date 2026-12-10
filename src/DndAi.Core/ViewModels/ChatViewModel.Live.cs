using CommunityToolkit.Mvvm.ComponentModel;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The DM's reply as it is being written: the chat shows it under the transcript, up to its last finished sentence, and the
/// narrator starts reading its first paragraph while the rest is still coming. The finished reply then takes its place as an
/// entry like any other (with its board, sheets and pictures), so nothing here is ever stored.
/// </summary>
public sealed partial class ChatViewModel
{
    private int _liveVersion;

    /// <summary>The reply of this turn was on screen while it was written, so its entry takes its place without a fade.</summary>
    private bool _liveShown;

    /// <summary>The reply being written, up to its last finished sentence; null while nothing is coming in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLiveText))]
    private string? _liveText;

    public bool HasLiveText => LiveText is { Length: > 0 };

    /// <summary>The live text stands for this object in the narrator's marks until the reply becomes an entry.</summary>
    public object LiveEntry => NarratorViewModel.LiveEntry;

    /// <summary>
    /// A turn starts: with live text on (the default) the reply will come in as it is written, so the voice gets ready for its
    /// first paragraph. Returns what the DM reports to, or null to wait for the whole reply as before.
    /// </summary>
    private IProgress<string>? BeginLive()
    {
        _liveVersion++;
        LiveText = null;
        _liveShown = false;
        if (!_settings().LiveNarration)
            return null;
        Narrator.BeginLive();
        return new LiveFeed(this, _liveVersion);
    }

    /// <summary>
    /// What the DM wrote so far (the whole text each time). <paramref name="restarted"/>: it started over since the last time,
    /// as it does when it looks a rule up after a few words.
    /// </summary>
    private void ShowLive(int version, string raw, bool restarted)
    {
        // A report that arrives after the turn ended (or after the next one began) is late: the entry is already there.
        if (version != _liveVersion)
            return;
        if (restarted)
            Narrator.RestartLive();
        if (raw.Length == 0)
        {
            LiveText = null;
            return;
        }
        var visible = LiveNarration.Visible(raw);
        LiveText = visible.Length > 0 ? visible : null;
        _liveShown |= LiveText is not null;
        if (LiveText is not null && Status == Thinking)
            Status = Telling;
        Narrator.LiveParagraphs(LiveNarration.FinishedParagraphs(raw));
    }

    /// <summary>The turn ended, well or not: the live text goes away and late reports are ignored.</summary>
    private void EndLive()
    {
        _liveVersion++;
        LiveText = null;
    }

    private const string Thinking = "El DM está pensando...";

    private const string Telling = "El DM está contando...";

    /// <summary>Starts the campaign, shown as it is written when <paramref name="live"/> is set.</summary>
    private Task<DmTurnResult> Start(IDungeonMaster dm, IProgress<string>? live) =>
        live is null ? dm.StartCampaignAsync(Campaign) : dm.StartCampaignLiveAsync(Campaign, live);

    /// <summary>Sends the player's message, with the reply shown as it is written when <paramref name="live"/> is set.</summary>
    private Task<DmTurnResult> Send(IDungeonMaster dm, string text, IProgress<string>? live)
    {
        var note = SheetsNote();
        return live is null
            ? dm.SendPlayerMessageAsync(Campaign, text, note)
            : dm.SendPlayerMessageLiveAsync(Campaign, text, note, live);
    }

    /// <summary>
    /// Takes what the DM reports from whatever thread reads its output and shows it on the chat's own thread. Reports that come
    /// faster than the screen takes them are folded into one: only the latest text matters.
    /// </summary>
    private sealed class LiveFeed(ChatViewModel chat, int version) : IProgress<string>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;
        private string _latest = "";
        private int _pending;
        private int _restarts;
        private int _shownRestarts;

        public void Report(string value)
        {
            // An empty text means the DM started over; that must not be folded away with the texts around it.
            if (value.Length == 0)
                Interlocked.Increment(ref _restarts);
            Volatile.Write(ref _latest, value);
            if (_context is null || SynchronizationContext.Current == _context)
            {
                Show();
                return;
            }
            if (Interlocked.Exchange(ref _pending, 1) == 1)
                return;
            _context.Post(_ =>
            {
                Interlocked.Exchange(ref _pending, 0);
                Show();
            }, null);
        }

        private void Show()
        {
            var restarts = Volatile.Read(ref _restarts);
            var restarted = restarts != _shownRestarts;
            _shownRestarts = restarts;
            chat.ShowLive(version, Volatile.Read(ref _latest), restarted);
        }
    }
}
