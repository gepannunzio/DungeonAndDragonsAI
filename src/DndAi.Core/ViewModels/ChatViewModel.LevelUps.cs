using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Audio;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

/// <summary>
/// Level ups at a campaign Claude runs. The DM never changes a level: it awards experience or grants a level as a milestone
/// (a sheet block's <c>level_up</c>), the player picks hit points, improvements, subclass and spells in the same wizard a table
/// a person runs uses, and the app applies it, keeps it in <see cref="Campaign.LevelUps"/> and tells the DM.
/// </summary>
public sealed partial class ChatViewModel
{
    /// <summary>Rolls the hit die of a level up the player chose to roll.</summary>
    private readonly DiceRoller _roller;

    /// <summary>Characters the DM granted a level as a milestone, until they take it.</summary>
    private readonly HashSet<string> _milestones = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What the DM has to read about level ups made in the app, until a turn gets through.</summary>
    private readonly List<string> _levelNotes = [];

    /// <summary>How many of the campaign's level ups the replay has put back.</summary>
    private int _levelUpsReplayed;

    /// <summary>The character whose level up is open in the wizard.</summary>
    private CharacterSheetViewModel? _levelingUp;

    /// <summary>The level up the player is putting together, step by step.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLevelUpOpen))]
    private LevelUpViewModel? _levelUpEditor;

    public bool IsLevelUpOpen => LevelUpEditor is not null;

    [ObservableProperty]
    private string? _levelUpStatus;

    /// <summary>The characters that can level up now, for the notice over the input box.</summary>
    public IReadOnlyList<CharacterSheetViewModel> LevelUpCandidates => Party.Where(p => p.CanLevelUp).ToList();

    public bool HasLevelUpCandidates => Party.Any(p => p.CanLevelUp);

    /// <summary>Puts back the level ups made up to this point of the conversation.</summary>
    private void ReplayLevelUps(int at)
    {
        while (_levelUpsReplayed < Campaign.LevelUps.Count && Campaign.LevelUps[_levelUpsReplayed].At <= at)
        {
            var levelUp = Campaign.LevelUps[_levelUpsReplayed++];
            if (SheetNamed(levelUp.Sheet.Name) is not { } sheet)
                continue;
            var was = sheet.Character;
            sheet.Update(levelUp.Sheet);
            sheet.Remember(was, LevelUpReason, _sessions.Number, _sessions.Last);
            _milestones.Remove(sheet.Name);
            Entries.Add(new ChatEntry(ChatAuthor.System, LevelUpLine(levelUp)));
        }
    }

    private CharacterSheetViewModel? SheetNamed(string name) =>
        Party.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A milestone the DM granted in a sheet block.</summary>
    private void GrantMilestone(CharacterSheetViewModel sheet)
    {
        if (sheet.Character.Level < 20)
            _milestones.Add(sheet.Name);
    }

    private bool Eligible(Character c) => c.Level < 20 && (LevelUp.HasExperience(c) || _milestones.Contains(c.Name));

