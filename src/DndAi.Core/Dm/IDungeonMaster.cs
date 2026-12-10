using DndAi.Core.Campaigns;

namespace DndAi.Core.Dm;

/// <summary>Runs player turns for one campaign, whichever engine is behind it.</summary>
public interface IDungeonMaster
{
    /// <summary>Asks the DM for the opening scene of a campaign that has no messages yet.</summary>
    Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default);

    /// <param name="appNote">What the app tells the DM along with the message (the party's sheets as they stand). Not shown in the chat.</param>
    Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="StartCampaignAsync(Campaign, CancellationToken)"/>, and shows the reply while it is being written:
    /// <paramref name="live"/> gets the text so far, whole each time (an empty text starts over). An engine that cannot do
    /// that answers at the end, as usual.
    /// </summary>
    Task<DmTurnResult> StartCampaignLiveAsync(Campaign campaign, IProgress<string> live, CancellationToken cancellationToken = default) =>
        StartCampaignAsync(campaign, cancellationToken);

    /// <summary>Like <see cref="SendPlayerMessageAsync"/>, showing the reply while it is being written (see <see cref="StartCampaignLiveAsync"/>).</summary>
    Task<DmTurnResult> SendPlayerMessageLiveAsync(Campaign campaign, string text, string? appNote, IProgress<string> live,
        CancellationToken cancellationToken = default) =>
        SendPlayerMessageAsync(campaign, text, appNote, cancellationToken);
}
