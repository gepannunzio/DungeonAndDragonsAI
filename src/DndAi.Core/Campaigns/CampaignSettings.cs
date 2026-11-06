namespace DndAi.Core.Campaigns;

public enum CampaignLength
{
    OneShot,
    Short,
    Medium,
    Long,
}

public enum CampaignTone
{
    Dark,
    Heroic,
    Lighthearted,
}

public enum CampaignDifficulty
{
    Easy,
    Normal,
    Hard,
    Deadly,
}

/// <summary>Which D&D rules the campaign plays by. Campaigns saved before the choice existed play by 2014.</summary>
public enum RulesEdition
{
    /// <summary>D&D 5e (2014), SRD 5.1.</summary>
    Classic2014,

    /// <summary>D&D 5.5e (2024), SRD 5.2 plus the player's own imported books.</summary>
    Revised2024,
}

/// <summary>Who runs the game. Campaigns saved before the choice existed have Claude as their DM.</summary>
public enum DmKind
{
    /// <summary>Claude is the DM; the players talk to it.</summary>
    Claude,

    /// <summary>A person (the host) is the DM and Claude only helps them; the players talk to the DM and to each other.</summary>
    Human,
}

/// <summary>What the player chose when creating the campaign. Frozen once the campaign starts.</summary>
public sealed record CampaignSettings
{
    public const int MinPartySize = 1;
    public const int MaxPartySize = 6;

    public required string Name { get; init; }

    /// <summary>Optional idea from the player ("a heist in a haunted city"). Empty lets the DM invent one.</summary>
    public string Premise { get; init; } = "";

    public CampaignLength Length { get; init; } = CampaignLength.Short;

    public int PartySize { get; init; } = 1;

    public CampaignTone Tone { get; init; } = CampaignTone.Dark;

    public CampaignDifficulty Difficulty { get; init; } = CampaignDifficulty.Normal;

    public int StartingLevel { get; init; } = 1;

    public RulesEdition Edition { get; init; } = RulesEdition.Classic2014;

    /// <summary>Who runs the game, fixed at creation.</summary>
    public DmKind Dm { get; init; } = DmKind.Claude;

    /// <summary>What the players asked for past length, tone and difficulty. Empty for campaigns saved before preferences existed.</summary>
    public CampaignPreferences Preferences { get; init; } = new();

    /// <summary>Language the DM narrates in.</summary>
    public string Language { get; init; } = "Spanish";

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name))
            errors.Add("La campaña necesita un nombre.");
        // A person who runs the game may wait for the online room's players to bring every character.
        if (PartySize is > MaxPartySize || PartySize < (Dm == DmKind.Human ? 0 : MinPartySize))
            errors.Add($"El grupo debe tener entre {MinPartySize} y {MaxPartySize} personajes.");
        if (StartingLevel is < 1 or > 20)
            errors.Add("El nivel inicial debe estar entre 1 y 20.");
        if (Preferences.Texts.Any(t => t.Length > CampaignPreferences.MaxText))
            errors.Add($"Cada preferencia puede tener hasta {CampaignPreferences.MaxText} caracteres.");
        if (string.IsNullOrWhiteSpace(Language))
            errors.Add("Elegí un idioma para el DM.");
        return errors;
    }
}