    /// <summary>Another player at the table plays this character, so only they level it up (from their app).</summary>
    private bool TakenByOther(CharacterSheetViewModel sheet) =>
        Table is { } table && !string.Equals(table.HostSeat, sheet.Name, StringComparison.OrdinalIgnoreCase)
        && table.TakenSeats.Contains(sheet.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>Marks who can level up now: the host's characters and the DM's companions; the other players' own, from their apps.</summary>
    private void RefreshLevelUps()
    {
        if (Campaign.IsHumanDm)
            return;
        foreach (var sheet in Party)
        {
            sheet.LevelUpReady = Eligible(sheet.Character);
            sheet.CanLevelUp = sheet.LevelUpReady && !TakenByOther(sheet);
        }
        OnPropertyChanged(nameof(LevelUpCandidates));
        OnPropertyChanged(nameof(HasLevelUpCandidates));
    }

    [RelayCommand]
    private void OpenLevelUp(CharacterSheetViewModel? sheet)
    {
        sheet ??= Party.FirstOrDefault(p => p.CanLevelUp);
        if (sheet is null || !sheet.CanLevelUp || LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan)
            return;
        _levelingUp = sheet;
        LevelUpStatus = null;
        LevelUpEditor = new LevelUpViewModel(plan, rollNote: "la tirada la hace la app cuando tocás «Subir de nivel»",
            granted: _milestones.Contains(sheet.Name));
    }

    [RelayCommand]
    private void CloseLevelUp()
    {
        LevelUpEditor = null;
        _levelingUp = null;
        LevelUpStatus = null;
    }

    /// <summary>Applies the level up as the wizard has it: the hit die is rolled now if the player chose to roll.</summary>
    [RelayCommand]
    private async Task ApplyLevelUpAsync()
    {
        if (LevelUpEditor is not { } editor || _levelingUp is not { } sheet)
            return;
        if (IsBusy)
        {
            LevelUpStatus = "Esperá a que el DM termine de responder.";
            return;
        }
        if (LevelUpNow(sheet, editor.Choice) is { } problem)
        {
            LevelUpStatus = problem;
            return;
        }
        CloseLevelUp();
        // The player's own moment: gold and laurels over the chat (a joined player's level up shows in their own app).
        Drama.Show(DramaMoment.LevelUp(sheet.Name, sheet.Character.Level));
        await SaveLevelUpsAsync();
    }

    /// <summary>Applies a level up and keeps it: null when done, or what is wrong.</summary>
    private string? LevelUpNow(CharacterSheetViewModel sheet, LevelUpChoice choice)
    {
        if (!Eligible(sheet.Character))
            return $"{sheet.Name} todavía no puede subir de nivel: le falta experiencia o que el DM se lo dé.";
        if (LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan)
            return $"{sheet.Name} ya está en el nivel máximo.";
        if (LevelUp.Check(plan, choice) is { } problem)
            return problem;
        int? rolled = choice.HitPoints == HitPointMethod.Roll ? _roller.RollDie(plan.HitDie) : null;
        var proposal = LevelUp.Apply(plan, choice, rolled);
        var levelUp = new CampaignLevelUp { At = Campaign.Transcript.Count, Sheet = proposal.Next, Choice = choice, Rolled = rolled, Summary = proposal.Summary };
        Campaign.LevelUps.Add(levelUp);
        _levelUpsReplayed = Campaign.LevelUps.Count;
        var was = sheet.Character;
        sheet.Update(proposal.Next);
        sheet.Remember(was, LevelUpReason, _sessions.Tick(DateTimeOffset.UtcNow), _sessions.Last);
        _milestones.Remove(sheet.Name);
        Entries.Add(new ChatEntry(ChatAuthor.System, LevelUpLine(levelUp)));
        _levelNotes.Add(LevelUpNote(levelUp));
        Sfx.Play(SoundEffect.LevelUp);
        RefreshLevelUps();
        PublishToLobby();
        return null;
    }

    private async Task SaveLevelUpsAsync()
    {
        if (_save is null)
            return;
        try
        {
            await _save(Campaign);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"No pude guardar la subida de nivel: {ex.Message}";
        }
    }

    /// <summary>Level ups the other players at the table sent from their apps: applied here, where the campaign is.</summary>
    private void TakeTableLevelUps(Lobby.LobbyHost table)
    {
        // Made during a turn, the note to the DM would miss it; they wait for the reply.
        if (IsBusy || Campaign.IsHumanDm)
            return;
        var requests = table.TakeLevelUps();
        if (requests.Count == 0)
            return;
        var applied = false;
        foreach (var (seat, choice) in requests)
        {
            if (SheetNamed(seat) is not { } sheet || LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan)
                continue;
            if (LevelUpNow(sheet, choice ?? LevelUp.DefaultChoice(plan)) is { } problem)
                Entries.Add(new ChatEntry(ChatAuthor.System, $"No pude subir de nivel a {sheet.Name}: {problem}"));
            else
                applied = true;
        }
        if (applied)
            _ = SaveLevelUpsAsync();
    }

    private static string LevelUpLine(CampaignLevelUp levelUp) =>
        $"⬆ {levelUp.Sheet.Name} sube a nivel {levelUp.Sheet.Level}. {levelUp.Summary}";

    /// <summary>What the DM reads with the next message: the new level and the whole sheet, since the DM never made it.</summary>
    private static string LevelUpNote(CampaignLevelUp levelUp) =>
        $"[App note, not written by the player: {levelUp.Sheet.Name} leveled up in the app to level {levelUp.Sheet.Level} ({levelUp.Summary}). "
        + "Apply what the app left to you (a feat, a subclass that is not in the SRD) and play the character at the new level. Their sheet now:]\n"
        + SystemPromptBuilder.DescribeCharacter(levelUp.Sheet);
}
