using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>One page of the notebook view: a notebook section, or one of the DM's skills (read only).</summary>
public sealed partial class NotebookPageViewModel : ObservableObject
{
    public NotebookPageViewModel(string title, string text, NotebookSection? section, bool isEditable, string? note = null)
    {
        Title = title;
        _text = text;
        Section = section;
        IsEditable = isEditable;
        Note = note;
    }

    public string Title { get; }

    /// <summary>The notebook section it shows; null for a skill.</summary>
    public NotebookSection? Section { get; }

    public bool IsSkill => Section is null;

    public bool IsSpoiler => Section is { } s && NotebookSections.IsSpoiler(s);

    public bool IsEditable { get; }

    public bool IsReadOnly => !IsEditable;

    /// <summary>A heading shown above this page in the list ("SKILLS DEL DM" above the first skill).</summary>
    public string? Header { get; init; }

    /// <summary>Where a skill comes from ("Desde la creación de la campaña", "En cada turno").</summary>
    public string? Note { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private string _text;

    public bool IsEmpty => Text.Trim().Length == 0;

    /// <summary>Typed since the last save.</summary>
    public bool IsDirty { get; set; }

    partial void OnTextChanged(string value)
    {
        if (IsEditable)
            IsDirty = true;
    }
}

/// <summary>
/// The campaign's notebook (its context folder: state, plan, world, NPCs, sessions, preferences) and the DM's skills, shown
/// over the chat or the DM's table. In a Claude campaign only the DM writes it (notebook blocks) and the plan, the world and
/// the NPCs hide behind a spoiler cover; a person who DMs edits every section here.
/// </summary>
public sealed partial class NotebookViewModel : ObservableObject
{
    private readonly NotebookStore? _store;
    private readonly Guid _campaignId;

    public NotebookViewModel(NotebookStore? store, Campaign campaign)
    {
        _store = store;
        _campaignId = campaign.Id;
        IsEditable = campaign.IsHumanDm;
        foreach (var section in NotebookSections.All)
            Pages.Add(new NotebookPageViewModel(NotebookSections.Title(section), "", section, IsEditable) { Header = section == NotebookSection.State ? "CUADERNO" : null });
        foreach (var skill in DmSkills.WithHeader(DmSkills.For(campaign)))
            Skills.Add(skill);
        foreach (var page in Pages.Concat(Skills))
            AllPages.Add(page);
        Refresh();
        _selectedPage = Pages[0];
    }

    /// <summary>The DM is a person, who writes the notebook here.</summary>
    public bool IsEditable { get; }

    public bool HasStore => _store is not null;

    /// <summary>The folder on this PC, to open it in the file explorer.</summary>
    public string? Folder => _store?.Folder(_campaignId);

    public ObservableCollection<NotebookPageViewModel> Pages { get; } = [];

    /// <summary>What the DM was told for this campaign: the guides frozen at creation and the rules added on every turn.</summary>
    public ObservableCollection<NotebookPageViewModel> Skills { get; } = [];

    /// <summary>The notebook's sections, then the skills, for the one list in the view.</summary>
    public ObservableCollection<NotebookPageViewModel> AllPages { get; } = [];

    /// <summary>The DM is Claude: the player reads, the DM writes.</summary>
    public string Hint => IsEditable
        ? "Es tu cuaderno de DM: escribí acá el plan, el mundo y los PNJs. Claude lo lee cuando le pedís ayuda. Se guarda al cambiar de página."
        : "Lo escribe el DM a medida que juegan. El plan, el mundo y los PNJs tienen spoilers.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCovered))]
    private NotebookPageViewModel? _selectedPage;

    /// <summary>The player of a Claude campaign chose to read the plan and the secrets.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCovered))]
    private bool _showSpoilers;

    /// <summary>The selected page is a spoiler the player has not uncovered.</summary>
    public bool IsCovered => SelectedPage is { IsSpoiler: true, IsEmpty: false } && !ShowSpoilers && !IsEditable;

    [ObservableProperty]
    private string _status = "";

    partial void OnSelectedPageChanging(NotebookPageViewModel? value) => Save();

    partial void OnSelectedPageChanged(NotebookPageViewModel? value) => OnPropertyChanged(nameof(ShowEmpty));

    /// <summary>A page the DM has not written yet.</summary>
    public bool ShowEmpty => SelectedPage is { IsEmpty: true } && !IsEditable;

    /// <summary>Reads the files again (after the DM wrote a notebook block). Pages being edited keep what was typed.</summary>
    public void Refresh()
    {
        if (_store is null)
            return;
        foreach (var page in Pages)
        {
            if (page.Section is { } section && !page.IsDirty)
            {
                page.Text = _store.Read(_campaignId, section);
                page.IsDirty = false;
            }
        }
        OnPropertyChanged(nameof(IsCovered));
        OnPropertyChanged(nameof(ShowEmpty));
    }

    [RelayCommand]
    private void Uncover() => ShowSpoilers = true;

    /// <summary>A page the DM changed was saved: the remote DM's app sends it on to the host's PC.</summary>
    public event Action<NotebookSection, string>? Saved;

