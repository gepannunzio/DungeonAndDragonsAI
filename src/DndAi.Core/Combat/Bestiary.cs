using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Rules;

namespace DndAi.Core.Combat;

/// <summary>
/// A creature of the SRD, with what the board needs (armor class, hit points, speed, initiative bonus, challenge and XP) and
/// its stat block read into parts: ability scores and saves, skills, attacks, and the traits and actions as text. A DM's own
/// version (<see cref="IsCustom"/>) is kept in <see cref="Campaign.Creatures"/>.
/// </summary>
public sealed record Monster(string Name, string Kind, int ArmorClass, int HitPoints, string HitDice, int Speed, int Initiative, string Challenge, int Experience)
{
    /// <summary>"Guerrero goblin · VD 1/4 · 50 PX", with a star for the DM's own creatures.</summary>
    [JsonIgnore]
    public string Label => $"{(IsCustom ? "★ " : "")}{SpanishName} · VD {Challenge} · {Experience:N0} PX";

    /// <summary>"Feérico pequeño (goblinoide) · CA 15 · 10 PV · 30 pies".</summary>
    [JsonIgnore]
    public string Details => $"{CreatureSpanish.Kind(Kind)} · CA {ArmorClass} · {HitPoints} PV · {Speed} pies";

    /// <summary>The SRD's stat block as plain text, for the DM to read.</summary>
    public string Block { get; init; } = "";

    /// <summary>
    /// Squares per side it takes up on the board, from the size in <see cref="Kind"/>: Large 2 (10 by 10 feet), Huge 3, Gargantuan
    /// 4 (20 by 20 feet or more), everything smaller 1 (the SRD's «Size Categories» table).
    /// </summary>
    [JsonIgnore]
    public int Squares => SquaresFor(Kind);

    public static int SquaresFor(string kind)
    {
        var first = kind.TrimStart().Split([' ', ',', '('], 2)[0].ToLowerInvariant();
        return first switch
        {
            "large" or "grande" => 2,
            "huge" or "enorme" => 3,
            "gargantuan" or "gargantuesco" or "gargantuesca" => 4,
            _ => 1,
        };
    }

    /// <summary>The attacks in the block, to roll from it.</summary>
    public IReadOnlyList<MonsterAttack> Attacks { get; init; } = [];

    /// <summary>Strength to Charisma; empty when the block has no table.</summary>
    public IReadOnlyList<int> Abilities { get; init; } = [];

    /// <summary>The saving throw bonus of each ability, in the same order; empty when the block has no table.</summary>
    public IReadOnlyList<int> Saves { get; init; } = [];

    public IReadOnlyList<MonsterSkill> Skills { get; init; } = [];

    /// <summary>Traits, actions, bonus actions, reactions and legendary actions, in the block's order.</summary>
    public IReadOnlyList<MonsterTrait> Traits { get; init; } = [];

    /// <summary>The DM's own notes on their version.</summary>
    public string Notes { get; init; } = "";

    /// <summary>Made or changed by the DM for this campaign.</summary>
    public bool IsCustom { get; init; }

    /// <summary>The SRD creature a DM's version started from.</summary>
    public string? Base { get; init; }

    /// <summary>A DM's version kept as the DM read it, already in Spanish: Claude is not asked to translate it.</summary>
    public bool Translated { get; init; }

    /// <summary>The name in Spanish when the app knows it ("Guerrero goblin"), else the name.</summary>
    [JsonIgnore]
    public string SpanishName => CreatureSpanish.Name(Name);

    public override string ToString() => Label;
}

/// <summary>A skill in a stat block: "Stealth +6".</summary>
public sealed record MonsterSkill(string Name, int Bonus)
{
    /// <summary>"Sigilo +6", in Spanish when the app knows the skill.</summary>
    [JsonIgnore]
    public string Label => $"{Bestiary.SkillName(Name)} {(Bonus >= 0 ? "+" : "")}{Bonus}";
}

