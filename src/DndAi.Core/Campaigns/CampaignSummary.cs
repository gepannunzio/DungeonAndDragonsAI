using System.Globalization;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Images;

namespace DndAi.Core.Campaigns;

/// <summary>
/// One campaign as the list and the home page show it: its name and date, who runs it, the party, and the pictures it left
/// (the newest scene as its cover, the party's portraits). Made when the list is read, so the home page never replays a
/// conversation.
/// </summary>
public sealed record CampaignSummary(Guid Id, string Name, DateTimeOffset UpdatedAt, int MessageCount)
{
    /// <summary>The newest scenes kept: the cover is the newest one already drawn.</summary>
    public const int MaxScenes = 12;

    /// <summary>The faces a card shows; more is a crowd.</summary>
    public const int MaxFaces = 6;

    public RulesEdition Edition { get; init; }

    public DmKind Dm { get; init; }

    /// <summary>The party's names, the players' characters before the DM's companions.</summary>
    public IReadOnlyList<string> Party { get; init; } = [];

    /// <summary>The party's highest level, its level ups included.</summary>
    public int Level { get; init; } = 1;

    public bool HasStarted { get; init; }

    /// <summary>
    /// The story's pictures in the campaign's folder, newest first: the scenes the DM asked for, or at a table a person runs,
    /// the pictures shown to everyone.
    /// </summary>
    public IReadOnlyList<string> SceneFiles { get; init; } = [];

    /// <summary>The DM's latest portrait of each character, by the name the DM gave it: file names in the campaign's folder.</summary>
    public IReadOnlyDictionary<string, string> PortraitFiles { get; init; } = new Dictionary<string, string>();

    /// <summary>The newest scene already drawn (a full path), or null: the card then shows the name's initial.</summary>
    public string? Cover { get; init; }

    /// <summary>The party as the card shows it, with each one's portrait when there is one.</summary>
    public IReadOnlyList<CampaignFace> Faces { get; init; } = [];

    /// <summary>The title of the notebook's last session entry ("Sesión 3: La cripta"), or null.</summary>
    public string? LastSession { get; init; }

    /// <summary>When it was last played, in words ("hace 2 días").</summary>
    public string LastPlayed { get; init; } = "";

    public bool HasCover => Cover is not null;

    /// <summary>The date and hour it was last played, on this PC's clock ("10/12/2026 21:30").</summary>
    public string PlayedAt => UpdatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The name's first letter, drawn big when there is no cover.</summary>
    public string Initial => Name.FirstOrDefault(char.IsLetterOrDigit) is var c && c != default ? char.ToUpper(c, CultureInfo.CurrentCulture).ToString() : "D";

