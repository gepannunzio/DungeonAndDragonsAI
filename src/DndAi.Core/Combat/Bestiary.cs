using System.Globalization;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Rules;

namespace DndAi.Core.Combat;

/// <summary>A creature of the SRD, with what the board needs: armor class, hit points, speed, initiative bonus, challenge and XP.</summary>
public sealed record Monster(string Name, string Kind, int ArmorClass, int HitPoints, string HitDice, int Speed, int Initiative, string Challenge, int Experience)
{
    /// <summary>"Goblin Warrior · VD 1/4 · 50 PX".</summary>
    public string Label => $"{Name} · VD {Challenge} · {Experience:N0} PX";

    /// <summary>"Small Fey (Goblinoid) · CA 15 · 10 PV · 30 pies".</summary>
    public string Details => $"{Kind} · CA {ArmorClass} · {HitPoints} PV · {Speed} pies";

    public override string ToString() => Label;
}

/// <summary>A group of the same creature in an encounter.</summary>
public sealed record EncounterGroup(Monster Monster, int Count)
{
    public int Experience => Monster.Experience * Count;

    public override string ToString() => $"{Count} × {Monster.Name}";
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
                int.Parse(cr.Groups["xp"].Value.Replace(",", ""), CultureInfo.InvariantCulture)));
        }
        return monsters;
    }

    private static int Signed(string value) => int.Parse(value.Replace('−', '-'), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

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
