using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dm;

namespace DndAi.Core.Characters;

/// <summary>What the player asks for when delegating a character to Claude.</summary>
/// <param name="Concept">The player's idea, possibly empty ("a grumpy dwarf cleric").</param>
/// <param name="Party">Characters already in the party, so the new one complements them.</param>
public sealed record CharacterRequest(CampaignSettings Campaign, string Concept, CharacterController Controller, IReadOnlyList<Character> Party);

public interface ICharacterGenerator
{
    Task<Character> GenerateAsync(CharacterRequest request, CancellationToken cancellationToken = default);

    /// <summary>Equipment and spells for the character being made, from the player's idea, background and story.</summary>
    Task<GearSuggestion> SuggestGearAsync(GearRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The prompt, JSON schema and parsing shared by both engines.</summary>
public static class CharacterPrompt
{
    public const string SystemPrompt =
        "You create player characters for Dungeons & Dragons 5th Edition using only the races, classes and skills of the System Reference Document. " +
        "Build a legal, effective character for the requested level: assign the standard array (15, 14, 13, 12, 10, 8) to the abilities that suit the class, and stop there: " +
        "the app adds the racial ability score increases (with the SRD subrace: hill dwarf, high elf, lightfoot halfling, rock gnome) and the ability score improvements of higher levels itself. " +
        "Pick the class's skill proficiencies plus two for the background (a half-elf picks two more); the app adds the race's own skills (the elf's Perception, the half-orc's Intimidation) and a known background's. " +
        "Give equipment as a short list that fits the level (a seasoned adventurer carries better gear and more supplies than a beginner); the app works out the armor class from the armor in it. " +
        "Pick the cantrips and spells a character of that class and level knows or has prepared, from the class's SRD spell list, by their English names. " +
        "Keep the backstory to three to five sentences with a hook the Dungeon Master can use. " +
        "Leave subclass empty for the class's SRD subclass; when the player's concept fits another subclass of the 2014 Player's Handbook better, write its English name (for example Battle Master or School of Illusion). " +
        "Pick an alignment that fits, and write one or two short sentences each for personality traits, ideals, bonds and flaws. " +
        "Write the name in a style that fits the setting, and the background, equipment and backstory in the language you are told. " +
        "Answer only with the JSON object.";

    /// <summary>The same job under the 2024 rules: the background, not the species, gives the ability increases.</summary>
    public const string SystemPrompt2024 =
        "You create player characters for Dungeons & Dragons using the 2024 rules (the revised fifth edition, System Reference Document 5.2): its species, classes, backgrounds and skills. " +
        "Build a legal, effective character for the requested level: assign the standard array (15, 14, 13, 12, 10, 8) to the abilities that suit the class, and stop there: " +
        "species give no ability increases in these rules, and the app adds the background's ability increases and the ability score improvements of higher levels itself. " +
        "Choose a background that fits the concept, preferably one of the list you are given, by its English name; the app adds its two skills and its origin feat, so pick only the class's skill proficiencies. " +
        "Give equipment as a short list that fits the level (a seasoned adventurer carries better gear and more supplies than a beginner); the app works out the armor class from the armor in it. " +
        "Pick the cantrips and prepared spells a character of that class and level has, from the class's 2024 spell list, by their English names. " +
        "Keep the backstory to three to five sentences with a hook the Dungeon Master can use. " +
        "Leave subclass empty for the class's SRD subclass; when the player's concept fits another subclass of the 2024 Player's Handbook better, write its English name (for example Battle Master or Circle of the Stars). " +
        "Pick an alignment that fits, and write one or two short sentences each for personality traits, ideals, bonds and flaws. " +
        "Write the name in a style that fits the setting, and the equipment and backstory in the language you are told. " +
        "Answer only with the JSON object.";

    public static string SystemPromptFor(RulesEdition edition) => edition == RulesEdition.Revised2024 ? SystemPrompt2024 : SystemPrompt;

    /// <summary>The concept is the player's own text, so it goes through the same guard as chat messages.</summary>
    public static void EnsureAllowed(CharacterRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Concept) && PlayerInputGuard.Check(request.Concept.Trim()) is { Allowed: false } verdict)
            throw new DmModelException(verdict.Notice!);
    }

