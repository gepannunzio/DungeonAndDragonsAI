using System.Text;
using DndAi.Core.Campaigns;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

public static class SystemPromptBuilder
{
    /// <summary>
    /// Renders the full system prompt for a new campaign: the DM persona, how to look up rules with the
    /// given engine, the DM guides and this campaign's settings. The result is stored on the campaign
    /// and never rebuilt.
    /// </summary>
    /// <param name="srdDirectory">Folder holding the SRD markdown files; required for <see cref="DmEngine.ClaudeCode"/>.</param>
    public static string Build(CampaignSettings settings, GameContent content, DmEngine engine = DmEngine.Api, string? srdDirectory = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(content.DmPersona.Trim());
        sb.AppendLine();
        sb.AppendLine(DescribeRulesReference(engine, srdDirectory));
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

    internal static string DescribeRulesReference(DmEngine engine, string? srdDirectory)
    {
        const string shared =
            "The SRD is in English; translate what you use into the player's language.\n\n" +
            "The DM guides below sometimes mention files and folders such as `dnd-5e-srd/...` or `campaigns/...`. " +
            "Those do not exist here: the app saves the campaign for you.";

        if (engine == DmEngine.ClaudeCode)
        {
            if (string.IsNullOrWhiteSpace(srdDirectory))
                throw new ArgumentException("The SRD folder is required for the Claude Code engine.", nameof(srdDirectory));
            return
                "## Rules reference\n\n" +
                $"The D&D 5e System Reference Document is in the folder `{srdDirectory}`, one markdown file per chapter " +
                "(for example `08 spellcasting.md`, `11 monsters.md`, `12 conditions.md`). Use Grep to find an entry by its English name " +
                "and Read to read it whenever you need exact numbers or wording: a spell's effect, a monster's stat block, a condition. " +
                "Do not invent stats that the SRD defines. Never mention files, folders or tools to the player.\n\n" + shared;
        }

        return
            "## Rules reference\n\n" +
            "You have a `lookup_srd` tool that searches the D&D 5e System Reference Document (races, classes, equipment, spells, monsters, " +
            "conditions and more). Use it whenever you need exact numbers or wording: a spell's effect, a monster's stat block, a condition. " +
            "Do not invent stats that the SRD defines.\n\n" + shared.Replace("the app saves the campaign for you.", "the app saves the campaign for you, and `lookup_srd` replaces the SRD files.");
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