    /// <summary>"Dirige Claude · 5.5e · nivel 3".</summary>
    public string Details
    {
        get
        {
            var parts = new List<string>
            {
                Dm == DmKind.Human ? "Dirige una persona" : "Dirige Claude",
                Edition == RulesEdition.Revised2024 ? "5.5e" : "5e",
            };
            if (Party.Count > 0)
                parts.Add($"nivel {Level}");
            if (!HasStarted)
                parts.Add("sin empezar");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>What a campaign shows in the list, read from the campaign without touching the disk.</summary>
    public static CampaignSummary Of(Campaign campaign)
    {
        var scenes = new List<string>();
        var portraits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (campaign.IsHumanDm)
        {
            // Only what everyone saw: a private channel's or the DM's own pictures stay off the cover.
            foreach (var line in campaign.Table)
            {
                if (line is { Image: { } image, Channel: null, DmOnly: false } && ImageFiles.FileName().IsMatch(image)
                    && !image.StartsWith(ImageFiles.OwnPortraitPrefix, StringComparison.Ordinal))
                    scenes.Add(image);
            }
        }
        else
        {
            foreach (var message in campaign.Transcript)
            {
                if (message.Role != MessageRole.Assistant || message.Hidden)
                    continue;
                var text = message.DisplayText;
                if (!text.Contains("```", StringComparison.Ordinal))
                    continue;
                foreach (var request in ImageBlock.Extract(text).Requests)
                {
                    if (request.Kind == ImageKind.Scene)
                        scenes.Add(request.Key + ".png");
                    else if (request.Name is { } name)
                        portraits[name] = request.Key + ".png";
                }
            }
        }
        scenes.Reverse();
        var party = campaign.Party.Where(c => c.Controller == CharacterController.Player)
            .Concat(campaign.Party.Where(c => c.Controller != CharacterController.Player)).Select(c => c.Name).ToList();
        var levels = campaign.Party.Select(c => c.Level)
            .Concat(campaign.LevelUps.Select(l => l.Sheet.Level))
            .Concat(campaign.Table.Where(t => t.NewSheet is not null).Select(t => t.NewSheet!.Level));
        return new CampaignSummary(campaign.Id, campaign.Settings.Name, campaign.UpdatedAt, campaign.Transcript.Count + campaign.Table.Count)
        {
            Edition = campaign.Settings.Edition,
            Dm = campaign.Settings.Dm,
            Party = party,
            Level = levels.DefaultIfEmpty(1).Max(),
            HasStarted = campaign.HasStarted || campaign.Table.Count > 0,
            SceneFiles = scenes.Distinct(StringComparer.Ordinal).Take(MaxScenes).ToList(),
            PortraitFiles = portraits,
        };
    }

    /// <summary>
    /// The cover and the faces from the pictures in the campaign's folder: the newest scene that was drawn, and each
    /// character's own portrait, else the DM's latest one of them (by full or first name).
    /// </summary>
    public CampaignSummary Pictured(string folder)
    {
        string? Existing(string file)
        {
            var path = Path.Combine(folder, file);
            return File.Exists(path) ? path : null;
        }

        var dm = PortraitFiles.ToDictionary(p => Weapons.Normalize(p.Key.Trim()), p => p.Value);
        static string First(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
        string? DmPortrait(string name)
        {
            var wanted = Weapons.Normalize(name.Trim());
            if (wanted.Length == 0)
                return null;
            if (dm.TryGetValue(wanted, out var file) && Existing(file) is { } exact)
                return exact;
            return dm.Where(p => First(p.Key) == wanted || p.Key == First(wanted)).Select(p => Existing(p.Value)).LastOrDefault(p => p is not null);
        }

        var faces = Party.Take(MaxFaces)
            .Select(name => new CampaignFace(name, ImageFiles.FindOwnPortrait(folder, name) ?? DmPortrait(name)))
            .ToList();
        return this with
        {
            Cover = SceneFiles.Select(Existing).FirstOrDefault(p => p is not null),
            Faces = faces,
        };
    }

    /// <summary>The first line of the session log's last entry, cut to fit a card, or null when the log is empty.</summary>
    public static string? SessionTitle(string sessions)
    {
        if (Story.PreviouslyOn.LastEntry(sessions) is not { } entry)
            return null;
        var line = entry.Split('\n', 2)[0].Trim().TrimStart('…').Trim();
        line = line.Replace("**", "").Replace("__", "").Trim();
        if (line.Length == 0)
            return null;
        const int max = 90;
        return line.Length <= max ? line : line[..(max - 1)].TrimEnd() + "…";
    }

    /// <summary>When something happened, in words, from <paramref name="now"/>: "recién", "hace 3 horas", "ayer", "el 3 de noviembre".</summary>
    public static string Since(DateTimeOffset when, DateTimeOffset now)
    {
        var ago = now - when;
        if (ago < TimeSpan.FromMinutes(1))
            return "recién";
        if (ago < TimeSpan.FromHours(1))
            return ago.TotalMinutes < 2 ? "hace un minuto" : $"hace {(int)ago.TotalMinutes} minutos";
        var days = (now.Date - when.ToOffset(now.Offset).Date).Days;
        if (days == 0)
            return ago.TotalHours < 2 ? "hace una hora" : $"hace {(int)ago.TotalHours} horas";
        if (days == 1)
            return "ayer";
        if (days < 7)
            return $"hace {days} días";
        var local = when.ToOffset(now.Offset);
        var date = $"el {local.Day} de {Months[local.Month - 1]}";
        return local.Year == now.Year ? date : $"{date} de {local.Year}";
    }

    private static readonly string[] Months =
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];
}

/// <summary>A party member on a campaign's card: the portrait, or the name's initial when there is none.</summary>
public sealed record CampaignFace(string Name, string? Picture)
{
    public bool HasPicture => Picture is not null;

    public string Initial => Name.FirstOrDefault(char.IsLetterOrDigit) is var c && c != default ? char.ToUpper(c, CultureInfo.CurrentCulture).ToString() : "?";
}