    public static string UserPrompt(CharacterRequest request)
    {
        var s = request.Campaign;
        var sb = new StringBuilder();
        sb.AppendLine($"Create a level {s.StartingLevel} character for the campaign \"{s.Name}\".");
        if (s.StartingLevel > 1)
            sb.AppendLine($"The backstory should explain how they reached level {s.StartingLevel}. The app adds the class features, spell slots and ability score improvements for that level.");
        if (!string.IsNullOrWhiteSpace(s.Premise))
            sb.AppendLine($"Campaign premise: {s.Premise.Trim()}");
        sb.AppendLine($"Tone: {s.Tone}. Difficulty: {s.Difficulty}.");
        sb.AppendLine(request.Controller == CharacterController.Claude
            ? "The Dungeon Master will play this character as a companion of the player's party."
            : "The player will play this character.");
        sb.AppendLine(string.IsNullOrWhiteSpace(request.Concept)
            ? "The player gave no concept: choose one that is fun to play."
            : $"The player's concept: {request.Concept.Trim()}");
        if (request.Party.Count > 0)
        {
            sb.AppendLine("The party already has: " + string.Join("; ", request.Party.Select(c => $"{c.Name} ({c.Race} {c.Class})")) + ".");
            sb.AppendLine("Complement them: prefer a role the party lacks, and do not reuse a name.");
        }
        if (s.Edition == RulesEdition.Revised2024)
            sb.AppendLine("Backgrounds to choose from: " + string.Join(", ", Rules2024.Backgrounds.Select(b => b.EnglishName)) + ".");
        sb.AppendLine($"Write the text fields in {s.Language}.");
        return sb.ToString().TrimEnd();
    }

    /// <summary>The JSON schema the model must follow. Hit points and speed are computed by the app.</summary>
    public static string Schema(RulesEdition edition = RulesEdition.Classic2014)
    {
        JsonArray Enum(IEnumerable<string> values) => new(values.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());
        JsonObject Score() => new() { ["type"] = "integer", ["minimum"] = 3, ["maximum"] = 20 };

        var abilities = new JsonObject();
        foreach (var ability in Enum<Ability>())
            abilities[Key(ability)] = Score();

        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["name"] = new JsonObject { ["type"] = "string" },
                ["race"] = new JsonObject { ["type"] = "string", ["enum"] = Enum(Srd5e.RacesFor(edition).Select(r => r.Id)) },
                ["class"] = new JsonObject { ["type"] = "string", ["enum"] = Enum(Srd5e.Classes.Select(c => c.Id)) },
                ["subclass"] = new JsonObject { ["type"] = "string" },
                ["background"] = new JsonObject { ["type"] = "string" },
                ["abilities"] = new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = abilities,
                    ["required"] = Enum(Enum<Ability>().Select(Key)),
                    ["additionalProperties"] = false,
                },
                ["skills"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string", ["enum"] = Enum(Srd5e.Skills.Select(k => k.Id)) } },
                ["equipment"] = new JsonObject { ["type"] = "string" },
                ["cantrips"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
                ["spells"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
                ["backstory"] = new JsonObject { ["type"] = "string" },
                ["alignment"] = new JsonObject { ["type"] = "string", ["enum"] = Enum(Srd5e.Alignments.Select(a => a.Id)) },
                ["personality_traits"] = new JsonObject { ["type"] = "string" },
                ["ideals"] = new JsonObject { ["type"] = "string" },
                ["bonds"] = new JsonObject { ["type"] = "string" },
                ["flaws"] = new JsonObject { ["type"] = "string" },
            },
            ["required"] = Enum(["name", "race", "class", "subclass", "background", "abilities", "skills", "equipment", "cantrips", "spells", "backstory",
                "alignment", "personality_traits", "ideals", "bonds", "flaws"]),
            ["additionalProperties"] = false,
        };
        return schema.ToJsonString();
    }

