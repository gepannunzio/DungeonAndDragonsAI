using DndAi.Core.Characters;
using DndAi.Core.Dm;
using DndAi.Core.Rules;
using DndAi.Core.Settings;

namespace DndAi.Core.Campaigns;

/// <summary>Creates a campaign for the engine chosen in settings, with its system prompt rendered once.</summary>
public sealed class CampaignFactory
{
    private readonly GameContent _content;
    private readonly ISettingsStore _settings;
    private readonly string _srdDirectory;

    public CampaignFactory(GameContent content, ISettingsStore settings, string srdDirectory)
    {
        _content = content;
        _settings = settings;
        _srdDirectory = srdDirectory;
    }

    public Campaign Create(CampaignSettings settings, IReadOnlyList<Character>? party = null)
    {
        var engine = _settings.Load().Engine;
        party ??= [];
        return new Campaign
        {
            Settings = settings,
            Engine = engine,
            Party = party.ToList(),
            SystemPrompt = SystemPromptBuilder.Build(settings, _content, engine, _srdDirectory, party),
        };
    }
}
