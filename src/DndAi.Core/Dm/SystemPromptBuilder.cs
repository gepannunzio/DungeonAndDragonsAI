using System.Text;
using DndAi.Core.Campaigns;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

public static class SystemPromptBuilder
{
    /// <summary>
    /// Renders the full system prompt for a new campaign: the DM persona, the DM guides and this
    /// campaign's settings. The result is stored on the campaign and never rebuilt.
    /// </summary>
    public static string Build(CampaignSettings settings, GameContent content)
    {
        var sb = new StringBuilder();
        sb.AppendLine(content.DmPersona.Trim());
        sb.AppendLine();
        sb.AppendLine("# DM guides");
        foreach (var (name, text) in content.DmInstructions)
        {
            sb.AppendLine();
            sb.AppendLine($"<guide name=\"{name}\">");
            sb.AppendLine(text.Trim());
            sb.AppendLine("</guide>");
        }
        sb.AppendLine();
        sb.AppendLine(DescribeCampaign(settings));
        return sb.ToString();
    }

    internal static string DescribeCampaign(CampaignSettings s)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# This campaign");
        sb.AppendLine();
        sb.AppendLine($"- Name: {s.Name}");
        sb.AppendLine($"- Premise: {(string.IsNullOrWhiteSpace(s.Premise) ? "none given; invent a compelling hook that fits the tone" : s.Premise.Trim())}");
        sb.AppendLine($"- Length: {DescribeLength(s.Length)}");
        sb.AppendLine($"- Party: {s.PartySize} player character{(s.PartySize == 1 ? "" : "s")}, starting at level {s.StartingLevel}");
        sb.AppendLine($"- Tone: {DescribeTone(s.Tone)}");
        sb.AppendLine($"- Difficulty: {DescribeDifficulty(s.Difficulty)}");
        sb.AppendLine();
        sb.AppendLine($"Write every reply to the player in {s.Language}, including NPC dialogue and rules explanations. Game terms may keep their usual English abbreviations (AC, HP, DC).");
        sb.AppendLine("Pace the story to the campaign length: plan an arc with a clear ending, and steer toward it as the campaign advances.");
        return sb.ToString().TrimEnd();
    }

    private static string DescribeLength(CampaignLength length) => length switch
    {
        CampaignLength.OneShot => "one-shot: a single session of about 3 to 4 hours, one self-contained adventure",
        CampaignLength.Short => "short: about 3 to 5 sessions, one main quest with a couple of twists",
        CampaignLength.Medium => "medium: about 6 to 12 sessions, a main arc with side quests and recurring NPCs",
        CampaignLength.Long => "long: an open-ended campaign of many sessions with several arcs",
        _ => length.ToString(),
    };

    private static string DescribeTone(CampaignTone tone) => tone switch
    {
        CampaignTone.Dark => "dark and gritty; dread, moral weight and real danger",
        CampaignTone.Heroic => "heroic high fantasy; bold deeds, wonder and clear stakes",
        CampaignTone.Lighthearted => "lighthearted; humor and whimsy, danger without cruelty",
        _ => tone.ToString(),
    };

    private static string DescribeDifficulty(CampaignDifficulty difficulty) => difficulty switch
    {
        CampaignDifficulty.Easy => "easy; forgiving encounters, death is rare",
        CampaignDifficulty.Normal => "normal; balanced encounters by the 5e guidelines",
        CampaignDifficulty.Hard => "hard; tough encounters that demand tactics and resources",
        CampaignDifficulty.Deadly => "deadly; the dice are not fudged and characters can die often",
        _ => difficulty.ToString(),
    };
}
