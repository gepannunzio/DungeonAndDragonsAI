using System.Text.Json;
using System.Text.RegularExpressions;
using DndAi.Core.Characters;

namespace DndAi.Core.Speech;

public enum VoiceGender
{
    Unknown,
    Female,
    Male,
}

/// <summary>
/// The DM's ```voices block: whether each character who speaks has a woman's or a man's voice, so the app gives them a
/// natural voice that fits (Content/Prompts/dm-story.md). The chat strips it; the cast is rebuilt by replaying the transcript.
/// </summary>
public static partial class VoicesBlock
{
    [GeneratedRegex(@"```[ \t]*voices[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    public static (string Narration, IReadOnlyDictionary<string, VoiceGender> Voices) Extract(string text)
    {
        var voices = new Dictionary<string, VoiceGender>(StringComparer.OrdinalIgnoreCase);
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            foreach (var (name, gender) in Parse(match.Groups["json"].Value))
                voices[name] = gender;
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), voices);
    }

    public static IReadOnlyDictionary<string, VoiceGender> Parse(string json)
    {
        var voices = new Dictionary<string, VoiceGender>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return voices;
            foreach (var property in doc.RootElement.EnumerateObject().Take(30))
            {
                var name = property.Name.Trim();
                if (name.Length is 0 or > Dialogue.MaxName || property.Value.ValueKind != JsonValueKind.String)
                    continue;
                var gender = Gender(property.Value.GetString());
                if (gender != VoiceGender.Unknown)
                    voices[name] = gender;
            }
        }
        catch (JsonException)
        {
        }
        return voices;
    }

    public static VoiceGender Gender(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        "female" or "f" or "woman" or "mujer" or "femenina" or "femenino" => VoiceGender.Female,
        "male" or "m" or "man" or "hombre" or "masculina" or "masculino" => VoiceGender.Male,
        _ => VoiceGender.Unknown,
    };
}

/// <summary>Who says a paragraph: one that starts with a name in bold and a colon ("**Mara:** —¿Otra vez vos?") is that character's.</summary>
public static partial class Dialogue
{
    public const int MaxName = 40;

    [GeneratedRegex(@"^[ \t]*\*\*(?<name>[^*\n]{1,40}?)[ \t]*(?::\*\*|\*\*[ \t]*:)[ \t]*")]
    private static partial Regex Label();

    /// <summary>The speaker named at the start of a line, and the line without the name; null speaker for narration.</summary>
    public static (string? Speaker, string Text) Split(string line)
    {
        var match = Label().Match(line);
        if (!match.Success)
            return (null, line);
        var name = match.Groups["name"].Value.Trim();
        return name.Length == 0 ? (null, line) : (name, line[match.Length..]);
    }

    /// <summary>
    /// A paragraph in the parts that are said with one voice each: the narration, and each line that starts with a speaker's
    /// name with the lines that follow it.
    /// </summary>
    public static IReadOnlyList<(string? Speaker, string Text)> Parts(string paragraph)
    {
        var parts = new List<(string? Speaker, List<string> Lines)>();
        foreach (var line in paragraph.Replace("\r\n", "\n").Split('\n'))
        {
            var (speaker, text) = Split(line);
            if (speaker is not null || parts.Count == 0)
                parts.Add((speaker, [text]));
            else
                parts[^1].Lines.Add(text);
        }
        return parts.Select(p => (p.Speaker, string.Join("\n", p.Lines).Trim())).Where(p => p.Item2.Length > 0).ToList();
    }

    /// <summary>The speakers a reply names, in the order they first speak.</summary>
    public static IEnumerable<string> Speakers(string narration) =>
        narration.Replace("\r\n", "\n").Split('\n').Select(l => Split(l).Speaker).OfType<string>();
}

