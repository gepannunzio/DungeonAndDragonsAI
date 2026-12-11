using DndAi.Core.Characters;
using DndAi.Core.Combat;
using DndAi.Core.Rules;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Lobby;

/// <summary>
/// A chat line as the participants' page shows it. <see cref="Author"/> is "player", "dm" or "system". At a table a person runs,
/// <see cref="Speaker"/> says who wrote it and <see cref="Channel"/> names the character whose private channel with the DM it
/// is in (null for everyone). <see cref="Rules"/> are the rules a DM reply cites, for its references button.
/// </summary>
public sealed record LobbyEntry(string Author, string Text, string? Speaker = null, string? Channel = null, string? WhisperFrom = null,
    string? WhisperTo = null, string? Image = null, IReadOnlyList<RuleReference>? Rules = null, bool? Hidden = null)
{
    /// <summary>Whether the player with <paramref name="seat"/> reads it at a table a person runs: the open channel, their own private one, their whispers.</summary>
    public bool IsSeenBy(string? seat) => WhisperTo is not null
        ? seat is not null && (string.Equals(WhisperFrom, seat, StringComparison.OrdinalIgnoreCase) || string.Equals(WhisperTo, seat, StringComparison.OrdinalIgnoreCase))
        : Channel is null || (seat is not null && string.Equals(Channel, seat, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// What the host's chat shows right now, published to every participant. <see cref="Characters"/> are the same sheets as
/// characters, for players who joined from the app and draw the sheet the way the host's app does.
/// </summary>
public sealed record LobbySnapshot(
    IReadOnlyList<LobbyEntry> Entries,
    IReadOnlyDictionary<string, LobbySheet> Sheets,
    bool DmBusy,
    string? Status,
    IReadOnlyDictionary<string, Character>? Characters = null,
    LobbyBoard? Board = null,
    LobbyAmbience? Ambience = null,
    IReadOnlyList<Story.JournalEntry>? Journal = null,
    IReadOnlyDictionary<string, Speech.VoiceGender>? Voices = null,
    LobbyRegion? Region = null)
{
    /// <summary>The page shows the latest lines only; the whole story stays in the host's app.</summary>
    public const int MaxEntries = 200;

    public static LobbySnapshot From(ChatViewModel chat)
    {
        var entries = chat.Entries.TakeLast(MaxEntries).Select(e => new LobbyEntry(e.Author switch
        {
            ChatAuthor.Player => "player",
            ChatAuthor.DungeonMaster => "dm",
            _ => "system",
        }, e.Text, Rules: e.HasRules ? e.Rules : null)).ToList();
        var sheets = new Dictionary<string, LobbySheet>(StringComparer.OrdinalIgnoreCase);
        var characters = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in chat.Party.Where(p => !p.IsCompanion))
        {
            sheets[sheet.Name] = LobbySheet.From(sheet);
            characters[sheet.Name] = sheet.Character;
        }
        return new LobbySnapshot(entries, sheets, chat.IsBusy, chat.Status, characters,
            LobbyBoard.From(chat.Board.State, fog: chat.Board.Fog, portraits: chat.Board.FindPortrait),
            LobbyAmbience.From(chat.Mood), chat.Journal.IsEmpty ? null : chat.Journal.Entries.TakeLast(300).ToList(),
            chat.Cast.Genders is { Count: > 0 } voices ? voices : null, chat.RegionForPlayers());
    }
}

/// <summary>A terrain square on the wire: "C4" and what it is.</summary>
public sealed record LobbyTerrain(string Square, TerrainKind Kind);

/// <summary>A token on the wire, with its square written like "C4".</summary>
/// <param name="Portrait">The face drawn on it, a picture of the host's the "image" op brings, and its version (the file's time).</param>
public sealed record LobbyToken(string Id, string Name, TokenSide Side, string Square, int? HitPoints = null, int? MaxHitPoints = null,
    int? ArmorClass = null, int? Initiative = null, int? Speed = null, IReadOnlyList<string>? Conditions = null, int Moved = 0, int Size = 1,
    string? Portrait = null, long? PortraitVersion = null);

/// <summary>The combat board as the host's chat has it, for the players who joined. Null outside combat.</summary>
/// <param name="Background">The picture under the map (a file name the "image" op brings), or null.</param>
/// <param name="Fog">
/// Fog of war, one string per row (<see cref="FogView.ToRows"/>: '.' in sight, '-' seen before, '#' hidden); null without fog. The
/// board comes already stripped of what the players do not see.
/// </param>
/// <param name="Light">How the place is lit (<see cref="BoardAtmosphere.Id(BoardLight)"/>), null in daylight.</param>
/// <param name="Weather">What falls over it (<see cref="BoardAtmosphere.Id(BoardWeather)"/>), null with nothing.</param>
public sealed record LobbyBoard(int Width, int Height, IReadOnlyList<LobbyTerrain> Terrain, IReadOnlyList<LobbyToken> Tokens, int Round,
    string? Turn, bool AwaitingRoll, string? Background = null, IReadOnlyList<string>? Fog = null, string? Light = null, string? Weather = null)
{
    /// <param name="hideOthers">
    /// At a table a person runs: the hit points and armor of everything that is not a character stay with the DM (a creature
    /// at 0 still shows as down).
    /// </param>
    /// <param name="fog">What the players see of it: the rest is taken out before it leaves this PC.</param>
    /// <param name="portraits">Where each token's portrait is on this PC (<see cref="CombatBoardViewModel.FindPortrait"/>), for the players' apps to fetch.</param>
    public static LobbyBoard? From(BoardState? state, bool hideOthers = false, FogView? fog = null, Func<BoardToken, string?>? portraits = null)
    {
        if (state is null)
            return null;
        if (fog is { HasFog: true } && fog.Width == state.Width && fog.Height == state.Height)
            return Of(fog.Strip(state), hideOthers, portraits) with { Fog = fog.ToRows() };
        return Of(state, hideOthers, portraits);
    }

    private static LobbyBoard Of(BoardState state, bool hideOthers, Func<BoardToken, string?>? portraits) => new(
        state.Width, state.Height,
        state.Terrain.Where(t => t.Value != TerrainKind.Open).OrderBy(t => t.Key.Row).ThenBy(t => t.Key.Col)
            .Select(t => new LobbyTerrain(t.Key.ToString(), t.Value)).ToList(),
        state.Tokens.Select(t =>
        {
            var token = hideOthers && t.Side != TokenSide.Party
                ? new LobbyToken(t.Id, t.Name, t.Side, t.Pos.ToString(), t.HitPoints is <= 0 ? 0 : null, null, null, t.Initiative, t.Speed, t.Conditions, t.Moved, t.Size)
                : new LobbyToken(t.Id, t.Name, t.Side, t.Pos.ToString(), t.HitPoints, t.MaxHitPoints, t.ArmorClass,
                    t.Initiative, t.Speed, t.Conditions, t.Moved, t.Size);
            return portraits?.Invoke(t) is { } path && System.IO.Path.GetFileName(path) is var file && Images.ImageFiles.FileName().IsMatch(file)
                ? token with { Portrait = file, PortraitVersion = LobbySheet.VersionOf(path) }
                : token;
        }).ToList(),
        state.Round, state.Turn, state.AwaitingRoll, state.Background,
        Light: state.Light == BoardLight.Day ? null : BoardAtmosphere.Id(state.Light),
        Weather: state.Weather == BoardWeather.None ? null : BoardAtmosphere.Id(state.Weather));

    /// <summary>The fog as the host sent it, for a board of this size; null without fog.</summary>
    public FogView? ReadFog() => FogView.FromRows(Fog, Math.Clamp(Width, 1, GridPos.MaxSize), Math.Clamp(Height, 1, GridPos.MaxSize));

    /// <summary>The board for a joined player's app; squares that do not parse are left out.</summary>
    public BoardState ToState()
    {
        var terrain = new Dictionary<GridPos, TerrainKind>();
        foreach (var t in Terrain ?? [])
        {
            if (GridPos.TryParse(t.Square, out var pos))
                terrain[pos] = t.Kind;
        }
        var tokens = (Tokens ?? []).Where(t => GridPos.TryParse(t.Square, out _)).Select(t =>
        {
            GridPos.TryParse(t.Square, out var pos);
            return new BoardToken
            {
                Id = t.Id, Name = t.Name, Side = t.Side, Pos = pos, HitPoints = t.HitPoints, MaxHitPoints = t.MaxHitPoints,
                ArmorClass = t.ArmorClass, Initiative = t.Initiative, Speed = t.Speed, Conditions = t.Conditions ?? [], Moved = t.Moved,
                // Big creatures take their whole footprint on the players' boards too.
                Size = Math.Clamp(t.Size, 1, BoardToken.MaxSize),
            };
        }).ToList();
        return new BoardState
        {
            Width = Math.Clamp(Width, 1, GridPos.MaxSize), Height = Math.Clamp(Height, 1, GridPos.MaxSize), Terrain = terrain, Tokens = tokens,
            Round = Round, Turn = Turn, AwaitingRoll = AwaitingRoll,
            Background = Background is { } picture && Images.ImageFiles.FileName().IsMatch(picture) ? picture : null,
            Light = BoardAtmosphere.ReadLight(Light) ?? BoardLight.Day,
            Weather = BoardAtmosphere.ReadWeather(Weather) ?? BoardWeather.None,
        };
    }
}

/// <summary>
/// What one participant's page gets on each refresh. <see cref="Rolls"/> are the latest rolls at the table, for everyone to
/// watch; <see cref="PendingRolls"/> this participant's rolls that go to the DM with their next message. In an online room,
/// <see cref="Stage"/> says what the host is doing: waiting for a campaign, setting up a new one (every participant makes a
/// character with <see cref="Settings"/>), or playing. <see cref="MustCreate"/> asks this participant for a character,
/// <see cref="Submitted"/> is the one they sent, and <see cref="FreeSeats"/> the characters they can still pick. At a table a
/// person runs (<see cref="HumanDm"/>) lines and rolls reach the table at once, and <see cref="RollRequests"/> are the rolls the
/// DM asked this player for.
/// </summary>
public sealed record LobbyView(
    long Revision,
    string Title,
    string You,
    string? Seat,
    LobbySheet? Sheet,
    IReadOnlyList<LobbyEntry> Entries,
    IReadOnlyList<LobbyQueued> Queued,
    bool DmBusy,
    string? Status,
    IReadOnlyList<string> Players,
    bool IsOpen,
    IReadOnlyList<LobbyDiceRoll>? Rolls = null,
    IReadOnlyList<string>? PendingRolls = null,
    LobbyBoard? Board = null,
    LobbyStage? Stage = null,
    Campaigns.CampaignSettings? Settings = null,
    bool MustCreate = false,
    Character? Submitted = null,
    IReadOnlyList<LobbySeatInfo>? FreeSeats = null,
    bool CanGenerate = false,
    LobbyAmbience? Ambience = null,
    bool HumanDm = false,
    IReadOnlyList<LobbyRollRequest>? RollRequests = null,
    Campaigns.RulesEdition? Edition = null,
    IReadOnlyList<string>? WhisperTargets = null,
    LobbyDmView? Dm = null,
    LobbyCreationView? Creation = null,
    IReadOnlyList<Story.JournalEntry>? Journal = null,
    IReadOnlyDictionary<string, Speech.VoiceGender>? Voices = null,
    IReadOnlyList<LobbyPerson>? People = null,
    IReadOnlyList<LobbyTyping>? Typing = null,
    LobbyRegion? Region = null);

/// <summary>
/// The party's region map on the wire: the picture (a file of the host's, which the "image" op brings), its title, the places
/// the players know with their pins, and whether what is far from them is faded.
/// </summary>
public sealed record LobbyRegion(string Picture, string Title, IReadOnlyList<Story.RegionPlace> Places, bool Fog)
{
    public Story.RegionMap ToMap() => new() { Picture = Picture, Title = Title, Places = Places, Fog = Fog, Shown = true };
}

/// <summary>A piece of a picture, in base64, and the file's whole size.</summary>
public sealed record LobbyImageChunk(string Data, int Total);

/// <summary>The scene's mood on the wire, with its Spanish name and a YouTube search, so the page needs no list of its own.</summary>
public sealed record LobbyAmbience(string Mood, string Name, string? YouTube)
{
    public static LobbyAmbience? From(Ambience.AmbienceMood? mood) =>
        mood is null ? null : new(mood.Id, mood.Name, Ambience.AmbienceLibrary.YouTubeUrl(mood));
}

/// <summary>A roll the page offers with one click. <see cref="Expression"/> is sent back to the host, which rolls it.</summary>
public sealed record LobbyRoll(string Name, string Label, string Expression, string Modifier, bool Proficient = false, string Detail = "");

public sealed record LobbyAbility(string Name, string Short, int Score, LobbyRoll Check);

public sealed record LobbyAttack(string Name, string Notes, LobbyRoll Hit, LobbyRoll Damage, string DamageText);

/// <summary>A spell level's slots for the web page: "1.º", how many, and how many are spent.</summary>
public sealed record LobbySlots(string Label, int Total, int Used);

/// <summary>A character sheet flattened for the web page, read-only like the one in the app.</summary>
public sealed record LobbySheet(
    string Name,
    string Subtitle,
    string Background,
    string Alignment,
    string Experience,
    int HitPoints,
    int MaxHitPoints,
    int TemporaryHitPoints,
    int ArmorClass,
    int Speed,
    string Proficiency,
    int PassivePerception,
    string HitDice,
    int DeathSaveSuccesses,
    int DeathSaveFailures,
    bool Inspiration,
    LobbyRoll Initiative,
    LobbyRoll HitDie,
    IReadOnlyList<LobbyAbility> Abilities,
    IReadOnlyList<LobbyRoll> SavingThrows,
    IReadOnlyList<LobbyRoll> Skills,
    IReadOnlyList<LobbyAttack> Attacks,
    string Equipment,
    IReadOnlyList<SheetValue> Coins,
    IReadOnlyList<string> Features,
    string PersonalityTraits,
    string Ideals,
    string Bonds,
    string Flaws,
    string Backstory,
    IReadOnlyList<string>? Spells = null,
    IReadOnlyList<Handout>? Handouts = null,
    IReadOnlyList<string>? MagicItems = null,
    string? Portrait = null,
    long? PortraitVersion = null,
    IReadOnlyList<string>? Proficiencies = null,
    bool LevelUpReady = false,
    IReadOnlyList<LobbySlots>? SpellSlots = null,
    IReadOnlyList<SheetHistoryEntry>? History = null)
{
    public static LobbySheet From(CharacterSheetViewModel s) => new(
        s.Name, s.Subtitle, s.Background, s.AlignmentName, s.ExperienceText,
        s.HitPoints, s.MaxHitPoints, s.TemporaryHitPoints, s.ArmorClass, s.Speed, s.ProficiencyText, s.PassivePerception,
        s.HitDiceText, s.DeathSaveSuccesses, s.DeathSaveFailures, s.Inspiration,
        Roll(s.Initiative), Roll(s.HitDie),
        s.Abilities.Select(a => new LobbyAbility(a.Name, a.Short, a.Score, Roll(a.Check))).ToList(),
        s.SavingThrows.Select(Roll).ToList(),
        s.Skills.Select(Roll).ToList(),
        s.Attacks.Select(a => new LobbyAttack(a.Name, a.Notes, Roll(a.Hit), Roll(a.Damage), a.DamageText)).ToList(),
        s.Equipment, s.Coins, s.Features, s.PersonalityTraits, s.Ideals, s.Bonds, s.Flaws, s.Backstory, s.Spells,
        s.Handouts.Count > 0 ? s.Handouts.ToList() : null,
        s.HasMagicItems ? s.MagicItems.Select(i => i.Text).ToList() : null,
        // The portrait's file, when it is drawn or brought, for the joined player's app to fetch.
        PortraitFile(s), PortraitFile(s) is null ? null : VersionOf(s.Portrait!.ImagePath!),
        s.HasProficiencies ? s.ProficiencyLines : null,
        s.LevelUpReady,
        s.HasSpellSlots ? s.SpellSlots.Select(r => new LobbySlots(r.Label, r.Total, r.Used)).ToList() : null,
        // What the game changed on the sheet and why, the latest ones.
        s.HasHistory ? s.History.Take(SheetHistory.MaxShared).ToList() : null);

    private static string? PortraitFile(CharacterSheetViewModel s) =>
        s.Portrait?.ImagePath is { } path && Images.ImageFiles.FileName().IsMatch(System.IO.Path.GetFileName(path)) ? System.IO.Path.GetFileName(path) : null;

    /// <summary>A picture's version on this PC (its file's time), so the players' apps fetch a replaced one again.</summary>
    internal static long? VersionOf(string path)
    {
        try
        {
            return System.IO.File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static LobbyRoll Roll(SheetRoll r) =>
        new(r.Name, r.Label, r.Expression.ToString(), r.ModifierText, r.Proficient, r.Detail);
}
