using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DndAi.Core.Campaigns;
using DndAi.Core.Dm;

namespace DndAi.Core.Characters;

/// <summary>A spell's card in Spanish, as Claude translated it once: the four header lines and the text.</summary>
public sealed record SpellTranslation(string CastingTime, string Range, string Components, string Duration, string Text);

/// <summary>Claude's translations of spells on this PC, one JSON file; null folder keeps them in memory only (tests).</summary>
public sealed class SpellTranslationStore(string? folder)
{
    public const string FileName = "conjuros-es.json";

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly object _lock = new();
    private Dictionary<string, SpellTranslation>? _known;

    /// <summary>%AppData%\DndAi\conjuros.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DndAi", "conjuros");

    public static SpellTranslationStore InMemory() => new(null);

    private Dictionary<string, SpellTranslation> Known()
    {
        if (_known is not null)
            return _known;
        _known = [];
        if (folder is null)
            return _known;
        try
        {
            var path = Path.Combine(folder, FileName);
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, SpellTranslation>>(File.ReadAllText(path), Json) is { } saved)
                _known = saved;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A broken file only costs translating again.
        }
        return _known;
    }

    public SpellTranslation? Find(string key)
    {
        lock (_lock)
            return Known().TryGetValue(key, out var found) ? found : null;
    }

    public void Keep(string key, SpellTranslation translation)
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
/// Asks Claude (the table's assistant, either engine) for a spell's card in Spanish, once per spell and edition: one at a
/// time, and a spell already being translated is not asked twice. The answer is checked (every field there, every die of the
/// English text kept) before it is kept.
/// </summary>
public sealed partial class SpellTranslator(Func<AssistantRequest, CancellationToken, Task<string>> assistant, SpellTranslationStore store)
{
    public const int MaxText = 8000;

    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly ConcurrentDictionary<string, Task<SpellTranslation?>> _running = new();

    /// <summary>The spell's edition, name and a hash of its English, so a changed text is translated again.</summary>
    public static string Key(SpellText spell, RulesEdition edition)
    {
        var text = string.Join("\n", spell.CastingTime, spell.Range, spell.Components, spell.Duration, spell.Description);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
        return $"{edition}|{spell.Name}|{hash}";
    }

    public SpellTranslation? Known(SpellText spell, RulesEdition edition) => store.Find(Key(spell, edition));

    public Task<SpellTranslation?> TranslateAsync(SpellText spell, RulesEdition edition)
    {
        var key = Key(spell, edition);
        if (store.Find(key) is { } known)
            return Task.FromResult<SpellTranslation?>(known);
        var task = _running.GetOrAdd(key, _ => RunAsync(spell, edition, key));
        // A call that ended before it was listed would stay listed, and a retry would get the same old answer.
        if (task.IsCompleted)
            _running.TryRemove(new KeyValuePair<string, Task<SpellTranslation?>>(key, task));
        return task;
    }

    private async Task<SpellTranslation?> RunAsync(SpellText spell, RulesEdition edition, string key)
    {
        await _one.WaitAsync();
        try
        {
            if (store.Find(key) is { } known)
                return known;
            var reply = await assistant(new AssistantRequest(AssistantTopic.TranslateSpell, "Traducí este conjuro.", edition, "", ForDm: false,
                Reference: Reference(spell)), CancellationToken.None);
            if (Read(reply, spell) is not { } translation)
                throw new DmModelException("Claude no devolvió el conjuro completo.");
            store.Keep(key, translation);
            return translation;
        }
        finally
        {
            _one.Release();
            _running.TryRemove(key, out _);
        }
    }

    private sealed record Source(string? Name, string? CastingTime, string? Range, string? Components, string? Duration, string? Text);

    private static readonly JsonSerializerOptions Camel = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>The spell as JSON for Claude: the same shape it must answer with (without the name).</summary>
    public static string Reference(SpellText spell) =>
        JsonSerializer.Serialize(new Source(spell.Name, spell.CastingTime, spell.Range, spell.Components, spell.Duration, spell.Description), Camel);

    [GeneratedRegex(@"\b\d+d\d+\b")]
    private static partial Regex Dice();

    /// <summary>Claude's answer, read leniently (the first JSON object in it); null unless every field is there and every die kept.</summary>
    public static SpellTranslation? Read(string reply, SpellText spell)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
            return null;
        try
        {
            var source = JsonSerializer.Deserialize<Source>(reply[start..(end + 1)], Camel);
            if (source is null || new[] { source.CastingTime, source.Range, source.Duration, source.Text }.Any(string.IsNullOrWhiteSpace))
                return null;
            var text = source.Text!.Replace("\r\n", "\n").Trim();
            // Every die of the English text must still be there (a damage, a healing): a translation that lost one is not kept.
            var wanted = Dice().Matches(spell.Description).Select(m => m.Value).ToHashSet();
            if (!wanted.IsSubsetOf(Dice().Matches(text).Select(m => m.Value)))
                return null;
            static string Cut(string? value, int max) => (value ?? "").Trim() is var t && t.Length > max ? t[..max] : t;
            return new SpellTranslation(Cut(source.CastingTime, 300), Cut(source.Range, 120), Cut(source.Components, 400), Cut(source.Duration, 120),
                Cut(text, MaxText));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
