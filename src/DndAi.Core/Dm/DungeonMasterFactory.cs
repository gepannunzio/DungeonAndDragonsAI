using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Rules;
using DndAi.Core.Settings;

namespace DndAi.Core.Dm;

/// <summary>A DM ready to play, or the reason there is none (in Spanish, for the player).</summary>
public sealed record DmAvailability(IDungeonMaster? DungeonMaster, string? Problem)
{
    public static DmAvailability Ready(IDungeonMaster dm) => new(dm, null);

    public static DmAvailability Unavailable(string problem) => new(null, problem);
}

/// <summary>Builds the DM for a campaign from the current settings, so a new key, path or model takes effect immediately.</summary>
public interface IDungeonMasterFactory
{
    DmAvailability Create(Campaign campaign);
}

/// <summary>A character generator, or the reason there is none (in Spanish, for the player).</summary>
public sealed record GeneratorAvailability(ICharacterGenerator? Generator, string? Problem);

/// <summary>Builds a character generator for the engine chosen in settings (the campaign does not exist yet).</summary>
public interface ICharacterGeneratorFactory
{
    GeneratorAvailability CreateGenerator();
}

public sealed class DungeonMasterFactory : IDungeonMasterFactory, ICharacterGeneratorFactory
{
    private const string NoClaude = "No encontré Claude Code en esta PC. Instalalo e iniciá sesión, o indicá dónde está en Configuración.";

    private readonly ApiKeyProvider _keys;
    private readonly ISettingsStore _settings;
    private readonly ICampaignStore _store;
    private readonly GameContent _content;
    private readonly DmTools _tools;
    private readonly IClaudeCliRunner _cli;
    private readonly RulesFolders _rules;
    private readonly string _claudeWorkRoot;
    private readonly Func<string?, string?> _findClaude;

    public DungeonMasterFactory(
        ApiKeyProvider keys,
        ISettingsStore settings,
        ICampaignStore store,
        GameContent content,
        IClaudeCliRunner cli,
        RulesFolders rules,
        string claudeWorkRoot,
        Func<string?, string?>? findClaude = null)
    {
        _keys = keys;
        _settings = settings;
        _store = store;
        _content = content;
        _tools = new DmTools(new SrdIndex(content.SrdChapters));
        _cli = cli;
        _rules = rules;
        _claudeWorkRoot = claudeWorkRoot;
        _findClaude = findClaude ?? (path => ClaudeCliLocator.Find(path));
    }

    public DmAvailability Create(Campaign campaign)
    {
        var settings = _settings.Load();
        if (campaign.Engine == DmEngine.ClaudeCode)
        {
            var executable = _findClaude(settings.ClaudeExecutablePath);
            if (executable is null)
                return DmAvailability.Unavailable(NoClaude);
            return DmAvailability.Ready(new ClaudeCodeDungeonMaster(_cli, _store, executable, settings.Model, _rules.For(campaign.Settings.Edition), _claudeWorkRoot));
        }

        var key = _keys.GetApiKey();
        if (key is null)
            return DmAvailability.Unavailable("Esta campaña usa la API de Anthropic y falta la API key. Cargala en Configuración.");
        return DmAvailability.Ready(new DungeonMaster(new AnthropicDmModelClient(key, settings.Model), ToolsFor(campaign.Settings.Edition), _store));
    }

    /// <summary>
    /// lookup_srd for the campaign's edition. A 2024 index is built each time so books imported since the last
    /// campaign was opened are found.
    /// </summary>
    internal DmTools ToolsFor(RulesEdition edition) =>
        edition == RulesEdition.Revised2024
            ? new DmTools(new SrdIndex(_content.Srd2024Chapters, new ManualLibrary(_rules.Manuals).Read()))
            : _tools;

    public GeneratorAvailability CreateGenerator()
    {
        var settings = _settings.Load();
        if (settings.Engine == DmEngine.ClaudeCode)
        {
            var executable = _findClaude(settings.ClaudeExecutablePath);
            return executable is null
                ? new GeneratorAvailability(null, NoClaude)
                : new GeneratorAvailability(new ClaudeCodeCharacterGenerator(_cli, executable, settings.Model, Path.Combine(_claudeWorkRoot, "characters")), null);
        }

        var key = _keys.GetApiKey();
        return key is null
            ? new GeneratorAvailability(null, "Falta la API key. Cargala en Configuración.")
            : new GeneratorAvailability(new ApiCharacterGenerator(new AnthropicDmModelClient(key, settings.Model)), null);
    }
}