    /// <summary>
    /// Adds an entry at the end of the session log and saves it (a remote DM's app sends it on to the host's PC). False when
    /// there is no notebook to write here.
    /// </summary>
    public bool AppendSession(string entry)
    {
        if (_store is null || !IsEditable || Pages.FirstOrDefault(p => p.Section == NotebookSection.Sessions) is not { } page)
            return false;
        var log = page.Text.Trim();
        page.Text = log.Length == 0 ? entry.Trim() : log + "\n\n" + entry.Trim();
        page.IsDirty = true;
        Save();
        return !page.IsDirty;
    }

    /// <summary>Saves the pages the DM changed.</summary>
    [RelayCommand]
    public void Save()
    {
        if (_store is null || !IsEditable)
            return;
        try
        {
            var saved = new List<NotebookPageViewModel>();
            foreach (var page in Pages.Where(p => p.IsDirty && p.Section is not null))
            {
                _store.Write(_campaignId, page.Section!.Value, page.Text);
                page.IsDirty = false;
                saved.Add(page);
            }
            if (saved.Count > 0)
                Status = "Guardado.";
            foreach (var page in saved)
                Saved?.Invoke(page.Section!.Value, page.Text);
        }
        catch (IOException e)
        {
            Status = $"No pude guardar el cuaderno: {e.Message}";
        }
        catch (UnauthorizedAccessException)
        {
            Status = "No tengo permiso para guardar el cuaderno.";
        }
    }
}

/// <summary>The DM's skills for a campaign, as the notebook view lists them.</summary>
public static partial class DmSkills
{
    public const string AtCreation = "Desde la creación de la campaña (quedó fija en ella)";
    public const string EveryTurn = "En cada turno, para todas las campañas";

    private static readonly IReadOnlyDictionary<string, string> GuideNames = new Dictionary<string, string>
    {
        ["campaign-generation.md"] = "Creación de campañas",
        ["character-sheets.md"] = "Hojas de personaje",
        ["combat-rules.md"] = "Combate",
        ["items-and-loot.md"] = "Objetos y botín",
        ["npc-generation.md"] = "PNJs",
        ["spellcasting.md"] = "Conjuros",
    };

    [GeneratedRegex(@"<guide name=""(?<name>[^""]+)"">\n(?<text>.*?)\n</guide>", RegexOptions.Singleline)]
    private static partial Regex Guide();

    public static IReadOnlyList<NotebookPageViewModel> For(Campaign campaign)
    {
        var pages = new List<NotebookPageViewModel>();
        var prompt = campaign.SystemPrompt.Replace("\r\n", "\n");
        if (prompt.Length > 0)
        {
            // The persona is everything before the rules reference.
            var rules = prompt.IndexOf("\n## Rules reference", StringComparison.Ordinal);
            if (rules > 0)
                pages.Add(Skill("Persona del DM", prompt[..rules], AtCreation));
            foreach (Match match in Guide().Matches(prompt))
            {
                var name = match.Groups["name"].Value;
                pages.Add(Skill(GuideNames.TryGetValue(name, out var spanish) ? spanish : name, match.Groups["text"].Value, AtCreation));
            }
            var campaignPart = prompt.IndexOf("\n# This campaign\n", StringComparison.Ordinal);
            if (campaignPart >= 0)
            {
                var end = prompt.IndexOf("\n# ", campaignPart + 3, StringComparison.Ordinal);
                pages.Add(Skill("Esta campaña", end < 0 ? prompt[campaignPart..] : prompt[campaignPart..end], AtCreation));
            }
            pages.Add(Skill("Idioma y estilo", DmGuardrails.StyleRules, EveryTurn));
            pages.Add(Skill("Hojas en juego", DmGuardrails.SheetRules, EveryTurn));
            pages.Add(Skill("Imágenes", DmGuardrails.ImageRules, EveryTurn));
            pages.Add(Skill("Música", DmGuardrails.AmbienceRules, EveryTurn));
            pages.Add(Skill("Notas escritas", DmGuardrails.HandoutRules, EveryTurn));
            pages.Add(Skill("Diario, voces y sugerencias", DmGuardrails.StoryRules, EveryTurn));
            pages.Add(Skill("Cuaderno", DmGuardrails.NotebookRules, EveryTurn));
        }
        pages.Add(Skill("Cómo dirigir la campaña", DmGuardrails.Craft, EveryTurn));
        if (prompt.Length > 0)
            pages.Add(Skill("Referencias de reglas", DmGuardrails.RulesRules, EveryTurn));
        if (prompt.Length > 0)
            pages.Add(Skill("Límites del DM", DmGuardrails.Text, EveryTurn));
        else
            pages.Add(Skill("Asistente de la mesa", AssistantPrompt.Describe(), "En cada consulta al asistente"));
        return pages;
    }

    private static NotebookPageViewModel Skill(string title, string text, string note) => new(title, text.Trim(), null, false, note);

    /// <summary>The skills, with the list's heading on the first one.</summary>
    internal static IReadOnlyList<NotebookPageViewModel> WithHeader(IReadOnlyList<NotebookPageViewModel> skills) =>
        skills.Select((s, i) => i == 0 ? new NotebookPageViewModel(s.Title, s.Text, null, false, s.Note) { Header = "SKILLS DEL DM" } : s).ToList();
}
