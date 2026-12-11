using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>A line of a spell card's header: "Tiempo de lanzamiento", "1 acción".</summary>
public sealed record SpellCardLine(string Label, string Value);

/// <summary>A spell's card as the sheet shows it.</summary>
/// <param name="Subtitle">The SRD's English name, when the title is the Spanish one.</param>
/// <param name="Details">"Evocación de 2.º nivel · 1 acción · concentración".</param>
/// <param name="InSpanish">The text is Claude's translation (or the app's own words); false while it is the SRD's English.</param>
public sealed record SpellCard(string Title, string Subtitle, string Details, IReadOnlyList<SpellCardLine> Lines, string Text, bool InSpanish)
{
    public bool HasSubtitle => Subtitle.Length > 0;

    public bool HasLines => Lines.Count > 0;
}

/// <summary>A screen whose sheets open spell cards.</summary>
public interface ISpellCardsHost
{
    SpellCardsViewModel SpellCards { get; }
}

/// <summary>
/// The card a spell on the sheet opens: the SRD's text of the campaign's edition with its header in Spanish at once, and the
/// whole card in Spanish once Claude translated it on this PC (asked the first time the card opens, then kept in
/// <see cref="SpellTranslationStore"/>). A spell the SRD lacks says so: the DM knows how it works.
/// </summary>
public sealed partial class SpellCardsViewModel : ObservableObject
{
    public const string Translating = "Traduciendo con Claude… (una sola vez por conjuro en esta PC)";

    public const string NotInSrd = "Este conjuro no está en el SRD que trae la app: preguntale a tu DM cómo funciona o buscalo en tu libro.";

    /// <summary>The rules the cards follow: the campaign's.</summary>
    public RulesEdition Edition { get; set; } = RulesEdition.Classic2014;

    /// <summary>Claude on this PC; without it the text stays in English.</summary>
    public SpellTranslator? Translator { get; set; }

    private SpellText? _spell;
    private SrdSpells.SpellInfo? _info;
    private int _version;

    /// <summary>A translation that failed (no Claude on this PC, say) is not asked again by itself until the app restarts.</summary>
    private bool _gaveUp;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCard))]
    private SpellCard? _card;

    public bool HasCard => Card is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    public bool HasStatus => Status is not null;

    /// <summary>«Traducir con Claude»: the card is in English and Claude may be asked.</summary>
    [ObservableProperty]
    private bool _canTranslate;

    [RelayCommand]
    private void Open(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;
        _version++;
        _info = SrdSpells.Find(name, Edition);
        _spell = SpellTexts.Find(name, Edition);
        Status = null;
        if (_spell is not { } spell)
        {
            CanTranslate = false;
            Card = new SpellCard(_info?.Spanish ?? name.Trim(), "", _info?.Details ?? "", [], NotInSrd, InSpanish: true);
            return;
        }
        var known = Translator?.Known(spell, Edition);
        Card = Build(spell, _info, known);
        CanTranslate = known is null && Translator is not null;
        if (known is null && Translator is not null && !_gaveUp)
            _ = TranslateAsync();
    }

    /// <summary>Asks Claude for the card in Spanish; it changes when the answer comes, if it still shows that spell.</summary>
    [RelayCommand]
    private async Task TranslateAsync()
    {
        if (Translator is not { } translator || _spell is not { } spell)
            return;
        var version = _version;
        Status = Translating;
        CanTranslate = false;
        try
        {
            var translation = await translator.TranslateAsync(spell, Edition);
            if (version != _version)
                return;
            if (translation is not null)
                Card = Build(spell, _info, translation);
            Status = null;
        }
        catch (Exception ex) when (ex is DmModelException or InvalidOperationException or IOException or TimeoutException)
        {
            if (version != _version)
                return;
            _gaveUp = true;
            Status = $"No pude traducirlo: {ex.Message}";
            CanTranslate = true;
        }
    }

    [RelayCommand]
    private void Close()
    {
        _version++;
        Card = null;
        Status = null;
        CanTranslate = false;
    }

    /// <summary>The card: Claude's Spanish when there is one, else the SRD's English under a Spanish header.</summary>
    public static SpellCard Build(SpellText spell, SrdSpells.SpellInfo? info, SpellTranslation? spanish)
    {
        var title = info?.Spanish ?? spell.Name;
        var lines = new List<SpellCardLine>
        {
            new("Tiempo de lanzamiento", spanish?.CastingTime ?? SpellTexts.Spanish(spell.CastingTime)),
            new("Alcance", spanish?.Range ?? SpellTexts.Spanish(spell.Range)),
            new("Componentes", spanish is { Components.Length: > 0 } ? spanish.Components : SpellTexts.Spanish(spell.Components)),
            new("Duración", spanish?.Duration ?? SpellTexts.Spanish(spell.Duration)),
        }.Where(l => l.Value.Length > 0).ToList();
        return new SpellCard(title, string.Equals(title, spell.Name, StringComparison.OrdinalIgnoreCase) ? "" : spell.Name,
            info?.Details ?? spell.Kind, lines, spanish?.Text ?? spell.Description, spanish is not null);
    }
}
