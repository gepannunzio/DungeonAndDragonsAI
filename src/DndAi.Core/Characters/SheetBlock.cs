using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Characters;

/// <summary>
/// What one DM reply changes on a party member's sheet. Every value is the new total; a null leaves it as it was.
/// Items are the exception: they are added to or taken from the equipment text.
/// </summary>
public sealed record SheetChange(string Name)
{
    public int? HitPoints { get; init; }

    public int? TemporaryHitPoints { get; init; }

    public int? HitDiceUsed { get; init; }

    public int? DeathSaveSuccesses { get; init; }

    public int? DeathSaveFailures { get; init; }

    public bool? Inspiration { get; init; }

    public int? Experience { get; init; }

    public int? Copper { get; init; }

    public int? Silver { get; init; }

    public int? Electrum { get; init; }

    public int? Gold { get; init; }

    public int? Platinum { get; init; }

    public IReadOnlyList<string> AddItems { get; init; } = [];

    public IReadOnlyList<string> RemoveItems { get; init; } = [];

    /// <summary>The character after this change, kept inside what the rules allow (no more hit points than the maximum, three death saves...).</summary>
    public Character ApplyTo(Character character)
    {
        var hp = HitPoints is { } h ? Math.Clamp(h, 0, character.MaxHitPoints) : character.HitPoints;
        // Death saves only count at 0 hit points; regaining any brings a dying character back and they start over.
        var revived = hp > 0;
        var coins = character.Coins;
        var equipment = character.Equipment;
        foreach (var item in RemoveItems)
            equipment = Items.Remove(equipment, item);
        foreach (var item in AddItems)
            equipment = Items.Add(equipment, item);
        return character with
        {
            CurrentHitPoints = hp == character.MaxHitPoints ? null : hp,
            TemporaryHitPoints = Math.Max(0, TemporaryHitPoints ?? character.TemporaryHitPoints),
            HitDiceUsed = Math.Clamp(HitDiceUsed ?? character.HitDiceUsed, 0, character.Level),
            DeathSaveSuccesses = revived ? 0 : Math.Clamp(DeathSaveSuccesses ?? character.DeathSaveSuccesses, 0, 3),
            DeathSaveFailures = revived ? 0 : Math.Clamp(DeathSaveFailures ?? character.DeathSaveFailures, 0, 3),
            Inspiration = Inspiration ?? character.Inspiration,
            Experience = Math.Max(0, Experience ?? character.Experience),
            Coins = new Coins(
                Math.Max(0, Copper ?? coins.Copper),
                Math.Max(0, Silver ?? coins.Silver),
                Math.Max(0, Electrum ?? coins.Electrum),
                Math.Max(0, Gold ?? coins.Gold),
                Math.Max(0, Platinum ?? coins.Platinum)),
            Equipment = equipment,
        };
    }

    /// <summary>What changed, for the table's log: "PV 12 → 8 · PX 300 → 450 · + Cuerda · − Antorcha". Empty when nothing did.</summary>
    public static string Describe(Character before, Character after)
    {
        var parts = new List<string>();
        void Compare<T>(string label, T a, T b)
        {
            if (!EqualityComparer<T>.Default.Equals(a, b))
                parts.Add($"{label} {a} → {b}");
        }
        Compare("PV", before.HitPoints, after.HitPoints);
        Compare("PV temporales", before.TemporaryHitPoints, after.TemporaryHitPoints);
        Compare("dados de golpe usados", before.HitDiceUsed, after.HitDiceUsed);
        Compare("éxitos de muerte", before.DeathSaveSuccesses, after.DeathSaveSuccesses);
        Compare("fallos de muerte", before.DeathSaveFailures, after.DeathSaveFailures);
        if (before.Inspiration != after.Inspiration)
            parts.Add(after.Inspiration ? "gana inspiración" : "usa la inspiración");
        Compare("PX", before.Experience, after.Experience);
        Compare("pc", before.Coins.Copper, after.Coins.Copper);
        Compare("pp", before.Coins.Silver, after.Coins.Silver);
        Compare("pe", before.Coins.Electrum, after.Coins.Electrum);
        Compare("po", before.Coins.Gold, after.Coins.Gold);
        Compare("ppt", before.Coins.Platinum, after.Coins.Platinum);
        if (before.Equipment != after.Equipment)
        {
            var had = Items.Split(before.Equipment);
            var has = Items.Split(after.Equipment);
            parts.AddRange(has.Except(had, StringComparer.OrdinalIgnoreCase).Select(i => "+ " + i));
            parts.AddRange(had.Except(has, StringComparer.OrdinalIgnoreCase).Select(i => "− " + i));
        }
        return string.Join(" · ", parts);
    }
}

/// <summary>
/// The DM changes the party's sheets with a fenced <c>```sheet</c> block of JSON at the end of a reply. Players cannot
/// edit their sheets, so the sheet always says what happened in the game. The block is taken out of the narration.
/// </summary>
public static partial class SheetBlock
{
    [GeneratedRegex(@"```[ \t]*sheet[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the sheet changes in it, in order.</summary>
    public static (string Narration, IReadOnlyList<SheetChange> Changes) Extract(string text)
    {
        var changes = new List<SheetChange>();
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            changes.AddRange(Parse(match.Groups["json"].Value));
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), changes);
    }

