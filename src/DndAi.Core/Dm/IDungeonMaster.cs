using DndAi.Core.Campaigns;

namespace DndAi.Core.Dm;

/// <summary>Runs player turns for one campaign, whichever engine is behind it.</summary>
public interface IDungeonMaster
{
    /// <summary>Asks the DM for the opening scene of a campaign that has no messages yet.</summary>
    Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default);

    /// <param name="appNote">What the app tells the DM along with the message (the party's sheets as they stand). Not shown in the chat.</param>
    Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, string? appNote = null, CancellationToken cancellationToken = default);
}
