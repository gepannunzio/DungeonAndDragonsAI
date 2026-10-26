using DndAi.Core.Characters;
using DndAi.Core.ViewModels;

namespace DndAi.Core.Lobby;

/// <summary>A chat line as the participants' page shows it. <see cref="Author"/> is "player", "dm" or "system".</summary>
public sealed record LobbyEntry(string Author, string Text);

/// <summary>
/// What the host's chat shows right now, published to every participant. <see cref="Characters"/> are the same sheets as
/// characters, for players who joined from the app and draw the sheet the way the host's app does.
/// </summary>
public sealed record LobbySnapshot(
    IReadOnlyList<LobbyEntry> Entries,
    IReadOnlyDictionary<string, LobbySheet> Sheets,
    bool DmBusy,
    string? Status,
    IReadOnlyDictionary<string, Character>? Characters = null)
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
        }, e.Text)).ToList();
        var sheets = new Dictionary<string, LobbySheet>(StringComparer.OrdinalIgnoreCase);
        var characters = new Dictionary<string, Character>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in chat.Party.Where(p => !p.IsCompanion))
        {
            sheets[sheet.Name] = LobbySheet.From(sheet);
            characters[sheet.Name] = sheet.Character;
        }
        return new LobbySnapshot(entries, sheets, chat.IsBusy, chat.Status, characters);
    }
}

/// <summary>
/// What one participant's page gets on each refresh. <see cref="Rolls"/> are the latest rolls at the table, for everyone to
/// watch; <see cref="PendingRolls"/> this participant's rolls that go to the DM with their next message.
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
    IReadOnlyList<string>? PendingRolls = null);

/// <summary>A roll the page offers with one click. <see cref="Expression"/> is sent back to the host, which rolls it.</summary>
public sealed record LobbyRoll(string Name, string Label, string Expression, string Modifier, bool Proficient = false, string Detail = "");

public sealed record LobbyAbility(string Name, string Short, int Score, LobbyRoll Check);

public sealed record LobbyAttack(string Name, string Notes, LobbyRoll Hit, LobbyRoll Damage, string DamageText);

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
    string Backstory)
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
        s.Equipment, s.Coins, s.Features, s.PersonalityTraits, s.Ideals, s.Bonds, s.Flaws, s.Backstory);

    private static LobbyRoll Roll(SheetRoll r) =>
        new(r.Name, r.Label, r.Expression.ToString(), r.ModifierText, r.Proficient, r.Detail);
}