    /// <summary>Reads one block. A bad block gives no changes, so it never breaks the chat.</summary>
    public static IReadOnlyList<SheetChange> Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            IEnumerable<JsonElement> items = root.ValueKind switch
            {
                JsonValueKind.Array => root.EnumerateArray().ToList(),
                JsonValueKind.Object when root.TryGetProperty("characters", out var list) && list.ValueKind == JsonValueKind.Array => list.EnumerateArray().ToList(),
                JsonValueKind.Object => [root],
                _ => [],
            };
            return items.Select(Read).OfType<SheetChange>().ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static SheetChange? Read(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || Str(item, "name") is not { Length: > 0 } name || string.IsNullOrWhiteSpace(name))
            return null;
        var deaths = item.TryGetProperty("death_saves", out var d) && d.ValueKind == JsonValueKind.Object ? d : default;
        var coins = item.TryGetProperty("coins", out var c) && c.ValueKind == JsonValueKind.Object ? c : default;
        return new SheetChange(name.Trim())
        {
            HitPoints = Int(item, "hp"),
            TemporaryHitPoints = Int(item, "temp_hp"),
            HitDiceUsed = Int(item, "hit_dice_used"),
            DeathSaveSuccesses = Int(deaths, "successes"),
            DeathSaveFailures = Int(deaths, "failures"),
            Inspiration = item.TryGetProperty("inspiration", out var i) && i.ValueKind is JsonValueKind.True or JsonValueKind.False ? i.GetBoolean() : null,
            Experience = Int(item, "xp"),
            Copper = Int(coins, "cp"),
            Silver = Int(coins, "sp"),
            Electrum = Int(coins, "ep"),
            Gold = Int(coins, "gp"),
            Platinum = Int(coins, "pp"),
            AddItems = Strings(item, "add_items"),
            RemoveItems = Strings(item, "remove_items"),
        };
    }

    /// <summary>
    /// The sheets as the app shows them, sent to the DM with each player message, so a change the DM forgot to write
    /// can be fixed with a block. Null without a party.
    /// </summary>
    /// <param name="hasPortrait">Whether the app has a portrait of the character; those without one are marked, so the DM gives them one.</param>
    public static string? StatusNote(IReadOnlyList<Character> party, Func<Character, bool>? hasPortrait = null)
    {
        if (party.Count == 0)
            return null;
        var lines = party.Select(c =>
        {
            var coins = c.Coins;
            var hitDie = Srd5e.ClassById(c.Class)?.HitDie ?? 8;
            return $"- {c.Name}: hp {c.HitPoints}/{c.MaxHitPoints}, temp_hp {c.TemporaryHitPoints}, hit_dice_used {c.HitDiceUsed} of {c.Level}d{hitDie}, "
                + $"death_saves {c.DeathSaveSuccesses} successes / {c.DeathSaveFailures} failures, inspiration {(c.Inspiration ? "yes" : "no")}, xp {c.Experience}, "
                + $"coins {coins.Copper} cp {coins.Silver} sp {coins.Electrum} ep {coins.Gold} gp {coins.Platinum} pp. "
                + $"Equipment: {(string.IsNullOrWhiteSpace(c.Equipment) ? "none" : c.Equipment.Replace("\n", ", ").Trim())}"
                + (c.Spells.Count > 0 ? $" | spells: {SrdSpells.DmText(c.Spells)}" : "")
                + (hasPortrait is not null && !hasPortrait(c) ? " | portrait: none" : "");
        });
        return "[App note, not written by the player: the party's sheets as the players see them now. "
            + "If they do not match what happened in the game, correct them with a sheet block.]\n" + string.Join("\n", lines);
    }

    /// <summary>Whether a block's name means this character: the full name, or the first name ("Bram" for "Bram Hierro").</summary>
    public static bool IsFor(SheetChange change, Character character)
    {
        var name = Weapons.Normalize(change.Name.Trim());
        var full = Weapons.Normalize(character.Name.Trim());
        return name == full || full.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() == name;
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;

    private static IReadOnlyList<string> Strings(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!.Trim()).Where(x => x.Length > 0).ToList()
            : [];
}

/// <summary>Adds and removes items in the free-text equipment list ("Cota de malla, espada larga, 10 antorchas").</summary>
internal static class Items
{
    private static readonly char[] Separators = [',', ';', '\n'];

    public static List<string> Split(string equipment) =>
        equipment.Split(Separators).Select(p => p.Trim().TrimEnd('.')).Where(p => p.Length > 0).ToList();

    public static string Add(string equipment, string item)
    {
        if (string.IsNullOrWhiteSpace(equipment))
            return item;
        return equipment.Contains('\n') ? equipment.TrimEnd() + "\n" + item : equipment.TrimEnd().TrimEnd('.', ',') + ", " + item;
    }

    /// <summary>Takes out the first entry that is or mentions the item. The text is left alone when nothing matches.</summary>
    public static string Remove(string equipment, string item)
    {
        var wanted = Weapons.Normalize(item).TrimEnd('s');
        var parts = equipment.Split(Separators).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var index = parts.FindIndex(p => Weapons.Normalize(p).TrimEnd('.').Contains(wanted, StringComparison.Ordinal));
        if (index < 0 || wanted.Length == 0)
            return equipment;
        parts.RemoveAt(index);
        return string.Join(equipment.Contains('\n') ? "\n" : ", ", parts);
    }
}
