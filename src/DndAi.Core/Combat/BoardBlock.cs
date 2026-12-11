using System.Text.Json;
using System.Text.RegularExpressions;

namespace DndAi.Core.Combat;

/// <summary>What one DM reply says about the board: nothing, a new state, or that combat ended.</summary>
public sealed record BoardUpdate(BoardState? State, bool Ended)
{
    public static readonly BoardUpdate End = new(null, true);
}

/// <summary>
/// The DM describes combat in a fenced <c>```board</c> block of JSON at the end of a reply. The block is
/// taken out of the narration the player sees and turned into a <see cref="BoardState"/>.
/// </summary>
public static partial class BoardBlock
{
    [GeneratedRegex(@"```[ \t]*board[ \t]*\r?\n(?<json>.*?)\r?\n?```[ \t]*", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    /// <summary>Splits a DM reply into the narration and the last board update in it.</summary>
    /// <param name="previous">The board before this reply; a block without a map keeps its map.</param>
    public static (string Narration, BoardUpdate? Update) Extract(string text, BoardState? previous)
    {
        BoardUpdate? update = null;
        // Windows line endings would leave extra blank lines once the block is gone.
        var narration = Fence().Replace(text.Replace("\r\n", "\n"), match =>
        {
            update = Parse(match.Groups["json"].Value, previous) ?? update;
            return "";
        });
        return (Regex.Replace(narration, @"\n{3,}", "\n\n").Trim(), update);
    }

    /// <summary>Reads one block. Returns null when it is not usable, so a bad block never breaks the chat.</summary>
    public static BoardUpdate? Parse(string json, BoardState? previous)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            if (root.TryGetProperty("end", out var end) && end.ValueKind == JsonValueKind.True)
                return BoardUpdate.End;

            var state = previous ?? new BoardState();
            if (root.TryGetProperty("map", out var map) && map.ValueKind == JsonValueKind.Object)
                state = ReadMap(map, state);
            // A picture under the map: only a picture file's name (the app's own), kept from the board before when not given.
            if (root.TryGetProperty("background", out var background))
            {
                state = state with
                {
                    Background = background.ValueKind == JsonValueKind.String && Images.ImageFiles.FileName().IsMatch(background.GetString()!)
                        ? background.GetString()
                        : null,
                };
            }
            // The squares a DM covered with fog, as ranges like the terrain's; kept from the board before when not given.
            if (root.TryGetProperty("fog", out var fog))
            {
                var board = state;
                state = state with
                {
                    Fog = fog.ValueKind == JsonValueKind.Array
                        ? fog.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).SelectMany(e => Squares(e.GetString()!))
                            .Where(board.Contains).ToHashSet()
                        : new HashSet<GridPos>(),
                };
            }

            // The scene's light and weather: kept from the board before when not given; a word it does not know changes nothing.
            if (root.TryGetProperty("light", out var light))
            {
                if (light.ValueKind == JsonValueKind.Null)
                    state = state with { Light = BoardLight.Day };
                else if (light.ValueKind == JsonValueKind.String && BoardAtmosphere.ReadLight(light.GetString()) is { } lit)
                    state = state with { Light = lit };
            }
            if (root.TryGetProperty("weather", out var weather))
            {
                if (weather.ValueKind == JsonValueKind.Null)
                    state = state with { Weather = BoardWeather.None };
                else if (weather.ValueKind == JsonValueKind.String && BoardAtmosphere.ReadWeather(weather.GetString()) is { } sky)
                    state = state with { Weather = sky };
            }

            var tokens = new List<BoardToken>();
            if (root.TryGetProperty("tokens", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in list.EnumerateArray())
                {
                    if (ReadToken(item, state) is { } token && tokens.All(t => t.Id != token.Id))
                        tokens.Add(token);
                }
            }
            else if (previous is not null)
            {
                tokens.AddRange(previous.Tokens);
            }

            return new BoardUpdate(state with
            {
                Tokens = tokens,
                Round = Int(root, "round") is { } round && round > 0 ? round : state.Round,
                Turn = Str(root, "turn") is { Length: > 0 } turn ? Slug(turn) : null,
                AwaitingRoll = root.TryGetProperty("awaiting_roll", out var waiting) && waiting.ValueKind == JsonValueKind.True,
            }, false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static BoardState ReadMap(JsonElement map, BoardState state)
    {
        var width = Math.Clamp(Int(map, "width") ?? state.Width, 1, GridPos.MaxSize);
        var height = Math.Clamp(Int(map, "height") ?? state.Height, 1, GridPos.MaxSize);
        var terrain = new Dictionary<GridPos, TerrainKind>();
        if (map.TryGetProperty("terrain", out var areas) && areas.ValueKind == JsonValueKind.Array)
        {
            foreach (var area in areas.EnumerateArray())
            {
                if (!Enum.TryParse<TerrainKind>(Str(area, "kind"), ignoreCase: true, out var kind) || Str(area, "area") is not { } range)
                    continue;
                foreach (var pos in Squares(range))
                {
                    if (pos.Col < width && pos.Row < height)
                        terrain[pos] = kind;
                }
            }
        }
        // A map of another size is another place: the picture and the fog of the old one do not fit it.
        var resized = width != state.Width || height != state.Height;
        return state with
        {
            Width = width, Height = height, Terrain = terrain, Background = resized ? null : state.Background,
            Fog = resized ? new HashSet<GridPos>() : state.Fog,
        };
    }

    /// <summary>"C4" is one square; "A1:L1" is the rectangle between two corners.</summary>
    internal static IEnumerable<GridPos> Squares(string range)
    {
        var parts = range.Split(':');
        if (parts.Length is < 1 or > 2 || !GridPos.TryParse(parts[0], out var a))
            yield break;
        var b = a;
        if (parts.Length == 2 && !GridPos.TryParse(parts[1], out b))
            yield break;
        for (var col = Math.Min(a.Col, b.Col); col <= Math.Max(a.Col, b.Col); col++)
        {
            for (var row = Math.Min(a.Row, b.Row); row <= Math.Max(a.Row, b.Row); row++)
                yield return new GridPos(col, row);
        }
    }

    private static BoardToken? ReadToken(JsonElement item, BoardState state)
    {
        var name = Str(item, "name");
        if (string.IsNullOrWhiteSpace(name) || !GridPos.TryParse(Str(item, "pos"), out var pos) || !state.Contains(pos))
            return null;
        var conditions = item.TryGetProperty("conditions", out var c) && c.ValueKind == JsonValueKind.Array
            ? c.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList()
            : [];
        return new BoardToken
        {
            Id = Slug(Str(item, "id") is { Length: > 0 } id ? id : name),
            Name = name.Trim(),
            Side = Enum.TryParse<TokenSide>(Str(item, "side"), ignoreCase: true, out var side) ? side : TokenSide.Enemy,
            Pos = pos,
            HitPoints = Int(item, "hp"),
            MaxHitPoints = Int(item, "max_hp"),
            ArmorClass = Int(item, "ac"),
            Initiative = Int(item, "initiative"),
            Speed = Int(item, "speed"),
            Conditions = conditions,
            Moved = Math.Max(0, Int(item, "moved") ?? 0),
            Creature = Str(item, "creature") is { Length: > 0 and <= 80 } creature ? creature : null,
            Size = Int(item, "size") ?? 1,
        };
    }

    /// <summary>A board as a block's JSON, which <see cref="Parse"/> reads back the same; null for no combat.</summary>
    public static string? Write(BoardState? state)
    {
        if (state is null)
            return null;
        var terrain = state.Terrain.Where(t => t.Value != TerrainKind.Open).OrderBy(t => t.Key.Row).ThenBy(t => t.Key.Col)
            .Select(t => new Dictionary<string, object> { ["kind"] = t.Value.ToString().ToLowerInvariant(), ["area"] = t.Key.ToString() });
        var tokens = state.Tokens.Select(t =>
        {
            var token = new Dictionary<string, object> { ["id"] = t.Id, ["name"] = t.Name, ["side"] = t.Side.ToString().ToLowerInvariant(), ["pos"] = t.Pos.ToString() };
            if (t.HitPoints is { } hp)
                token["hp"] = hp;
            if (t.MaxHitPoints is { } max)
                token["max_hp"] = max;
            if (t.ArmorClass is { } ac)
                token["ac"] = ac;
            if (t.Initiative is { } init)
                token["initiative"] = init;
            if (t.Speed is { } speed)
                token["speed"] = speed;
            if (t.Conditions.Count > 0)
                token["conditions"] = t.Conditions;
            if (t.Moved > 0)
                token["moved"] = t.Moved;
            if (t.Creature is { } creature)
                token["creature"] = creature;
            if (t.Size > 1)
                token["size"] = t.Size;
            return token;
        });
        var root = new Dictionary<string, object>
        {
            ["map"] = new Dictionary<string, object> { ["width"] = state.Width, ["height"] = state.Height, ["terrain"] = terrain },
            ["tokens"] = tokens,
            ["round"] = state.Round,
        };
        if (state.Turn is { } turn)
            root["turn"] = turn;
        if (state.Background is { } background)
            root["background"] = background;
        if (state.Fog.Count > 0)
            root["fog"] = Ranges(state.Fog);
        if (state.Light != BoardLight.Day)
            root["light"] = BoardAtmosphere.Id(state.Light);
        if (state.Weather != BoardWeather.None)
            root["weather"] = BoardAtmosphere.Id(state.Weather);
        return JsonSerializer.Serialize(root);
    }

    /// <summary>Squares written as runs along each row ("A1:C1", "E1"), top to bottom, the way <see cref="Squares"/> reads them.</summary>
    internal static List<string> Ranges(IEnumerable<GridPos> squares)
    {
        var ranges = new List<string>();
        foreach (var row in squares.Distinct().GroupBy(p => p.Row).OrderBy(g => g.Key))
        {
            var cols = row.Select(p => p.Col).Order().ToList();
            for (var i = 0; i < cols.Count;)
            {
                var j = i;
                while (j + 1 < cols.Count && cols[j + 1] == cols[j] + 1)
                    j++;
                var first = new GridPos(cols[i], row.Key);
                ranges.Add(j == i ? first.ToString() : $"{first}:{new GridPos(cols[j], row.Key)}");
                i = j + 1;
            }
        }
        return ranges;
    }

    internal static string Slug(string text) => text.Trim().ToLowerInvariant();

    /// <summary>Whether a token is a given character: same name, or the id the DM gave from that name.</summary>
    public static bool IsFor(BoardToken token, string character) =>
        string.Equals(token.Name, character, StringComparison.OrdinalIgnoreCase) || token.Id == Slug(character);

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
}
