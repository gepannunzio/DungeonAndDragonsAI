using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;

namespace DndAi.Core.Combat;

/// <summary>
/// The Spanish of a creature's stat block, as Claude wrote it once: its name, type, attack names and traits, in the block's
/// order. Kept on the DM's PC (<see cref="CreatureTranslationStore"/>), so each creature is translated only once.
/// </summary>
public sealed record MonsterTranslation(string Name, string Kind, IReadOnlyList<string> Attacks, IReadOnlyList<MonsterTrait> Traits);

/// <summary>
/// What the app says in Spanish about a creature without asking anyone: the SRD names (translated once, shipped in
/// <c>Content/Bestiary/nombres-es.tsv</c>), the size and type, damage types and sections. The rest of the block (traits and
/// actions) comes from Claude (<see cref="CreatureTranslator"/>).
/// </summary>
public static class CreatureSpanish
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Names = new(LoadNames);

    private static IReadOnlyDictionary<string, string> LoadNames()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DndAi.Content.Bestiary.nombres-es.tsv");
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (stream is null)
            return names;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            var parts = line.Split('\t');
            if (parts.Length == 2 && parts[0].Trim().Length > 0 && parts[1].Trim().Length > 0)
                names[parts[0].Trim()] = parts[1].Trim();
        }
        return names;
    }

    /// <summary>The Spanish name of an SRD creature ("Goblin Warrior" is "Guerrero goblin"), or the name as it came.</summary>
    public static string Name(string english) => Names.Value.TryGetValue(english.Trim(), out var spanish) ? spanish : english;

    /// <summary>The app has the Spanish name of this SRD creature.</summary>
    public static bool Knows(string english) => Names.Value.ContainsKey(english.Trim());

    private static readonly (string English, string Spanish)[] Sizes =
    [
        ("Tiny", "diminut"), ("Small", "pequeñ"), ("Medium", "median"), ("Large", "grande"), ("Huge", "enorme"), ("Gargantuan", "gargantuesc"),
    ];

    // The type and whether it is feminine in Spanish (the size agrees with it).
    private static readonly (string English, string Spanish, bool Feminine)[] Types =
    [
        ("swarm of tiny beasts", "enjambre de bestias diminutas", false),
        ("aberration", "aberración", true), ("beast", "bestia", true), ("celestial", "celestial", false), ("construct", "constructo", false),
        ("dragon", "dragón", false), ("elemental", "elemental", false), ("fey", "feérico", false), ("fiend", "infernal", false),
        ("giant", "gigante", false), ("humanoid", "humanoide", false), ("monstrosity", "monstruosidad", true), ("ooze", "cieno", false),
        ("plant", "planta", true), ("undead", "muerto viviente", false),
    ];

    private static readonly Dictionary<string, string> Tags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["any race"] = "cualquier raza", ["goblinoid"] = "goblinoide", ["devil"] = "diablo", ["demon"] = "demonio",
        ["metallic"] = "metálico", ["chromatic"] = "cromático", ["dinosaur"] = "dinosaurio", ["titan"] = "titán", ["angel"] = "ángel",
        ["shapechanger"] = "cambiaformas", ["genie"] = "genio", ["wizard"] = "mago", ["human"] = "humano", ["elf"] = "elfo",
        ["dwarf"] = "enano", ["gnome"] = "gnomo", ["orc"] = "orco", ["kobold"] = "kobold", ["gnoll"] = "gnoll", ["merfolk"] = "tritón",
        ["lizardfolk"] = "hombre lagarto", ["sahuagin"] = "sahuagin", ["grimlock"] = "grimlock",
    };

    /// <summary>"Small Fey (Goblinoid)" is "Feérico pequeño (goblinoide)"; a type the app does not know stays as it came.</summary>
    public static string Kind(string english)
    {
        var text = english.Trim();
        string? tag = null;
        if (text.IndexOf('(') is >= 0 and var open)
        {
            tag = text[(open + 1)..].TrimEnd(')', ' ');
            text = text[..open].Trim();
        }
        var size = Sizes.FirstOrDefault(s => text.StartsWith(s.English + " ", StringComparison.OrdinalIgnoreCase));
        var rest = size.English is null ? text : text[(size.English.Length + 1)..].Trim();
        var type = Types.FirstOrDefault(t => string.Equals(t.English, rest, StringComparison.OrdinalIgnoreCase));
        if (type.English is null)
            return english;
        var adjective = size.Spanish switch
        {
            null => "",
            "grande" or "enorme" => " " + size.Spanish,
            _ => " " + size.Spanish + (type.Feminine ? "a" : "o"),
        };
        // "Enjambre mediano de bestias diminutas": the size goes with the swarm.
        var kind = type.English.StartsWith("swarm", StringComparison.Ordinal)
            ? "Enjambre" + adjective + " de bestias diminutas"
            : char.ToUpperInvariant(type.Spanish[0]) + type.Spanish[1..] + adjective;
        if (tag is { Length: > 0 })
            kind += $" ({string.Join(", ", tag.Split(',').Select(t => Tags.TryGetValue(t.Trim(), out var es) ? es : t.Trim()))})";
        return kind;
    }

    private static readonly Dictionary<string, string> DamageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["acid"] = "ácido", ["bludgeoning"] = "contundente", ["cold"] = "frío", ["fire"] = "fuego", ["force"] = "fuerza",
        ["lightning"] = "relámpago", ["necrotic"] = "necrótico", ["piercing"] = "perforante", ["poison"] = "veneno",
        ["psychic"] = "psíquico", ["radiant"] = "radiante", ["slashing"] = "cortante", ["thunder"] = "trueno",
    };

    /// <summary>"slashing" is "cortante"; a type the DM typed in Spanish stays as it is.</summary>
    public static string DamageType(string english) => DamageTypes.TryGetValue(english.Trim(), out var spanish) ? spanish : english;

    /// <summary>
    /// The creature as the DM reads it: the name, type and damage types in Spanish, and, with Claude's translation, the attack
    /// names and every trait. The rolls stay the same. A DM's own creature keeps the attack names the DM typed.
    /// </summary>
    public static Monster Show(Monster monster, MonsterTranslation? translation = null)
    {
        var attacks = monster.Attacks.Select((a, i) => a with
        {
            Name = !monster.IsCustom && translation is { } t && t.Attacks.Count == monster.Attacks.Count && t.Attacks[i].Trim().Length > 0 ? t.Attacks[i].Trim() : a.Name,
            DamageType = DamageType(a.DamageType),
        }).ToList();
        var traits = translation is { } tr && tr.Traits.Count == monster.Traits.Count
            ? monster.Traits.Select((x, i) => x with
            {
                Name = tr.Traits[i].Name.Trim().Length > 0 ? tr.Traits[i].Name.Trim() : x.Name,
                Text = tr.Traits[i].Text.Trim().Length > 0 ? tr.Traits[i].Text.Trim() : x.Text,
            }).ToList()
            : monster.Traits;
        var name = Name(monster.Name);
        if (name == monster.Name && translation is { Name.Length: > 0 } named && !monster.IsCustom)
            name = named.Name;
        return monster with
        {
            Name = name,
            Kind = translation is { Kind.Length: > 0 } k && Kind(monster.Kind) == monster.Kind ? k.Kind : Kind(monster.Kind),
            Attacks = attacks,
            Traits = traits,
        };
    }

    /// <summary>Whether the creature's block has anything left in English for Claude to translate.</summary>
    public static bool NeedsClaude(Monster monster) => monster.Traits.Count > 0 || (!monster.IsCustom && monster.Attacks.Count > 0);

    /// <summary>
    /// What a translation is kept under: the edition, the name and a hash of the English text, so a DM's version with other
    /// traits, or the SRD's block changing in an update, is translated again.
    /// </summary>
    public static string Key(Monster monster, RulesEdition edition)
    {
        var text = string.Join("\n", monster.Traits.Select(t => $"{t.Section}|{t.Name}|{t.Text}")) + "\n" + string.Join("\n", monster.Attacks.Select(a => a.Name));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
        return $"{edition}|{monster.Name}|{hash}";
    }
}

