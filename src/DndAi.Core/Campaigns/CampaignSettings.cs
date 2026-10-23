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

    /// <summary>Language the DM narrates in.</summary>
    public string Language { get; init; } = "Spanish";

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name))
            errors.Add("La campaña necesita un nombre.");
        if (PartySize is < MinPartySize or > MaxPartySize)
            errors.Add($"El grupo debe tener entre {MinPartySize} y {MaxPartySize} personajes.");
        if (StartingLevel is < 1 or > 20)
            errors.Add("El nivel inicial debe estar entre 1 y 20.");
        if (string.IsNullOrWhiteSpace(Language))
            errors.Add("Elegí un idioma para el DM.");
        return errors;
    }
}
