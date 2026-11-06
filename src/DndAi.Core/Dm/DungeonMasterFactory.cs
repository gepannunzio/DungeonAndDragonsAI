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

public sealed class DungeonMasterFactory : IDungeonMasterFactory, ICharacterGeneratorFactory, ITableAssistantFactory, ICampaignPlannerFactory
{
    private const string NoClaude = "No encontré Claude Code en esta PC. Instalalo e iniciá sesión, o indicá dónde está en Configuración.";

    private readonly ApiKeyProvider _keys;
    private readonly ISettingsStore _settings;
    private readonly ICampaignStore _store;
    private readonly GameContent _content;
    private readonly SrdIndex _srd2014;
    private readonly IClaudeCliRunner _cli;
    private readonly RulesFolders _rules;
    private readonly string _claudeWorkRoot;
    private readonly Func<string?, string?> _findClaude;
    private readonly Notebook.NotebookStore? _notebooks;
    private readonly object _indexLock = new();
    private readonly Dictionary<RulesEdition, (string Books, SrdIndex Index)> _indexes = [];

    public DungeonMasterFactory(
        ApiKeyProvider keys,
        ISettingsStore settings,
        ICampaignStore store,
        GameContent content,
        IClaudeCliRunner cli,
        RulesFolders rules,
        string claudeWorkRoot,
        Func<string?, string?>? findClaude = null,
        Notebook.NotebookStore? notebooks = null)
    {
        _notebooks = notebooks;
        _keys = keys;
        _settings = settings;
        _store = store;
        _content = content;
        _srd2014 = new SrdIndex(content.SrdChapters);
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
            return DmAvailability.Ready(new ClaudeCodeDungeonMaster(_cli, _store, executable, settings.Model, _rules.For(campaign.Settings.Edition), _claudeWorkRoot, Reference));
        }

        var key = _keys.GetApiKey();
        if (key is null)
            return DmAvailability.Unavailable("Esta campaña usa la API de Anthropic y falta la API key. Cargala en Configuración.");
        return DmAvailability.Ready(new DungeonMaster(new AnthropicDmModelClient(key, settings.Model), ToolsFor(campaign), _store, Reference));
    }

    /// <summary>The player's books, as the DM, the assistant and the planner read them.</summary>
    public ManualLibrary Library => new(_rules.Manuals);

    /// <summary>The notebook and the library, told to every campaign's DM at send time.</summary>
    internal DmReference Reference => new(_notebooks, Library);

    /// <summary>
    /// lookup_srd for the campaign: its edition's SRD, the player's books it reads (built each time, so books imported since the
    /// last time are found) and its notebook.
    /// </summary>
    internal DmTools ToolsFor(Campaign campaign) =>
        new(RulesIndex(campaign.Settings.Edition), _notebooks is { } notebooks ? section => notebooks.Lookup(campaign.Id, section) : null);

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

    /// <summary>
    /// The rules for an edition with the player's books it reads. A big library takes a while to index, so the index is kept
    /// until a book is added, removed or classified again (checked from the file list, which is cheap).
    /// </summary>
    private SrdIndex RulesIndex(RulesEdition edition)
    {
        var books = Library.List().Where(m => m.IsFor(edition)).ToList();
        if (books.Count == 0 && edition == RulesEdition.Classic2014)
            return _srd2014;
        var key = string.Join("\n", books.Select(b => $"{b.FileName}|{b.Bytes}|{b.Kind}|{b.Edition}"));
        lock (_indexLock)
        {
            if (_indexes.TryGetValue(edition, out var cached) && cached.Books == key)
                return cached.Index;
        }
        var names = books.Select(b => b.FileName).ToHashSet();
        var index = new SrdIndex(_content.ChaptersFor(edition), Library.Read(edition, m => names.Contains(m.FileName)));
        lock (_indexLock)
            _indexes[edition] = (key, index);
        return index;
    }

    /// <summary>The player's books other than rules, for ideas; null when there are none.</summary>
    private SrdIndex? IdeasIndex(RulesEdition edition)
    {
        var ideas = Library.List().Where(m => m.IsFor(edition) && m.Kind != BookKind.Rules).Select(m => m.FileName).ToHashSet();
        return ideas.Count == 0 ? null : RulesIndex(edition).Where(s => s.FromBook && ideas.Contains(s.Chapter));
    }

    public AssistantAvailability CreateAssistant()
    {
        var settings = _settings.Load();
        if (settings.Engine == DmEngine.ClaudeCode)
        {
            var executable = _findClaude(settings.ClaudeExecutablePath);
            return executable is null
                ? new AssistantAvailability(null, NoClaude)
                : new AssistantAvailability(new ClaudeCodeTableAssistant(_cli, executable, settings.Model, Path.Combine(_claudeWorkRoot, "assistant"), RulesIndex, _rules.Manuals), null);
        }

        var key = _keys.GetApiKey();
        return key is null
            ? new AssistantAvailability(null, "Falta la API key. Cargala en Configuración.")
            : new AssistantAvailability(new ApiTableAssistant(new AnthropicDmModelClient(key, settings.Model), RulesIndex, IdeasIndex), null);
    }

    public PlannerAvailability CreatePlanner()
    {
        var settings = _settings.Load();
        if (settings.Engine == DmEngine.ClaudeCode)
        {
            var executable = _findClaude(settings.ClaudeExecutablePath);
            return executable is null
                ? new PlannerAvailability(null, NoClaude)
                : new PlannerAvailability(new ClaudeCodeCampaignPlanner(_cli, executable, settings.Model, Path.Combine(_claudeWorkRoot, "planner"), Library), null);
        }

        var key = _keys.GetApiKey();
        return key is null
            ? new PlannerAvailability(null, "Falta la API key. Cargala en Configuración.")
            : new PlannerAvailability(new ApiCampaignPlanner(new AnthropicDmModelClient(key, settings.Model), Library), null);
    }
}
