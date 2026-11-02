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
    private readonly RulesFolders _rules;

    public CampaignFactory(GameContent content, ISettingsStore settings, RulesFolders rules)
    {
        _content = content;
        _settings = settings;
        _rules = rules;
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
            // A person runs the game: there is no conversation with a DM to start. Claude only helps them, with prompts of its own.
            SystemPrompt = settings.Dm == DmKind.Human ? "" : SystemPromptBuilder.Build(settings, _content, engine, _rules.For(settings.Edition), party),
        };
    }
}
