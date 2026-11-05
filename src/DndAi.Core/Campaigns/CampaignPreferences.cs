using System.Text;
using System.Text.Json.Serialization;

namespace DndAi.Core.Campaigns;

/// <summary>How much of one of the three pillars of play (combat, exploration, social interaction) the players want.</summary>
public enum PillarWeight
{
    Normal,
    Low,
    High,
}

public enum CampaignStructure
{
    /// <summary>Whatever fits the premise.</summary>
    Any,

    /// <summary>A main path, chapter after chapter.</summary>
    Linear,

    /// <summary>An open world; the players pick where to go.</summary>
    Sandbox,

    /// <summary>Self-contained adventures with a light thread between them.</summary>
    Episodic,

    /// <summary>Factions, politics and schemes.</summary>
    Intrigue,
}

public enum MagicLevel
{
    Normal,
    Low,
    High,
}

public enum CharacterDeath
{
    /// <summary>As the difficulty says.</summary>
    ByDifficulty,
    Never,
    Rare,
    Possible,
    Frequent,
}

public enum ReplyLength
{
    Normal,
    Short,
    Long,
}

/// <summary>
/// What the players want from a new campaign, past its length, tone and difficulty. Everything is optional and the defaults
/// ask for nothing in particular, so campaigns saved before preferences existed read as "no preferences".
/// </summary>
public sealed record CampaignPreferences
{
    public const int MaxText = 1000;

    /// <summary>The world: empty lets the DM make one; "Reinos Olvidados", "Eberron" or the players' own.</summary>
    public string Setting { get; init; } = "";

    public PillarWeight Combat { get; init; } = PillarWeight.Normal;

    public PillarWeight Exploration { get; init; } = PillarWeight.Normal;

    public PillarWeight Social { get; init; } = PillarWeight.Normal;

    public CampaignStructure Structure { get; init; } = CampaignStructure.Any;

    public MagicLevel Magic { get; init; } = MagicLevel.Normal;

    public CharacterDeath Death { get; init; } = CharacterDeath.ByDifficulty;

    public ReplyLength Replies { get; init; } = ReplyLength.Normal;

    /// <summary>Themes and elements the players want to see.</summary>
    public string Wanted { get; init; } = "";

    /// <summary>Lines: what never appears in the game.</summary>
    public string Lines { get; init; } = "";

    /// <summary>Veils: what may happen but off screen.</summary>
    public string Veils { get; init; } = "";

    /// <summary>Books, films or games whose feel the players like.</summary>
    public string Inspirations { get; init; } = "";

    /// <summary>What the DM should know about the characters or the players (a fear, a goal, a bond to use as a hook).</summary>
    public string AboutPlayers { get; init; } = "";

    [JsonIgnore]
    public bool IsEmpty => this == new CampaignPreferences();

    /// <summary>The free texts, to check them with the input guard.</summary>
    [JsonIgnore]
    public IEnumerable<string> Texts => [Setting, Wanted, Lines, Veils, Inspirations, AboutPlayers];

    /// <summary>The preferences for the DM's prompt (English), or empty when there are none.</summary>
    public string DescribeForDm()
    {
        if (IsEmpty)
            return "";
        var sb = new StringBuilder();
        sb.AppendLine("## The players' preferences");
        sb.AppendLine();
        void Line(string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                sb.AppendLine($"- {label}: {value.Trim()}");
        }
        Line("Setting", Setting);
        if (Combat != PillarWeight.Normal || Exploration != PillarWeight.Normal || Social != PillarWeight.Normal)
            sb.AppendLine($"- Pillars of play: combat {Weight(Combat)}, exploration {Weight(Exploration)}, social interaction {Weight(Social)}");
        if (Structure != CampaignStructure.Any)
            sb.AppendLine($"- Structure: {Structure switch
            {
                CampaignStructure.Linear => "linear, a main path chapter after chapter",
                CampaignStructure.Sandbox => "sandbox, an open world where the players choose where to go",
                CampaignStructure.Episodic => "episodic, self-contained adventures with a light thread between them",
                CampaignStructure.Intrigue => "intrigue, factions, politics and schemes",
                _ => "",
            }}");
        if (Magic != MagicLevel.Normal)
            sb.AppendLine($"- Magic: {(Magic == MagicLevel.Low ? "low magic; magic items and spellcasters are rare and feared" : "high magic; magic is common and wondrous")}");
        if (Death != CharacterDeath.ByDifficulty)
            sb.AppendLine($"- Character death: {Death switch
            {
                CharacterDeath.Never => "never; a defeated character is captured, maimed or left for dead, not killed",
                CharacterDeath.Rare => "rare, only for reckless choices",
                CharacterDeath.Possible => "possible, the dice decide",
                CharacterDeath.Frequent => "frequent; the world is lethal",
                _ => "",
            }}");
        if (Replies != ReplyLength.Normal)
            sb.AppendLine($"- Replies: {(Replies == ReplyLength.Short ? "short, one or two paragraphs" : "long and descriptive")}");
        Line("Wanted themes and elements", Wanted);
        Line("Lines (never in the game)", Lines);
        Line("Veils (only off screen)", Veils);
        Line("Inspirations", Inspirations);
        Line("About the players and their characters", AboutPlayers);
        return sb.ToString().TrimEnd();
    }