/// <summary>An entry of a stat block: a trait or an action ("Acciones", "Nimble Escape", what it does).</summary>
public sealed record MonsterTrait(string Section, string Name, string Text);

/// <summary>An attack in a stat block: "Scimitar", +4 to hit, 1d6+2 slashing, reach 5 ft. or range 80/320 ft.</summary>
/// <param name="Reach">Melee reach in feet, or null for an attack that is only ranged.</param>
/// <param name="Range">Ranged distance as the block says it ("80/320", "60"), or null for a melee-only attack.</param>
public sealed record MonsterAttack(string Name, int Bonus, string? Damage, string DamageType, int? Reach = null, string? Range = null)
{
    /// <summary>"alcance 10 pies", "distancia 80/320 pies" or both; empty when the block says neither.</summary>
    [JsonIgnore]
    public string ReachLabel => string.Join(" o ", new[]
    {
        Reach is { } r ? $"alcance {r} pies" : null,
        Range is { Length: > 0 } g ? $"distancia {g} pies" : null,
    }.Where(x => x is not null));

    [JsonIgnore]
    public bool HasReach => ReachLabel.Length > 0;

    /// <summary>The farthest it reaches in feet: the melee reach, or the long range; null when unknown.</summary>
    [JsonIgnore]
    public int? MaxFeet => Math.Max(Reach ?? 0, LongRange ?? 0) is > 0 and var feet ? feet : null;

    /// <summary>The normal range in feet (the first number of "80/320").</summary>
    [JsonIgnore]
    public int? NormalRange => Range is { } g && int.TryParse(g.Split('/')[0], out var n) ? n : null;

    /// <summary>The long range in feet (the last number of "80/320").</summary>
    [JsonIgnore]
    public int? LongRange => Range is { } g && int.TryParse(g.Split('/')[^1], out var n) ? n : null;

    /// <summary>
    /// Why an attack at a target this many feet away has a problem: out of reach, out of range, or at disadvantage past the
    /// normal range; null when it is fine or the block says nothing.
    /// </summary>
    public string? DistanceProblem(int feet)
    {
        if (Reach is null && Range is null)
            return null;
        if (Reach is { } reach && feet <= reach)
            return null;
        if (NormalRange is { } normal && feet <= normal)
            return null;
        if (LongRange is { } far && feet <= far)
            return $"a {feet} pies: más allá de su distancia normal, con desventaja";
        return Range is null ? $"a {feet} pies: fuera de su alcance ({Reach} pies)" : $"a {feet} pies: fuera de su distancia ({Range} pies)";
    }

    /// <summary>"Scimitar: +4 · 1d6+2 slashing".</summary>
    [JsonIgnore]
    public string Label => $"{Name}: {(Bonus >= 0 ? "+" : "")}{Bonus}" + (Damage is null ? "" : $" · {Damage} {DamageType}".TrimEnd());

    [JsonIgnore]
    public string HitLabel => $"{Name} {(Bonus >= 0 ? "+" : "")}{Bonus}";

    [JsonIgnore]
    public string DamageLabel => Damage ?? "";

    [JsonIgnore]
    public bool HasDamage => Damage is not null;

    public override string ToString() => Label;
}

/// <summary>A group of the same creature in an encounter.</summary>
public sealed record EncounterGroup(Monster Monster, int Count)
{
    public int Experience => Monster.Experience * Count;

    public override string ToString() => $"{Count} × {Monster.SpanishName}";
}

public enum EncounterDifficulty
{
    Low,
    Moderate,
    High,
}

/// <summary>An encounter made for the party: the groups of creatures, their XP, and the party's budget for that difficulty.</summary>
public sealed record Encounter(IReadOnlyList<EncounterGroup> Groups, int Budget)
{
    public int Experience => Groups.Sum(g => g.Experience);

    /// <summary>"3 × Goblin Warrior, 1 × Bugbear Warrior (350 de 450 PX)".</summary>
    public string Summary => string.Join(", ", Groups) + $" ({Experience:N0} de {Budget:N0} PX)";
}