/// <summary>Claude's translations on the DM's PC, one JSON file; null folder keeps them in memory only (tests).</summary>
public sealed class CreatureTranslationStore(string? folder)
{
    public const string FileName = "criaturas-es.json";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly object _lock = new();
    private Dictionary<string, MonsterTranslation>? _known;

    /// <summary>%AppData%\DndAi\criaturas.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "criaturas");

    public static CreatureTranslationStore InMemory() => new(null);

    private Dictionary<string, MonsterTranslation> Known()
    {
        if (_known is not null)
            return _known;
        _known = [];
        if (folder is null)
            return _known;
        try
        {
            var path = Path.Combine(folder, FileName);
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, MonsterTranslation>>(File.ReadAllText(path), Json) is { } saved)
                _known = saved;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A broken file only costs translating again.
        }
        return _known;
    }

    public MonsterTranslation? Find(string key)
    {
        lock (_lock)
            return Known().TryGetValue(key, out var found) ? found : null;
    }

    public void Keep(string key, MonsterTranslation translation)
    {
        lock (_lock)
        {
            Known()[key] = translation;
            if (folder is null)
                return;
            try
            {
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, FileName);
                File.WriteAllText(path + ".part", JsonSerializer.Serialize(_known, Json));
                File.Move(path + ".part", path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Kept in memory for this session.
            }
        }
    }
}

