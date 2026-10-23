namespace DndAi.Core.Campaigns;

public interface ICampaignStore
{
    Task SaveAsync(Campaign campaign, CancellationToken cancellationToken = default);

    Task<Campaign?> LoadAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CampaignSummary>> ListAsync(CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