    /// <summary>The preferences as the notebook shows them (Spanish).</summary>
    public string DescribeForNotebook(CampaignSettings settings)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {settings.Name}");
        sb.AppendLine();
        sb.AppendLine($"- Premisa: {(string.IsNullOrWhiteSpace(settings.Premise) ? "la inventa el DM" : settings.Premise.Trim())}");
        sb.AppendLine($"- Duración: {settings.Length switch { CampaignLength.OneShot => "one-shot", CampaignLength.Short => "corta", CampaignLength.Medium => "media", _ => "larga" }}");
        sb.AppendLine($"- Tono: {settings.Tone switch { CampaignTone.Dark => "oscuro", CampaignTone.Heroic => "heroico", _ => "liviano" }}");
        sb.AppendLine($"- Dificultad: {settings.Difficulty switch { CampaignDifficulty.Easy => "fácil", CampaignDifficulty.Normal => "normal", CampaignDifficulty.Hard => "difícil", _ => "mortal" }}");
        sb.AppendLine($"- Nivel inicial: {settings.StartingLevel}");
        sb.AppendLine($"- Reglas: {(settings.Edition == RulesEdition.Revised2024 ? "5.5e (2024)" : "5e (2014)")}");
        void Line(string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                sb.AppendLine($"- {label}: {value.Trim()}");
        }
        Line("Ambientación", Setting);
        sb.AppendLine($"- Pilares: combate {Peso(Combat)}, exploración {Peso(Exploration)}, interacción social {Peso(Social)}");
        sb.AppendLine($"- Estructura: {Structure switch { CampaignStructure.Linear => "lineal", CampaignStructure.Sandbox => "mundo abierto", CampaignStructure.Episodic => "episodios", CampaignStructure.Intrigue => "intriga de facciones", _ => "la que pida la historia" }}");
        sb.AppendLine($"- Magia: {Magic switch { MagicLevel.Low => "baja", MagicLevel.High => "alta", _ => "normal" }}");
        sb.AppendLine($"- Muerte de personajes: {Death switch { CharacterDeath.Never => "nunca", CharacterDeath.Rare => "rara", CharacterDeath.Possible => "posible", CharacterDeath.Frequent => "frecuente", _ => "según la dificultad" }}");
        sb.AppendLine($"- Respuestas: {Replies switch { ReplyLength.Short => "breves", ReplyLength.Long => "descriptivas", _ => "normales" }}");
        Line("Temas que sí", Wanted);
        Line("Líneas (nunca)", Lines);
        Line("Velos (fuera de escena)", Veils);
        Line("Inspiraciones", Inspirations);
        Line("Sobre los jugadores", AboutPlayers);
        return sb.ToString().TrimEnd();
    }

    private static string Weight(PillarWeight w) => w switch { PillarWeight.Low => "little", PillarWeight.High => "a lot", _ => "normal" };

    private static string Peso(PillarWeight w) => w switch { PillarWeight.Low => "poco", PillarWeight.High => "mucho", _ => "normal" };
}