/// <summary>
/// Asks Claude (the table's assistant, either engine) for the Spanish of a creature's block, once per creature: one at a time,
/// and a creature already being translated is not asked twice. The answer is checked against the block (same number of
/// traits and attacks) before it is kept.
/// </summary>
public sealed class CreatureTranslator(Func<AssistantRequest, CancellationToken, Task<string>> assistant, CreatureTranslationStore store, RulesEdition edition)
{
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly ConcurrentDictionary<string, Task<MonsterTranslation?>> _running = new();

    public MonsterTranslation? Known(Monster monster) => store.Find(CreatureSpanish.Key(monster, edition));

    public Task<MonsterTranslation?> TranslateAsync(Monster monster)
    {
        var key = CreatureSpanish.Key(monster, edition);
        if (store.Find(key) is { } known)
            return Task.FromResult<MonsterTranslation?>(known);
        var task = _running.GetOrAdd(key, _ => RunAsync(monster, key));
        // A call that ended before it was listed would stay listed, and a retry would get the same old answer.
        if (task.IsCompleted)
            _running.TryRemove(new KeyValuePair<string, Task<MonsterTranslation?>>(key, task));
        return task;
    }

    private async Task<MonsterTranslation?> RunAsync(Monster monster, string key)
    {
        await _one.WaitAsync();
        try
        {
            if (store.Find(key) is { } known)
                return known;
            var reply = await assistant(new AssistantRequest(AssistantTopic.Translate, "Traducí esta criatura.", edition, "", ForDm: true,
                Reference: Reference(monster)), CancellationToken.None);
            if (Read(reply, monster) is not { } translation)
                throw new DmModelException("Claude no devolvió la traducción completa.");
            store.Keep(key, translation);
            return translation;
        }
        finally
        {
            _one.Release();
            _running.TryRemove(key, out _);
        }
    }

    private sealed record Source(string Name, string Kind, IReadOnlyList<string> Attacks, IReadOnlyList<SourceTrait> Traits);

    private sealed record SourceTrait(string Name, string Text);

    /// <summary>The block as JSON for Claude: the same shape it must answer with.</summary>
    public static string Reference(Monster monster) => JsonSerializer.Serialize(new Source(monster.Name, monster.Kind,
        monster.Attacks.Select(a => a.Name).ToList(), monster.Traits.Select(t => new SourceTrait(t.Name, t.Text)).ToList()),
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    /// <summary>Claude's answer, read leniently (the first JSON object in it); null unless every trait and attack is there.</summary>
    public static MonsterTranslation? Read(string reply, Monster monster)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;
        try
        {
            var source = JsonSerializer.Deserialize<Source>(reply[start..(end + 1)], new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (source is null || (source.Traits?.Count ?? 0) != monster.Traits.Count || (source.Attacks?.Count ?? 0) != monster.Attacks.Count)
                return null;
            static string Cut(string? text, int max) => (text ?? "").Trim() is var t && t.Length > max ? t[..max] : t;
            return new MonsterTranslation(Cut(source.Name, 80), Cut(source.Kind, 120), source.Attacks!.Select(a => Cut(a, 80)).ToList(),
                monster.Traits.Select((t, i) => t with { Name = Cut(source.Traits![i].Name, 120), Text = Cut(source.Traits[i].Text, 6000) }).ToList());
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
