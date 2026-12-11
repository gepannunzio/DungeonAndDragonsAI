using System.Text.Json;
using DndAi.Core.Lobby;

namespace DndAi.Core.Story;

/// <summary>Where a place is on the region map: from 0 to 100, left to right and top to bottom.</summary>
public sealed record RegionPin(double X, double Y)
{
    public static RegionPin At(double x, double y) => new(Math.Round(Math.Clamp(x, 0, 100), 1), Math.Round(Math.Clamp(y, 0, 100), 1));

    /// <summary>A journal place's <c>"map"</c>: <c>[x, y]</c> or <c>{"x": …, "y": …}</c>; null when it has none or it does not read.</summary>
    internal static RegionPin? Read(JsonElement item)
    {
        if (!item.TryGetProperty("map", out var map))
            return null;
        static double? Number(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var v) && double.IsFinite(v) ? v : null;
        var (x, y) = map.ValueKind switch
        {
            JsonValueKind.Array when map.GetArrayLength() == 2 => (Number(map[0]), Number(map[1])),
            JsonValueKind.Object when map.TryGetProperty("x", out var ox) && map.TryGetProperty("y", out var oy) => (Number(ox), Number(oy)),
            _ => (null, null),
        };
        return x is { } px && y is { } py ? At(px, py) : null;
    }
}

/// <summary>A place pinned on the region map. <see cref="Known"/> false: only the DM sees it, until the party finds it.</summary>
public sealed record RegionPlace(string Name, double X, double Y)
{
    public const int MaxName = JournalEntry.MaxName;
    public const int MaxNote = 300;

    public string Note { get; init; } = "";

    public bool Known { get; init; } = true;
}

/// <summary>
/// The party's map of the land: a picture and the places pinned on it, with what is far from every known place faded, as
/// unexplored. A Claude DM draws it with an image of kind "region" and pins the journal's places (<c>"map": [x, y]</c>); a
/// person who runs the table picks a picture and pins the places themselves (<c>Campaign.Region</c>), hidden until the party
/// knows them.
/// </summary>
public sealed record RegionMap
{
    public const int MaxPlaces = 40;
    public const int MaxTitle = 80;

    public static readonly RegionMap Empty = new();

    /// <summary>The picture: a file of the campaign's pictures. Null until there is one.</summary>
    public string? Picture { get; init; }

    public string Title { get; init; } = "";

    public IReadOnlyList<RegionPlace> Places { get; init; } = [];

    /// <summary>What is far from every known place stays faded.</summary>
    public bool Fog { get; init; } = true;

    /// <summary>At a table a person runs, whether the players see it (the DM prepares it first). A Claude DM's is always the party's.</summary>
    public bool Shown { get; init; }

    /// <summary>A new picture: the old pins were for the old one, so they go.</summary>
    public RegionMap WithPicture(string picture, string title) => this with { Picture = picture, Title = title, Places = [] };

    /// <summary>
    /// The journal's places that say where they are (the same name moves its pin); a place already pinned takes a new note
    /// without moving. Without a picture there is nothing to pin on.
    /// </summary>
    public RegionMap WithPins(IEnumerable<JournalEntry> entries)
    {
        if (Picture is null)
            return this;
        var places = Places.ToList();
        var changed = false;
        foreach (var entry in entries.Where(e => e.Kind == JournalKind.Place))
        {
            var index = places.FindIndex(p => Same(p.Name, entry.Name));
            if (entry.Pin is { } pin)
            {
                var place = new RegionPlace(entry.Name, pin.X, pin.Y)
                {
                    Note = entry.Note.Length > 0 || index < 0 ? entry.Note : places[index].Note,
                };
                if (index >= 0)
                    places[index] = place;
                else if (places.Count < MaxPlaces)
                    places.Add(place);
                changed = true;
            }
            else if (index >= 0 && entry.Note.Length > 0)
            {
                places[index] = places[index] with { Note = entry.Note };
                changed = true;
            }
        }
        return changed ? this with { Places = places } : this;
    }

    /// <summary>The same map, place by place (a record compares its lists by reference).</summary>
    public bool SameAs(RegionMap other) =>
        Picture == other.Picture && Title == other.Title && Fog == other.Fog && Shown == other.Shown && Places.SequenceEqual(other.Places);

    /// <summary>What the players get: the picture and the places they know. Null without a picture.</summary>
    public LobbyRegion? ForPlayers() => Picture is null ? null : new(Picture, Title, Places.Where(p => p.Known).ToList(), Fog);

    /// <summary>
    /// A map someone else's app sent (a remote DM's), made safe: a picture of this table's only, texts within their lengths
    /// and allowed by <paramref name="allowed"/> (the input guard), at most <see cref="MaxPlaces"/> places with different names,
    /// pins on the map.
    /// </summary>
    public static RegionMap Clean(RegionMap map, Func<string, bool> isPicture, Func<string, bool> allowed)
    {
        string Text(string? text, int max)
        {
            var clean = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length > max)
                clean = clean[..max].TrimEnd();
            return clean.Length > 0 && allowed(clean) ? clean : "";
        }
        var places = new List<RegionPlace>();
        foreach (var place in map.Places ?? [])
        {
            var name = Text(place?.Name, RegionPlace.MaxName);
            if (place is null || name.Length == 0 || places.Any(p => Same(p.Name, name)) || places.Count >= MaxPlaces)
                continue;
            var pin = RegionPin.At(double.IsFinite(place.X) ? place.X : 50, double.IsFinite(place.Y) ? place.Y : 50);
            places.Add(new RegionPlace(name, pin.X, pin.Y) { Note = Text(place.Note, RegionPlace.MaxNote), Known = place.Known });
        }
        return new RegionMap
        {
            Picture = map.Picture is { } picture && isPicture(picture) ? picture : null,
            Title = Text(map.Title, MaxTitle),
            Places = places,
            Fog = map.Fog,
            Shown = map.Shown,
        };
    }

    internal static bool Same(string a, string b) => Characters.Weapons.Normalize(a.Trim()) == Characters.Weapons.Normalize(b.Trim());
}