/// <summary>
/// Who speaks with which natural voice: each character who talks in the DM's replies gets one of the ten Supertonic voices,
/// of the gender the DM said (or guessed from the name), never the narrator's, and the same one all along. The first
/// characters of each gender get different voices; the order they first spoke in decides (what the DM said of their voices
/// does not change it), so a campaign opened again sounds the same. Only natural voices: with a basic narrator voice
/// everything is read by the narrator.
/// </summary>
public sealed class VoiceCast
{
    /// <summary>Women's and men's voices, in the order new characters take them (the narrator's own is skipped).</summary>
    private static readonly string[] Women = ["F3", "F1", "F5", "F4", "F2"];

    private static readonly string[] Men = ["M4", "M1", "M3", "M5", "M2"];

    private const string Prefix = "supertonic:";

    private readonly List<string> _order = [];
    private readonly HashSet<string> _met = [];
    private readonly Dictionary<string, string> _names = new();
    private readonly Dictionary<string, VoiceGender> _genders = new();
    private readonly object _gate = new();

    /// <summary>What the DM said of each voice, by the name it used, for the joined players' apps.</summary>
    public IReadOnlyDictionary<string, VoiceGender> Genders
    {
        get
        {
            var genders = new Dictionary<string, VoiceGender>(StringComparer.OrdinalIgnoreCase);
            lock (_gate)
            {
                foreach (var (key, gender) in _genders)
                    genders[_names[key]] = gender;
            }
            return genders;
        }
    }

    /// <summary>A voices block, or the host's list: who has a woman's or a man's voice.</summary>
    public void Hint(IReadOnlyDictionary<string, VoiceGender>? voices)
    {
        if (voices is null)
            return;
        lock (_gate)
        {
            foreach (var (name, gender) in voices)
            {
                if (gender == VoiceGender.Unknown || name.Trim().Length == 0)
                    continue;
                var key = Key(name);
                _names.TryAdd(key, name.Trim());
                _genders[key] = gender;
            }
        }
    }

    /// <summary>The characters who speak in a reply, in order, so the first to speak take the first voices.</summary>
    public void Learn(string narration)
    {
        lock (_gate)
        {
            foreach (var speaker in Dialogue.Speakers(narration))
                Meet(speaker);
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _order.Clear();
            _met.Clear();
            _names.Clear();
            _genders.Clear();
        }
    }

    /// <summary>The voice id for a character's lines, or null for the narrator's (a basic narrator voice, or no name).</summary>
    public string? VoiceFor(string speaker, string? narratorVoice)
    {
        if (narratorVoice is null || !narratorVoice.StartsWith(Prefix, StringComparison.Ordinal) || speaker.Trim().Length == 0)
            return null;
        var narrator = narratorVoice[Prefix.Length..];
        lock (_gate)
        {
            var key = Meet(speaker);
            var gender = GenderOf(key);
            var pool = (gender == VoiceGender.Female ? Women : Men).Where(v => v != narrator).ToArray();
            var place = _order.Where(k => GenderOf(k) == gender).ToList().IndexOf(key);
            return Prefix + pool[place % pool.Length];
        }
    }

    /// <summary>A character who speaks: the first time, they take the next place in the order.</summary>
    private string Meet(string name)
    {
        var key = Key(name);
        _names.TryAdd(key, name.Trim());
        if (_met.Add(key))
            _order.Add(key);
        return key;
    }

    private static string Key(string name) => Weapons.Normalize(name.Trim());

    private VoiceGender GenderOf(string key) =>
        _genders.TryGetValue(key, out var gender) ? gender : Guess(_names[key]);

    /// <summary>Without a word from the DM: a first name ending in "a" sounds like a woman's in Spanish (Mara, Lira), else a man's.</summary>
    public static VoiceGender Guess(string name)
    {
        var first = Weapons.Normalize(name.Trim()).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        var letters = new string(first.Where(char.IsLetter).ToArray());
        return letters.EndsWith('a') ? VoiceGender.Female : VoiceGender.Male;
    }
}