/// <summary>
/// The SRD's creatures, read from the stat blocks in the rules shipped with the app (SRD 5.1 for 2014 campaigns, SRD 5.2 for
/// 2024 ones), and the 2024 rules' XP budget for building an encounter.
/// </summary>
public static partial class Bestiary
{
    private static readonly Dictionary<RulesEdition, IReadOnlyList<Monster>> Cache = [];
    private static IReadOnlyList<(int Level, int Low, int Moderate, int High)>? _budgets;

    /// <summary>Every creature of the edition's SRD, by name.</summary>
    public static IReadOnlyList<Monster> For(RulesEdition edition, GameContent? content = null)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(edition, out var cached))
                return cached;
            content ??= GameContent.Load();
            var monsters = content.ChaptersFor(edition).SelectMany(c => Parse(c.Value))
                .GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Cache[edition] = monsters;
            return monsters;
        }
    }

    [GeneratedRegex(@"^#{2,6}\s+(?<name>[^\n#]+?)\s*\n+\*(?<kind>(?:Tiny|Small|Medium|Large|Huge|Gargantuan)[^*\n]*)\*", RegexOptions.Multiline)]
    private static partial Regex Header();

    [GeneratedRegex(@"Armor Class\**:?\**\s*(?<v>\d+)")]
    private static partial Regex ArmorClassLine();

    [GeneratedRegex(@"Hit Points\**:?\**\s*(?<v>\d+)\s*(?:\((?<dice>[^)]*)\))?")]
    private static partial Regex HitPointsLine();

    [GeneratedRegex(@"Speed\**:?\**\s*(?<v>\d+)\s*ft")]
    private static partial Regex SpeedLine();

    [GeneratedRegex(@"\*\*(?:Challenge|CR)\**:?\**\s*(?<cr>\d+(?:/\d+)?)\s*\((?:XP\s*)?(?<xp>[\d,]+)")]
    private static partial Regex ChallengeLine();

    [GeneratedRegex(@"Initiative\**:?\**\s*(?<v>[+\-−]\d+)")]
    private static partial Regex InitiativeLine();

    // 2024 blocks: "| DEX | 15 | +2 | +2 |".
    [GeneratedRegex(@"^\|\s*DEX\s*\|\s*\d+\s*\|\s*(?<v>[+\-−]\d+)", RegexOptions.Multiline)]
    private static partial Regex DexRow2024();

    // 2014 blocks: the row under "| STR | DEX |...", whose second cell is like "9 (−1)".
    [GeneratedRegex(@"\|\s*STR\s*\|\s*DEX[^\n]*\n\|[-|\s]+\n\|[^|\n]*\|\s*\d+\s*\((?<v>[+\-−]\d+)\)")]
    private static partial Regex DexRow2014();

    // "***Scimitar.** Melee Weapon Attack:* +4 to hit" (2014) and "***Scimitar.*** *Melee Attack Roll:* +4" (2024).
    [GeneratedRegex(@"^\*\*\*(?<name>[^.*\n]+)\.\**\s*\*?[^\n]*?Attack[^\n+\-−]*?(?<bonus>[+\-−]\d+)(?<rest>[^\n]*)", RegexOptions.Multiline)]
    private static partial Regex AttackLine();

    [GeneratedRegex(@"\((?<dice>\d+d\d+(?:\s*[+\-−]\s*\d+)?)\)\s*(?<type>[A-Za-z]+)?\s*damage")]
    private static partial Regex DamageDice();

    [GeneratedRegex(@"\breach\s+(?<feet>\d+)\s*ft", RegexOptions.IgnoreCase)]
    private static partial Regex ReachFeet();

    [GeneratedRegex(@"\brange\s+(?<range>\d+(?:\s*/\s*\d+)?)\s*ft", RegexOptions.IgnoreCase)]
    private static partial Regex RangeFeet();

    /// <summary>The attacks of a block, with their first damage roll.</summary>
    public static IReadOnlyList<MonsterAttack> AttacksIn(string block) => AttackLine().Matches(block).Select(m =>
    {
        var rest = m.Groups["rest"].Value;
        var damage = DamageDice().Match(rest);
        // The reach or range comes before "Hit:"; a later "range" is the attack's effect, not where it reaches.
        var before = rest.Split("Hit:")[0];
        var reach = ReachFeet().Match(before);
        var range = RangeFeet().Match(before);
        return new MonsterAttack(m.Groups["name"].Value.Trim(), Signed(m.Groups["bonus"].Value),
            damage.Success ? damage.Groups["dice"].Value.Replace(" ", "").Replace('−', '-') : null,
            damage.Groups["type"].Value.ToLowerInvariant(),
            reach.Success ? int.Parse(reach.Groups["feet"].Value) : null,
            range.Success ? range.Groups["range"].Value.Replace(" ", "") : null);
    }).ToList();

    [GeneratedRegex(@"^\|?[\s\-|:]+\|?$")]
    private static partial Regex TableRule();

    /// <summary>A stat block's markdown as plain lines: no asterisks or heading marks, tables as spaced columns.</summary>
    public static string PlainBlock(string block) => string.Join("\n", block.Replace("\r\n", "\n").Split('\n')
        .Select(l => l.Trim())
        .Where(l => !TableRule().IsMatch(l) || l.Length == 0)
        .Select(l => l.StartsWith('|') ? string.Join("   ", l.Trim('|').Split('|').Select(c => c.Trim())) : l)
        .Select(l => l.TrimStart('#', ' ').Replace("*", "").Replace("_", ""))
        .Select(l => l.StartsWith("- ") ? l[2..] : l))
        .Trim().Replace("\n\n\n", "\n\n");

    /// <summary>The stat blocks in one chapter. A block missing any number the board needs is left out.</summary>
    public static IReadOnlyList<Monster> Parse(string markdown)
    {
        var text = markdown.Replace("\r\n", "\n");
        var headers = Header().Matches(text);
        var monsters = new List<Monster>();
        for (var i = 0; i < headers.Count; i++)
        {
            var start = headers[i].Index;
            var end = i + 1 < headers.Count ? headers[i + 1].Index : text.Length;
            var block = text[start..end];
            var ac = ArmorClassLine().Match(block);
            var hp = HitPointsLine().Match(block);
            var speed = SpeedLine().Match(block);
            var cr = ChallengeLine().Match(block);
            if (!ac.Success || !hp.Success || !speed.Success || !cr.Success)
                continue;
            var (abilities, saves) = AbilitiesIn(block);
            var initiative = InitiativeLine().Match(block) is { Success: true } i24 ? i24
                : DexRow2024().Match(block) is { Success: true } d24 ? d24
                : DexRow2014().Match(block);
            monsters.Add(new Monster(
                headers[i].Groups["name"].Value.Trim(),
                headers[i].Groups["kind"].Value.Trim().TrimEnd(',').Split(',')[0].Trim(),
                int.Parse(ac.Groups["v"].Value, CultureInfo.InvariantCulture),
                int.Parse(hp.Groups["v"].Value, CultureInfo.InvariantCulture),
                hp.Groups["dice"].Value.Trim(),
                int.Parse(speed.Groups["v"].Value, CultureInfo.InvariantCulture),
                initiative.Success ? Signed(initiative.Groups["v"].Value) : 0,
                cr.Groups["cr"].Value,
                int.Parse(cr.Groups["xp"].Value.Replace(",", ""), CultureInfo.InvariantCulture))
            {
                Block = PlainBlock(block),
                Attacks = AttacksIn(block),
                Abilities = abilities,
                Saves = saves,
                Skills = SkillsIn(block),
                Traits = TraitsIn(block),
            });
        }
        return monsters;
    }

    private static int Signed(string value) => int.Parse(value.Replace('−', '-'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static readonly string[] AbilityKeys = ["STR", "DEX", "CON", "INT", "WIS", "CHA"];

    // 2024: "| DEX | 15 | +2 | +2 |".
    [GeneratedRegex(@"^\|\s*(?<key>STR|DEX|CON|INT|WIS|CHA)\s*\|\s*(?<score>\d+)\s*\|\s*(?<mod>[+\-−]?\d+)\s*\|\s*(?<save>[+\-−]?\d+)\s*\|", RegexOptions.Multiline)]
    private static partial Regex AbilityRow2024();

    // 2014: the row under "| STR | DEX | CON | INT | WIS | CHA |".
    [GeneratedRegex(@"\|\s*STR\s*\|\s*DEX[^\n]*\n\|[-|\s:]+\n(?<row>\|[^\n]*)")]
    private static partial Regex AbilityTable2014();

    [GeneratedRegex(@"(?<score>\d+)\s*\((?<mod>[+\-−]?\d+)\)")]
    private static partial Regex ScoreCell();

    [GeneratedRegex(@"Saving Throws\**:?\**\s*(?<list>[^\n]+)")]
    private static partial Regex SavesLine();

    [GeneratedRegex(@"\b(?<key>Str|Dex|Con|Int|Wis|Cha)[a-z]*\s*(?<bonus>[+\-−]\d+)")]
    private static partial Regex SaveEntry();

    [GeneratedRegex(@"Skills\**:?\**\s*(?<list>[^\n]+)")]
    private static partial Regex SkillsLine();

    [GeneratedRegex(@"(?<name>[A-Z][A-Za-z' ]*?)\s*(?<bonus>[+\-−]\d+)")]
    private static partial Regex SkillEntry();

    /// <summary>The six scores and saves of a block (2024 table with its SAVE column, or 2014 table plus "Saving Throws").</summary>
    public static (IReadOnlyList<int> Scores, IReadOnlyList<int> Saves) AbilitiesIn(string block)
    {
        var text = block.Replace("\r\n", "\n");
        var rows = AbilityRow2024().Matches(text).ToDictionary(m => m.Groups["key"].Value, m => m, StringComparer.Ordinal);
        if (AbilityKeys.All(rows.ContainsKey))
            return (AbilityKeys.Select(k => int.Parse(rows[k].Groups["score"].Value, CultureInfo.InvariantCulture)).ToList(),
                AbilityKeys.Select(k => Signed(rows[k].Groups["save"].Value)).ToList());
        if (AbilityTable2014().Match(text) is not { Success: true } table)
            return ([], []);
        var cells = ScoreCell().Matches(table.Groups["row"].Value);
        if (cells.Count < 6)
            return ([], []);
        var scores = cells.Take(6).Select(c => int.Parse(c.Groups["score"].Value, CultureInfo.InvariantCulture)).ToList();
        var saves = cells.Take(6).Select(c => Signed(c.Groups["mod"].Value)).ToList();
        if (SavesLine().Match(text) is { Success: true } line)
        {
            foreach (Match entry in SaveEntry().Matches(line.Groups["list"].Value))
            {
                var index = Array.FindIndex(AbilityKeys, k => k.Equals(entry.Groups["key"].Value, StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                    saves[index] = Signed(entry.Groups["bonus"].Value);
            }
        }
        return (scores, saves);
    }

    /// <summary>The skills of a block: "Perception +11, Stealth +7".</summary>
    public static IReadOnlyList<MonsterSkill> SkillsIn(string block) =>
        SkillsLine().Match(block.Replace("\r\n", "\n")) is { Success: true } line
            ? SkillEntry().Matches(line.Groups["list"].Value).Select(m => new MonsterSkill(m.Groups["name"].Value.Trim(), Signed(m.Groups["bonus"].Value))).ToList()
            : [];

    /// <summary>A skill's Spanish name ("Stealth" is "Sigilo"), or the name as it came.</summary>
    public static string SkillName(string english) =>
        Characters.Srd5e.SkillById(english.Trim().ToLowerInvariant().Replace(' ', '-'))?.Name ?? english;

    private static readonly (string English, string Spanish)[] SectionNames =
    [
        ("Traits", "Rasgos"), ("Actions", "Acciones"), ("Bonus Actions", "Acciones adicionales"), ("Reactions", "Reacciones"),
        ("Legendary Actions", "Acciones legendarias"), ("Mythic Actions", "Acciones míticas"), ("Lair Actions", "Acciones de guarida"),
    ];

    [GeneratedRegex(@"^(?:#{2,6}\s*|\*\*)(?<name>[A-Za-z ]+?)\**\s*$")]
    private static partial Regex SectionLine();

    [GeneratedRegex(@"^\*{2,3}(?<name>[^*\n]+?)\.?\*{2,3}\.?\s*(?<text>.*)$")]
    private static partial Regex EntryLine();

    private static readonly HashSet<string> StatLines = new(StringComparer.OrdinalIgnoreCase)
    {
        "Armor Class", "Hit Points", "Speed", "Saving Throws", "Skills", "Challenge", "Proficiency Bonus",
    };

    /// <summary>
    /// The traits and actions of a block, by section, as plain text: the entries are the "***Name.***" lines and what follows
    /// them up to the next one. 2014 blocks start with traits and no heading.
    /// </summary>
    public static IReadOnlyList<MonsterTrait> TraitsIn(string block)
    {
        var traits = new List<MonsterTrait>();
        var section = "Rasgos";
        string? name = null;
        var text = new List<string>();
        void Flush()
        {
            if (name is not null)
                traits.Add(new MonsterTrait(section, name, Clean(string.Join("\n", text))));
            name = null;
            text.Clear();
        }
        foreach (var raw in block.Replace("\r\n", "\n").Split('\n').Skip(1))
        {
            var line = raw.Trim();
            if (SectionLine().Match(line) is { Success: true } heading
                && SectionNames.FirstOrDefault(n => n.English.Equals(heading.Groups["name"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { Spanish: { } spanish })
            {
                Flush();
                section = spanish;
                continue;
            }
            if (EntryLine().Match(line) is { Success: true } entry)
            {
                Flush();
                name = entry.Groups["name"].Value.Trim().TrimEnd('.');
                // 2014 blocks write armor, hit points, speed, saves, skills and challenge the same way: the sheet shows those already.
                if (StatLines.Contains(name))
                {
                    name = null;
                    continue;
                }
                text.Add(entry.Groups["text"].Value);
            }
            else if (name is not null && line.Length > 0 && !line.StartsWith('#') && !line.StartsWith('|'))
                text.Add(line);
        }
        Flush();
        return traits;
    }

    private static string Clean(string text) =>
        Regex.Replace(text.Replace("*", "").Replace("_", ""), "[ \t]{2,}", " ").Trim();

    [GeneratedRegex(@"^\|\s*(?<level>\d+)\s*\|\s*(?<low>[\d,]+)\s*\|\s*(?<mod>[\d,]+)\s*\|\s*(?<high>[\d,]+)\s*\|", RegexOptions.Multiline)]
    private static partial Regex BudgetRow();

    /// <summary>The XP budget per character by level, from the SRD 5.2's "XP Budget per Character" table.</summary>
    public static IReadOnlyList<(int Level, int Low, int Moderate, int High)> Budgets(GameContent? content = null)
    {
        if (_budgets is { } known)
            return known;
        content ??= GameContent.Load();
        var toolbox = content.Srd2024Chapters.First(c => c.Key.Contains("gameplay toolbox", StringComparison.OrdinalIgnoreCase)).Value.Replace("\r\n", "\n");
        var table = toolbox[toolbox.IndexOf("XP Budget per Character:", StringComparison.Ordinal)..];
        static int N(Match m, string g) => int.Parse(m.Groups[g].Value.Replace(",", ""), CultureInfo.InvariantCulture);
        var rows = BudgetRow().Matches(table).Select(m => (N(m, "level"), N(m, "low"), N(m, "mod"), N(m, "high")))
            .TakeWhile((r, i) => r.Item1 == i + 1).ToList();
        return _budgets = rows;
    }

    /// <summary>The party's XP budget: the budget per character at the party's level, times the number of characters.</summary>
    public static int Budget(int level, int characters, EncounterDifficulty difficulty)
    {
        var row = Budgets()[Math.Clamp(level, 1, 20) - 1];
        var each = difficulty switch { EncounterDifficulty.Low => row.Low, EncounterDifficulty.High => row.High, _ => row.Moderate };
        return each * Math.Max(1, characters);
    }

    public const int MaxCreatures = 8;

    [GeneratedRegex(@"^\s*[-•*]?\s*(?<count>\d+)\s*[×xX*]\s*(?<name>.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex GroupLine();

    /// <summary>
    /// The encounter in Claude's reply ("3 × Goblin Warrior" lines, then "Nota: ..."): only creatures of the pool by their exact
    /// name, at most <see cref="MaxCreatures"/>, and groups that would go over the budget are cut down or left out.
    /// </summary>
    public static (Encounter Encounter, string? Note) ReadEncounter(string reply, IReadOnlyList<Monster> pool, int budget)
    {
        var groups = new List<EncounterGroup>();
        var spent = 0;
        var creatures = 0;
        foreach (Match line in GroupLine().Matches(reply))
        {
            var name = line.Groups["name"].Value.Trim().TrimEnd('.', ',').Trim('*', '"', ' ');
            if (pool.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) is not { Experience: > 0 } monster
                || groups.Any(g => g.Monster == monster))
                continue;
            var count = Math.Min(int.Parse(line.Groups["count"].Value, CultureInfo.InvariantCulture), MaxCreatures - creatures);
            count = Math.Min(count, (budget - spent) / monster.Experience);
            if (count <= 0)
                continue;
            groups.Add(new EncounterGroup(monster, count));
            spent += count * monster.Experience;
            creatures += count;
        }
        var note = reply.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Nota:", StringComparison.OrdinalIgnoreCase));
        return (new Encounter(groups, budget), note is null ? null : note[5..].Trim());
    }

    /// <summary>
    /// A random encounter that spends the budget without going over: a main group of one creature, and sometimes a smaller
    /// group of a cheaper one, never more than <see cref="MaxCreatures"/> creatures. <paramref name="pool"/> limits the
    /// creatures to pick from (a type, a few names); null takes the whole edition.
    /// </summary>
    public static Encounter Random(RulesEdition edition, int level, int characters, EncounterDifficulty difficulty, Random? random = null,
        IReadOnlyList<Monster>? pool = null)
    {
        random ??= System.Random.Shared;
        var budget = Budget(level, characters, difficulty);
        // Creatures far below the party only pad the count; ones near the whole budget make a boss fight.
        var candidates = (pool ?? For(edition)).Where(m => m.Experience > 0 && m.Experience <= budget && m.Experience * MaxCreatures >= budget / 2).ToList();
        if (candidates.Count == 0)
            candidates = (pool ?? For(edition)).Where(m => m.Experience > 0 && m.Experience <= budget).ToList();
        if (candidates.Count == 0)
            return new Encounter([], budget);
        var main = candidates[random.Next(candidates.Count)];
        var count = Math.Clamp(budget / main.Experience, 1, MaxCreatures);
        // Leave room for a second group half of the time.
        if (count > 1 && random.Next(2) == 0)
            count = Math.Max(1, count * 2 / 3);
        var groups = new List<EncounterGroup> { new(main, count) };
        var left = budget - main.Experience * count;
        var room = MaxCreatures - count;
        var extras = candidates.Where(m => m != main && m.Experience <= left && m.Experience < main.Experience).ToList();
        if (room > 0 && extras.Count > 0)
        {
            var second = extras[random.Next(extras.Count)];
            groups.Add(new EncounterGroup(second, Math.Clamp(left / second.Experience, 1, room)));
        }
        return new Encounter(groups, budget);
    }
}