    /// <summary>Turns the model's JSON into a character, fixing what can be fixed and rejecting the rest.</summary>
    public static Character Parse(string json, CharacterRequest request)
    {
        var start = json.IndexOf('{');
        var end = json.LastIndexOf('}');
        if (start < 0 || end < start)
            throw new DmModelException("Claude no devolvió un personaje. Reintentá.", retryable: true);

        try
        {
            using var doc = JsonDocument.Parse(json[start..(end + 1)]);
            var root = doc.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";

            var edition = request.Campaign.Edition;
            var revised = edition == RulesEdition.Revised2024;
            var race = Srd5e.RacesFor(edition).FirstOrDefault(r => r.Id == Text("race")) ?? throw new FormatException("race");
            var cls = Srd5e.ClassById(Text("class")) ?? throw new FormatException("class");
            var abilities = AbilityScores.Average;
            var scores = root.GetProperty("abilities");
            foreach (var ability in Enum<Ability>())
                abilities = abilities.With(ability, Math.Clamp(scores.GetProperty(Key(ability)).GetInt32(), 3, 20));

            // In 2024 a known background is stored by its Spanish name and brings its own two skills and ability increases.
            var background = Text("background");
            var known = revised ? Rules2024.FindBackground(background) : null;
            if (known is not null)
                background = known.Name;
            var classic = revised ? null : ProficiencyRules.FindBackground2014(background);
            if (classic is not null)
                background = classic.Name;
            var picks = root.TryGetProperty("skills", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(s => s.GetString()).Where(s => Srd5e.SkillById(s) is not null).Select(s => s!).Distinct().ToList()
                : [];
            // The race's and the background's own skills, then the model's picks up to the count, filled from the class's list.
            var skills = ProficiencyRules.CompleteSkills(picks, race.Id, background, cls.Id, edition);
            // The app adds the increases itself: the background's in 2024, the race's (with the SRD subrace) in 2014.
            var increases = revised ? Rules2024.DefaultOrigin(background, cls.Id) : Srd5e.RacialBonuses(race.Id, abilities);
            foreach (var ability in Enum<Ability>())
                abilities = abilities.With(ability, Math.Min(20, abilities[ability] + increases[ability]));
            var level = Math.Clamp(request.Campaign.StartingLevel, 1, 20);
            var srdSubclass = ClassProgression.SrdSubclass(cls.Id, edition);
            var writtenSubclass = Text("subclass");
            var subclass = srdSubclass is null || level < srdSubclass.Level ? ""
                : ClassProgression.SubclassName(cls.Id, writtenSubclass.Length > 60 ? writtenSubclass[..60] : writtenSubclass, edition);
            var improvements = ClassProgression.DistributeImprovements(abilities, ClassProgression.AbilityPriority(cls.Id),
                2 * ClassProgression.AbilityScoreImprovements(cls.Id, level, edition));
            foreach (var ability in Enum<Ability>())
                abilities = abilities.With(ability, abilities[ability] + improvements[ability]);
            var name = Text("name");
            if (name.Length == 0)
                throw new FormatException("name");
            var equipment = Text("equipment");
            var cantrips = SrdSpells.Cantrips(cls.Id, level) > 0 ? SrdSpells.ForClass(cls.Id, 0, edition) : [];
            var leveled = Enumerable.Range(1, SrdSpells.MaxSpellLevel(cls.Id, level, edition)).SelectMany(l => SrdSpells.ForClass(cls.Id, l, edition)).ToList();
            List<string> spells =
            [
                .. GearPrompt.PickSpells(root, "cantrips", cantrips, SrdSpells.Cantrips(cls.Id, level), edition),
                .. GearPrompt.PickSpells(root, "spells", leveled, SrdSpells.SpellsToPick(cls.Id, level, abilities, edition), edition),
            ];

            var expertiseCount = ProficiencyRules.ExpertiseCount(cls.Id, level, edition);
            var draft = new Character { Name = name, Race = race.Id, Class = cls.Id, Abilities = abilities, SkillProficiencies = skills };
            return new Character
            {
                Name = name,
                Race = race.Id,
                Class = cls.Id,
                Level = level,
                Subclass = subclass,
                Experience = Srd5e.ExperienceAtLevel(level),
                Background = background,
                Abilities = abilities,
                MaxHitPoints = Srd5e.SuggestedHitPoints(cls.Id, level, abilities.Constitution, subclass, edition, race.Id, background),
                ArmorClass = StartingGear.ArmorClass(cls.Id, subclass, level, abilities, equipment, edition).ArmorClass,
                Speed = race.Speed,
                SkillProficiencies = skills,
                Expertise = expertiseCount > 0 ? ProficiencyRules.SuggestExpertise(draft, expertiseCount, edition) : [],
                Proficiencies = ProficiencyRules.Default(race.Id, cls.Id, background, level, subclass, edition),
                Equipment = equipment,
                Spells = spells,
                Backstory = Text("backstory"),
                Controller = request.Controller,
                // Older replies may lack these; the sheet just leaves them blank.
                Alignment = Srd5e.Alignments.Any(a => a.Id == Text("alignment")) ? Text("alignment") : "",
                PersonalityTraits = Text("personality_traits"),
                Ideals = Text("ideals"),
                Bonds = Text("bonds"),
                Flaws = Text("flaws"),
                Features = Srd5e.DefaultFeatures(race.Id, cls.Id, level, subclass, edition, background),
            };
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            throw new DmModelException("Claude devolvió un personaje incompleto. Reintentá.", retryable: true);
        }
    }

    private static string Key(Ability ability) => ability.ToString().ToLowerInvariant();

    private static IEnumerable<T> Enum<T>() where T : struct, System.Enum => System.Enum.GetValues<T>();
}

/// <summary>Creates a character with one <c>claude -p</c> call using structured output; no session is kept.</summary>
public sealed class ClaudeCodeCharacterGenerator : ICharacterGenerator
{
    private readonly IClaudeCliRunner _runner;
    private readonly string _executable;
    private readonly string _model;
    private readonly string _workDirectory;

