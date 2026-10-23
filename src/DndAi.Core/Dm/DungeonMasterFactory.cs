using DndAi.Core.Campaigns;
using DndAi.Core.Rules;
using DndAi.Core.Settings;

namespace DndAi.Core.Dm;

/// <summary>Builds a <see cref="DungeonMaster"/> from the current settings, so a new API key or model takes effect immediately.</summary>
public interface IDungeonMasterFactory
{
    /// <summary>Returns null when no API key is configured.</summary>
    DungeonMaster? Create();
}

public sealed class DungeonMasterFactory : IDungeonMasterFactory
{
    private readonly ApiKeyProvider _keys;
    private readonly ISettingsStore _settings;
    private readonly ICampaignStore _store;
    private readonly DmTools _tools;

    public DungeonMasterFactory(ApiKeyProvider keys, ISettingsStore settings, ICampaignStore store, GameContent content)
    {
        _keys = keys;
        _settings = settings;
        _store = store;
        _tools = new DmTools(new SrdIndex(content.SrdChapters));
    }

    public DungeonMaster? Create()
    {
        var key = _keys.GetApiKey();
        if (key is null)
            return null;
        return new DungeonMaster(new AnthropicDmModelClient(key, _settings.Load().Model), _tools, _store);
    }
}
