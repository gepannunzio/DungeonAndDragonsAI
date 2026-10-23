using DndAi.Core.Campaigns;

namespace DndAi.Core.Dm;

/// <summary>Runs player turns for one campaign, whichever engine is behind it.</summary>
public interface IDungeonMaster
{
    /// <summary>Asks the DM for the opening scene of a campaign that has no messages yet.</summary>
    Task<DmTurnResult> StartCampaignAsync(Campaign campaign, CancellationToken cancellationToken = default);

    Task<DmTurnResult> SendPlayerMessageAsync(Campaign campaign, string text, CancellationToken cancellationToken = default);
}
