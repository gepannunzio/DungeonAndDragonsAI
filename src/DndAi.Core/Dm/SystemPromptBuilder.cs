using System.Text;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Rules;

namespace DndAi.Core.Dm;

public static class SystemPromptBuilder
{
    /// <summary>
    /// Renders the full system prompt for a new campaign: the DM persona, how to look up rules with the
    /// given engine, the DM guides and this campaign's settings. The result is stored on the campaign
    /// and never rebuilt.
    /// </summary>
    /// <param name="srdDirectory">Folder holding the rules for the campaign's edition (<see cref="RulesFolders.For"/>); required for <see cref="DmEngine.ClaudeCode"/>.</param>
    /// <param name="party">The characters made before the campaign started; empty lets the DM ask the player.</param>
    public static string Build(CampaignSettings settings, GameContent content, DmEngine engine = DmEngine.Api, string? srdDirectory = null, IReadOnlyList<Character>? party = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(content.DmPersona.Trim());
        sb.AppendLine();
        sb.AppendLine(settings.Edition == RulesEdition.Revised2024
            ? DescribeRules2024Reference(engine, srdDirectory)
            : DescribeRulesReference(engine, srdDirectory));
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
        if (party is { Count: > 0 })
        {
            sb.AppendLine();
            sb.AppendLine(DescribeParty(party));
        }
        sb.AppendLine();
        sb.AppendLine(BoardInstructions);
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

    /// <summary>The 2024 rules: SRD 5.2, plus whatever books the player imported (now or later).</summary>
    internal static string DescribeRules2024Reference(DmEngine engine, string? rulesDirectory)
    {
        const string shared =
            "This campaign plays by the 2024 rules of D&D (often called 5.5e), not the 2014 ones: use the 2024 versions of spells, " +
            "feats, conditions, weapon mastery and the rest. The party's sheets were made with the app's own creation steps and may " +
            "show 2014 terms (race instead of species, for example); keep what they say and play by the 2024 rules.\n\n" +
            "The player's own books are theirs to use, not to publish: summarize what you take from them in your own words, and " +
            "never copy long passages to the player.\n\n" +
            "The rules are in English; translate what you use into the player's language.\n\n" +
            "The DM guides below sometimes mention files and folders such as `dnd-5e-srd/...` or `campaigns/...`. " +
            "Those do not exist here: the app saves the campaign for you.";

        if (engine == DmEngine.ClaudeCode)
        {
            if (string.IsNullOrWhiteSpace(rulesDirectory))
                throw new ArgumentException("The rules folder is required for the Claude Code engine.", nameof(rulesDirectory));
            return
                "## Rules reference\n\n" +
                $"The D&D 2024 System Reference Document (SRD 5.2) is in the folder `{Path.Combine(rulesDirectory, "srd-5.2")}`, one markdown file " +
                "per chapter or class (for example `07 spells.md`, `12 monsters a-z.md`, `08 rules glossary.md`, `03.05 fighter.md`). " +
                $"The folder `{Path.Combine(rulesDirectory, "manuales")}` holds the player's own rulebooks (for example the 2024 Player's Handbook), " +
                "turned into text on their computer, one markdown file per book with `[p. N]` page markers. It may be empty, and the player " +
                "may add books at any time, so look again with Glob when you need one. Use Grep to find an entry by its English name and Read " +
                "to read it whenever you need exact numbers or wording: a spell's effect, a monster's stat block, a condition, a subclass " +
                "feature. Look in the player's books for what the SRD lacks (most subclasses, species, backgrounds and spells), and prefer " +
                "them when the two differ. Do not invent stats that the rules define. Never mention files, folders or tools to the player.\n\n" + shared;
        }

        return
            "## Rules reference\n\n" +
            "You have a `lookup_srd` tool. In this campaign it searches the D&D 2024 System Reference Document (SRD 5.2) and also the " +
            "player's own rulebooks if they imported any (for example the 2024 Player's Handbook); results from a book name the book. " +
            "Use it whenever you need exact numbers or wording: a spell's effect, a monster's stat block, a condition, a subclass feature. " +
            "Prefer the player's books when the two differ. Do not invent stats that the rules define.\n\n" +
            shared.Replace("the app saves the campaign for you.", "the app saves the campaign for you, and `lookup_srd` replaces the rules files.");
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
        if (s.Preferences.DescribeForDm() is { Length: > 0 } preferences)
        {
            sb.AppendLine();
            sb.AppendLine(preferences);
            sb.AppendLine();
            sb.AppendLine("Follow these preferences in every session; the lines are never crossed.");
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>How the DM drives the app's combat board. Added to every campaign created since the board exists.</summary>
    internal const string BoardInstructions = """
        # Combat board

        The app shows a battle map during combat. You drive it: whenever combat starts, and at the end of every reply while combat lasts, add one fenced block tagged `board` with the full current state as JSON. The app hides the block from the player and draws the map, so never mention it in the narration.

        ```board
        {
          "map": {
            "width": 12, "height": 8,
            "terrain": [
              { "area": "A1:L1", "kind": "wall" },
              { "area": "E4:F5", "kind": "difficult" },
              { "area": "H6", "kind": "door" }
            ]
          },
          "round": 1,
          "turn": "goblin-1",
          "tokens": [
            { "id": "bram", "name": "Bram", "side": "party", "pos": "B3", "hp": 12, "max_hp": 12, "ac": 16, "initiative": 15, "speed": 30 },
            { "id": "goblin-1", "name": "Goblin 1", "side": "enemy", "pos": "H4", "hp": 7, "max_hp": 7, "ac": 15, "initiative": 17, "conditions": ["prone"] }
          ]
        }
        ```

        - Squares are 5 feet. Columns are letters from A (left), rows are numbers from 1 (top); the map is at most 26 by 26. An `area` is one square ("C4") or a rectangle between two corners ("A1:L1").
        - Terrain kinds: `wall`, `difficult`, `water`, `door`, `hazard`. Every other square is open floor.
        - Sides: `party` for the player characters and companions, `enemy`, `neutral`. Use the characters' names exactly as on their sheets.
        - A creature bigger than Medium takes up more squares: add `"size": 2` for Large (10 by 10 feet), 3 for Huge, 4 for Gargantuan; `pos` is its top-left square.
        - `turn` is the id of the creature acting now. List every creature on the map in each block, with current hit points and conditions. You may leave out `map` when it has not changed since the last block.
        - The player moves their tokens on the map; the app then adds a line such as `🗺 Bram: B3 → E5 (15 pies)` to their message. Treat it as the move they declare, and apply the rules (speed, difficult terrain, opportunity attacks).
        - When you ask the player for a roll (attack, damage, save, check), add `"awaiting_roll": true` to that block; the app does not let them move until you answer the roll.
        - When combat ends, add a block with only `{ "end": true }`.
        - Outside combat, add no block.
        """;

    internal static string DescribeParty(IReadOnlyList<Character> party)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# The party");
        sb.AppendLine();
        sb.AppendLine("The characters are already made; do not ask the player to create them. Use these sheets for every check, save, attack and hit point total.");
        foreach (var c in party)
        {
            sb.AppendLine();
            sb.AppendLine(DescribeCharacter(c));
        }

        var players = party.Where(c => c.Controller == CharacterController.Player).Select(c => c.Name).ToList();
        var companions = party.Where(c => c.Controller == CharacterController.Claude).Select(c => c.Name).ToList();
        sb.AppendLine();
        if (players.Count > 0)
            sb.AppendLine($"The player controls {JoinNames(players)}. Never decide what {(players.Count == 1 ? "that character does, says or feels" : "those characters do, say or feel")}.");
        if (companions.Count > 0)
            sb.AppendLine(
                $"You play {JoinNames(companions)} as {(companions.Count == 1 ? "a companion" : "companions")} of the party: decide their actions in and out of combat, voice them in character, " +
                "and roll for them as you do for NPCs, showing the math. Give them their own opinions and let them help, but keep the spotlight on the player's characters.");
        sb.AppendLine("The app has a dice tray. When the player rolls in it, the message includes the result, for example `🎲 Sigilo: d20+3 = 15 (12+3)`. Accept those results as rolled.");
        return sb.ToString().TrimEnd();
    }

    internal static string DescribeCharacter(Character c)
    {
        var abilities = string.Join(", ", Srd5e.AbilityNames.Select(a =>
        {
            var score = c.Abilities[a.Ability];
            var mod = AbilityScores.Modifier(score);
            return $"{a.Ability.ToString()[..3].ToUpperInvariant()} {score} ({(mod >= 0 ? "+" : "")}{mod})";
        }));
        var skills = c.SkillProficiencies.Count == 0
            ? "none"
            : string.Join(", ", c.SkillProficiencies.Select(Srd5e.SkillById).OfType<Srd5e.SkillInfo>().Select(k => $"{k.Id} {Signed(c.SkillModifier(k))}{(c.Expertise.Contains(k.Id) ? " (expertise)" : "")}"));
        var saves = string.Join(", ", (Srd5e.ClassById(c.Class)?.SavingThrows ?? []).Select(a => $"{a} {Signed(c.SavingThrowModifier(a))}"));

        var sb = new StringBuilder();
        sb.AppendLine($"## {c.Name} ({(c.Controller == CharacterController.Player ? "played by the player" : "played by you")})");
        sb.AppendLine($"- {c.Race} {c.Class}{(string.IsNullOrWhiteSpace(c.Subclass) ? "" : $" ({c.Subclass.Trim()})")}, level {c.Level}{(string.IsNullOrWhiteSpace(c.Background) ? "" : $", background: {c.Background.Trim()}")}");
        sb.AppendLine($"- HP {c.MaxHitPoints}, AC {c.ArmorClass}, speed {c.Speed} ft, proficiency bonus +{c.ProficiencyBonus}");
        sb.AppendLine($"- {abilities}");
        sb.AppendLine($"- Saving throw proficiencies: {(saves.Length == 0 ? "none" : saves)}");
        sb.AppendLine($"- Skill proficiencies: {skills}");
        if (!string.IsNullOrWhiteSpace(c.Proficiencies))
            sb.AppendLine($"- Other proficiencies and languages (in Spanish): {string.Join(" ", c.Proficiencies.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))}");
        if (!string.IsNullOrWhiteSpace(c.Equipment))
            sb.AppendLine($"- Equipment: {c.Equipment.Trim()}");
        if (c.Spells.Count > 0)
            sb.AppendLine($"- Spells: {SrdSpells.DmText(c.Spells)}");
        if (c.MagicItems.Count > 0)
            sb.AppendLine($"- Magic items: {string.Join("; ", c.MagicItems.Select(i => i.DmText()))}");
        if (c.AttackEdits.Count > 0)
            sb.AppendLine($"- Attacks: {Weapons.DmText(c)}");
        if (!string.IsNullOrWhiteSpace(c.Alignment))
            sb.AppendLine($"- Alignment: {c.Alignment}");
        if (!string.IsNullOrWhiteSpace(c.Features))
            sb.AppendLine($"- Features: {string.Join(" ", c.Features.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))}");
        if (!string.IsNullOrWhiteSpace(c.Backstory))
            sb.AppendLine($"- Backstory: {c.Backstory.Trim()}");
        foreach (var (label, text) in new[] { ("Personality", c.PersonalityTraits), ("Ideals", c.Ideals), ("Bonds", c.Bonds), ("Flaws", c.Flaws) })
        {
            if (!string.IsNullOrWhiteSpace(text))
                sb.AppendLine($"- {label}: {text.Trim()}");
        }
        return sb.ToString().TrimEnd();
    }

    private static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();

    private static string JoinNames(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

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
