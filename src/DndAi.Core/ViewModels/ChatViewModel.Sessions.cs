using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Characters;
using DndAi.Core.Conversation;
using DndAi.Core.Notebook;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// Sessions at a campaign Claude runs: «Previamente en…» when it opens again (from the notebook), ending a session (the DM
/// closes the scene and writes the session's entry in the notebook), and rests asked from the sheet panel.
/// </summary>
public sealed partial class ChatViewModel
{
    /// <summary>What the next message tells the DM: the players end today's session with it.</summary>
    public const string EndSessionNote =
        "[App note, not written by the player: the players end today's session with this message. Bring the scene to a calm " +
        "stopping point in a few lines, without new threats or questions that need an answer now, and end your reply with a " +
        "notebook block with today's session entry and the updated state.]";

    /// <summary>The message «Terminar sesión» sends when the player wrote nothing.</summary>
    public const string EndSessionText = "Terminamos la sesión por hoy.";

    private bool _endingSession;

    /// <summary>The campaign's sessions, counted while the transcript replays and as it goes on, for the sheets' history.</summary>
    private readonly Story.SessionClock _sessions = new();

    /// <summary>Why a sheet changed when the board's hit points changed it.</summary>
    public const string FightReason = "En combate";

    /// <summary>Why a sheet changed with a level up made in the app.</summary>
    public const string LevelUpReason = "Subida de nivel";

    /// <summary>«Previamente en…»: shown when a campaign that already started opens, until the player closes it or plays.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecap))]
    private string? _recap;

    public bool HasRecap => Recap is not null;

    public string RecapTitle => $"Previamente en «{Title}»";

    private void ShowRecap()
    {
        if (Campaign.HasStarted && _notebookStore is { } store)
            Recap = PreviouslyOn.Text(store.Read(Campaign.Id, NotebookSection.Sessions), store.Read(Campaign.Id, NotebookSection.State));
    }

    [RelayCommand]
    private void CloseRecap() => Recap = null;

    /// <summary>How long the chapter's cover stays before it goes away by itself.</summary>
    public static readonly TimeSpan CoverDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The chapter's cover: shown over the chat for a few seconds when a campaign that already started opens again (with the
    /// visual effects on), like the first page of a new chapter. Null when there is none.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCover))]
    private ChapterCover? _cover;

    public bool HasCover => Cover is not null;

    private void ShowCover(Func<TimeSpan, Task> delay)
    {
        if (!Campaign.HasStarted || _notebookStore is not { } store || !_settings().VisualEffects)
            return;
        var sessions = store.Read(Campaign.Id, NotebookSection.Sessions);
        var played = PreviouslyOn.EntryCount(sessions);
        var last = Campaigns.CampaignSummary.SessionTitle(sessions);
        var cover = new ChapterCover(Title, played > 0 ? $"Sesión {played + 1}" : "La historia continúa", Scene?.ImagePath,
            last is null ? null : $"La última vez: {last}");
        Cover = cover;
        _ = CloseCoverLaterAsync(cover, delay);
    }

    private async Task CloseCoverLaterAsync(ChapterCover cover, Func<TimeSpan, Task> delay)
    {
        await delay(CoverDuration);
        if (ReferenceEquals(Cover, cover))
            await CloseCoverAsync();
    }

    /// <summary>A click, or the time, puts the cover away; then, with the DM's replies read aloud, the voice reads «Previamente en…».</summary>
    [RelayCommand]
    private Task CloseCoverAsync()
    {
        if (Cover is null)
            return Task.CompletedTask;
        Cover = null;
        return Recap is { } text ? Narrator.ReadNewAsync($"{RecapTitle}.\n\n{text}") : Task.CompletedTask;
    }

    /// <summary>The DM's voice reads the recap, even with replies not read aloud.</summary>
    [RelayCommand]
    private Task ListenRecapAsync() => Recap is { } text
        ? Narrator.ReadEntryCommand.ExecuteAsync(new ChatEntry(ChatAuthor.DungeonMaster, $"{RecapTitle}.\n\n{text}"))
        : Task.CompletedTask;

    private bool CanEndSession() => !IsBusy && Campaign.HasStarted;

    /// <summary>
    /// Ends today's session: sends what the player wrote (or <see cref="EndSessionText"/>) and asks the DM to close the scene
    /// and write the session's entry, which the next «Previamente en…» shows.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEndSession))]
    private Task EndSessionAsync()
    {
        if (string.IsNullOrWhiteSpace(Input))
            Input = EndSessionText;
        _endingSession = true;
        return SendInputAsync();
    }

    /// <summary>A short rest for the character on the panel: one hit die goes in the tray, and the rest in the message.</summary>
    [RelayCommand]
    private void ShortRest()
    {
        if (RestingCharacter() is not { } character)
            return;
        if (character.HitDiceUsed >= character.Level)
        {
            AppendToInput($"{character.Name} hace un descanso corto (no le quedan dados de golpe).");
            return;
        }
        AppendToInput($"{character.Name} hace un descanso corto y gasta un dado de golpe.");
        // The click only sets the tray up; the player rolls with «Tirar» and the roll joins the message.
        var die = Srd5e.ClassById(character.Class)?.HitDie ?? 8;
        var constitution = character.Abilities.ModifierOf(Ability.Constitution);
        Dice.Prepare($"Dado de golpe de {character.Name}", new Core.Dice.DiceExpression(1, die, constitution));
    }

    /// <summary>A long rest: the line goes in the message, and the DM says whether the party can rest there.</summary>
    [RelayCommand]
    private void LongRest()
    {
        if (RestingCharacter() is not { } character)
            return;
        AppendToInput(Table is null && MyCharacters().Count > 1 ? "Hacemos un descanso largo." : $"{character.Name} hace un descanso largo.");
    }

    /// <summary>The character on the panel, if this player may rest with it (not a companion, nor someone else's at the table).</summary>
    private Character? RestingCharacter()
    {
        if (SelectedMember is not { } member || IsBusy)
            return null;
        if (member.IsCompanion || !MyCharacters().Contains(member))
        {
            Status = member.IsCompanion
                ? $"A {member.Name} lo lleva el DM: descansa con el grupo."
                : $"A {member.Name} lo juega otro: descansa desde su lugar en la mesa.";
            return null;
        }
        return member.Character;
    }
}

/// <summary>The first page of a chapter: the campaign's name, the session about to be played and the last one, over the newest scene.</summary>
public sealed record ChapterCover(string Title, string Chapter, string? Scene, string? Last);
