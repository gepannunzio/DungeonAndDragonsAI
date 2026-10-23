using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Conversation;
using DndAi.Core.Dice;
using DndAi.Core.Dm;

namespace DndAi.Core.ViewModels;

public enum ChatAuthor
{
    Player,
    DungeonMaster,
    System,
}

public sealed record ChatEntry(ChatAuthor Author, string Text)
{
    public string AuthorLabel => Author switch
    {
        ChatAuthor.Player => "Vos",
        ChatAuthor.DungeonMaster => "DM",
        _ => "Aviso",
    };
}

public sealed partial class ChatViewModel : ObservableObject
{
    private readonly IDungeonMasterFactory _dmFactory;
    private string? _pendingInput;

    public ChatViewModel(Campaign campaign, IDungeonMasterFactory dmFactory, DiceRoller? roller = null, Func<TimeSpan, Task>? delay = null)
    {
        Campaign = campaign;
        _dmFactory = dmFactory;
        Dice = new DiceTrayViewModel(roller ?? new DiceRoller(), AppendToInput, delay);
        Party = campaign.Party.Select(c => new CharacterSheetViewModel(c)).ToList();
        _selectedMember = Party.FirstOrDefault(p => !p.IsCompanion) ?? Party.FirstOrDefault();
        foreach (var message in campaign.Transcript.Where(m => !m.Hidden))
        {
            var text = message.DisplayText;
            if (text.Length > 0)
                Entries.Add(new ChatEntry(message.Role == MessageRole.User ? ChatAuthor.Player : ChatAuthor.DungeonMaster, text));
        }
    }

    public Campaign Campaign { get; }

    public string Title => Campaign.Settings.Name;

    public ObservableCollection<ChatEntry> Entries { get; } = [];

    public DiceTrayViewModel Dice { get; }

    public IReadOnlyList<CharacterSheetViewModel> Party { get; }

    public bool HasParty => Party.Count > 0;

    [ObservableProperty]
    private CharacterSheetViewModel? _selectedMember;

    /// <summary>Rolls a check or save from the selected character's sheet.</summary>
    [RelayCommand]
    private Task RollFromSheetAsync(SheetRoll? roll) =>
        roll is null || Dice.IsRolling ? Task.CompletedTask : Dice.RollForAsync(roll.Label, roll.Expression);

    /// <summary>Adds a dice result to the message being written, on its own line.</summary>
    private void AppendToInput(string line) =>
        Input = string.IsNullOrWhiteSpace(Input) ? line : Input.TrimEnd() + "\n" + line;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _input = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private bool _isBusy;

    /// <summary>Shown under the chat: errors, or what the DM is doing.</summary>
    [ObservableProperty]
    private string? _status;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private bool _canRetry;

    /// <summary>Called when the chat opens. Asks for the opening scene if the campaign is new.</summary>
    public async Task StartAsync()
    {
        if (!Campaign.HasStarted)
            await RunAsync(dm => dm.StartCampaignAsync(Campaign), echo: null);
    }

    private bool CanSend() => !IsBusy && !string.IsNullOrWhiteSpace(Input);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        var text = Input.Trim();
        Input = "";
        await RunAsync(dm => dm.SendPlayerMessageAsync(Campaign, text), echo: text);
    }

    private bool CanRetryNow() => !IsBusy && CanRetry;

    [RelayCommand(CanExecute = nameof(CanRetryNow))]
    private async Task RetryAsync()
    {
        if (!Campaign.HasStarted)
        {
            await StartAsync();
        }
        else if (_pendingInput is { } text)
        {
            // The failed message is already on screen, so do not echo it twice.
            await RunAsync(dm => dm.SendPlayerMessageAsync(Campaign, text), echo: null, retryText: text);
        }
    }

    private async Task RunAsync(Func<IDungeonMaster, Task<DmTurnResult>> turn, string? echo, string? retryText = null)
    {
        var (dm, problem) = _dmFactory.Create(Campaign);
        if (dm is null)
        {
            Status = problem;
            CanRetry = true;
            _pendingInput = echo ?? retryText;
            if (echo is not null)
                Entries.Add(new ChatEntry(ChatAuthor.Player, echo));
            return;
        }

        if (echo is not null)
            Entries.Add(new ChatEntry(ChatAuthor.Player, echo));
        IsBusy = true;
        CanRetry = false;
        Status = "El DM está pensando...";
        try
        {
            var result = await turn(dm);
            if (result.Narration.Length > 0)
                Entries.Add(new ChatEntry(ChatAuthor.DungeonMaster, result.Narration));
            if (result.StopReason == DmStopReason.Refusal)
            {
                Entries.Add(new ChatEntry(ChatAuthor.System, result.Notice ?? "El DM no pudo responder."));
            }
            Status = result.StopReason == DmStopReason.Refusal ? null : result.Notice;
            _pendingInput = null;
        }
        catch (DmModelException ex)
        {
            Status = ex.Message;
            _pendingInput = echo ?? retryText;
            CanRetry = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = $"Algo falló: {ex.Message}";
            _pendingInput = echo ?? retryText;
            CanRetry = true;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