    public ClaudeCodeCharacterGenerator(IClaudeCliRunner runner, string executable, string model, string workDirectory)
    {
        _runner = runner;
        _executable = executable;
        _model = model;
        _workDirectory = workDirectory;
    }

    public async Task<Character> GenerateAsync(CharacterRequest request, CancellationToken cancellationToken = default)
    {
        CharacterPrompt.EnsureAllowed(request);
        Directory.CreateDirectory(_workDirectory);
        var cli = new ClaudeCliRequest(_executable, BuildArguments(request.Campaign.Edition), CharacterPrompt.UserPrompt(request), _workDirectory);
        var result = await _runner.RunAsync(cli, cancellationToken);
        return CharacterPrompt.Parse(StructuredOutput(result) ?? ClaudeCodeDungeonMaster.Parse(result).Text, request);
    }

    public async Task<GearSuggestion> SuggestGearAsync(GearRequest request, CancellationToken cancellationToken = default)
    {
        GearPrompt.EnsureAllowed(request);
        Directory.CreateDirectory(_workDirectory);
        var cli = new ClaudeCliRequest(_executable, BuildArguments(GearPrompt.SystemPrompt, GearPrompt.Schema(request)), GearPrompt.UserPrompt(request), _workDirectory);
        var result = await _runner.RunAsync(cli, cancellationToken);
        return GearPrompt.Parse(StructuredOutput(result) ?? ClaudeCodeDungeonMaster.Parse(result).Text, request);
    }

    /// <summary>The <c>structured_output</c> of a successful run, or null to fall back to the text result and its error handling.</summary>
    internal static string? StructuredOutput(ClaudeCliResult result)
    {
        if (result.ExitCode != 0)
            return null;
        try
        {
            using var doc = JsonDocument.Parse(result.Stdout);
            var root = doc.RootElement;
            var ok = !(root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True);
            return ok && root.TryGetProperty("structured_output", out var output) && output.ValueKind == JsonValueKind.Object
                ? output.GetRawText()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal List<string> BuildArguments(RulesEdition edition = RulesEdition.Classic2014) =>
        BuildArguments(CharacterPrompt.SystemPromptFor(edition), CharacterPrompt.Schema(edition));

    private List<string> BuildArguments(string systemPrompt, string schema) =>
    [
        "-p",
        "--output-format", "json",
        "--no-session-persistence",
        "--system-prompt", systemPrompt,
        "--model", _model,
        "--json-schema", schema,
        // No tools: the answer is the JSON alone. Structured output itself takes a turn.
        "--tools", "",
        "--disallowedTools", ClaudeCodeDungeonMaster.DeniedTools,
        "--permission-mode", "dontAsk",
        "--max-turns", "3",
        "--setting-sources", "project",
        "--strict-mcp-config",
        "--disable-slash-commands",
    ];
}

/// <summary>Creates a character with one Messages API call.</summary>
public sealed class ApiCharacterGenerator : ICharacterGenerator
{
    private readonly IDmModelClient _client;

    public ApiCharacterGenerator(IDmModelClient client)
    {
        _client = client;
    }

    public async Task<Character> GenerateAsync(CharacterRequest request, CancellationToken cancellationToken = default)
    {
        CharacterPrompt.EnsureAllowed(request);
        var edition = request.Campaign.Edition;
        var prompt = CharacterPrompt.UserPrompt(request) + "\n\nReply with one JSON object that follows this schema:\n" + CharacterPrompt.Schema(edition);
        var response = await _client.SendAsync(new DmModelRequest(CharacterPrompt.SystemPromptFor(edition), [StoredMessage.UserText(prompt)], []), cancellationToken);
        if (response.StopReason == DmStopReason.Refusal)
            throw new DmModelException("Claude no quiso crear ese personaje. Probá con otra idea.");
        var text = string.Concat(response.Content.Where(b => b.Kind == BlockKind.Text).Select(b => b.Text));
        return CharacterPrompt.Parse(text, request);
    }

    public async Task<GearSuggestion> SuggestGearAsync(GearRequest request, CancellationToken cancellationToken = default)
    {
        GearPrompt.EnsureAllowed(request);
        var prompt = GearPrompt.UserPrompt(request) + "\n\nReply with one JSON object that follows this schema:\n" + GearPrompt.Schema(request);
        var response = await _client.SendAsync(new DmModelRequest(GearPrompt.SystemPrompt, [StoredMessage.UserText(prompt)], []), cancellationToken);
        if (response.StopReason == DmStopReason.Refusal)
            throw new DmModelException("Claude no quiso sugerir ese equipo. Probá con otra idea.");
        return GearPrompt.Parse(string.Concat(response.Content.Where(b => b.Kind == BlockKind.Text).Select(b => b.Text)), request);
    }
}
