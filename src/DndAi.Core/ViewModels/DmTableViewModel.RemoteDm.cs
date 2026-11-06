using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Lobby;
using DndAi.Core.Notebook;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>Makes the host's own player app for their table (narrator, notes, music as the app has them).</summary>
public delegate RemoteTableViewModel HostPlayerFactory(IRemoteLobby lobby, string token, RemoteState first,
    Func<CancellationToken, Task<IRemoteLobby>> reconnect);

/// <summary>
/// Someone else runs the game from their own app while the campaign, the room and Claude stay on this PC: the host gives
/// the DM's role to a player in the room, and plays as one more from their own player app over the table. The remote DM's
/// commands (<see cref="LobbyDmCommand"/>) are done here, by the same code the host's buttons use.
/// </summary>
public sealed partial class DmTableViewModel
{
    private readonly SynchronizationContext? _ui;
    private readonly HostPlayerFactory? _hostPlayerFactory;
    private bool _stoppingHostPlayer;

    /// <summary>The notebook section the remote DM is sending in pieces.</summary>
    private (NotebookSection Section, StringBuilder Text)? _notebookDraft;

    /// <summary>The players in the room the host can give the DM's role to.</summary>
    public ObservableCollection<string> DmCandidates { get; } = [];

    [ObservableProperty]
    private string? _selectedDmCandidate;

    /// <summary>Who runs the game from their own app, or null when the host does.</summary>
    public string? RemoteDm => Table?.RemoteDm;

    public bool HasRemoteDm => RemoteDm is not null;

    public bool CanGiveDmRole => HasPlayers && !HasRemoteDm && DmCandidates.Count > 0;

    public string RemoteDmText => RemoteDm is { } dm
        ? $"Dirige {dm} desde su PC. Vos jugás como uno más; la campaña, la sala y Claude siguen en esta PC."
        : "";

    /// <summary>The host's own player app over the table, while someone else runs the game.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHostPlayer))]
    private RemoteTableViewModel? _hostPlayer;

    public bool HasHostPlayer => HostPlayer is not null;

    /// <summary>Gives the DM's role to the chosen player: they run the game from their app and the host plays from theirs.</summary>
    [RelayCommand]
    private async Task GiveDmRoleAsync()
    {
        if (Table is not { } table || SelectedDmCandidate is not { } name)
        {
            Status = "Elegí quién dirige.";
            return;
        }
        if (table.Participants.FirstOrDefault(p => p.Name == name) is not { } chosen)
        {
            Status = $"{name} ya no está en la mesa.";
            return;
        }
        Notebook.Save();
        table.DmHandler = HandleDmAsync;
        if (table.SetRemoteDm(chosen.Id) is { } refused)
        {
            table.DmHandler = null;
            Status = refused;
            return;
        }
        Status = null;
        IsAssistantOpen = false;
        IsBoardOpen = false;
        IsNotebookOpen = false;
        IsSheetOpen = false;
        CloseLevelUp();
        Publish();
        await StartHostPlayerAsync();
        FollowRemoteDm();
    }

    /// <summary>The host runs the game again from this table; the player who ran it goes back to the room.</summary>
    [RelayCommand]
    private async Task TakeDmRoleBackAsync()
    {
        await StopHostPlayerAsync();
        if (Table is { } table)
        {
            table.SetRemoteDm(null);
            table.DmHandler = null;
        }
        FollowRemoteDm();
    }

    /// <summary>Keeps the role's controls in step with the room: who is there, and whether the remote DM is still at it.</summary>
    private void FollowRemoteDm()
    {
        var table = Table;
        var names = table is null ? []
            : table.Participants.Where(p => p.Id != table.HostPlayerId && p.Id != table.RemoteDmId).Select(p => p.Name).ToList();
        foreach (var gone in DmCandidates.Except(names).ToList())
            DmCandidates.Remove(gone);
        foreach (var name in names.Except(DmCandidates).ToList())
            DmCandidates.Add(name);
        if (SelectedDmCandidate is not null && !DmCandidates.Contains(SelectedDmCandidate))
            SelectedDmCandidate = null;
        SelectedDmCandidate ??= DmCandidates.FirstOrDefault();
        if (table?.RemoteDm is null && HostPlayer is not null && !_stoppingHostPlayer)
        {
            // The remote DM left or was taken off the table (or the room closed): the host runs it again.
            if (table is not null)
                table.DmHandler = null;
            Status = "Quien dirigía dejó la mesa: volvés a dirigir vos.";
            _ = StopHostPlayerAsync();
        }
        OnPropertyChanged(nameof(RemoteDm));
        OnPropertyChanged(nameof(HasRemoteDm));
        OnPropertyChanged(nameof(CanGiveDmRole));
        OnPropertyChanged(nameof(RemoteDmText));
    }

    private async Task StartHostPlayerAsync()
    {
        if (HostPlayer is not null || Table is not { } table || table.JoinAsHostPlayer() is not { } token)
            return;
        var lobby = RelayRemoteLobby.Local(table);
        try
        {
            var first = await lobby.StateAsync(token, null);
            var factory = _hostPlayerFactory ?? ((l, t, s, r) => new RemoteTableViewModel(l, t, s, r));
            var player = factory(lobby, token, first, _ => Task.FromResult(RelayRemoteLobby.Local(table)));
            player.Left += OnHostPlayerLeft;
            HostPlayer = player;
            player.Start();
        }
        catch (LobbyException ex)
        {
            Status = ex.Message;
        }
    }

    private async Task StopHostPlayerAsync()
    {
        if (HostPlayer is not { } player)
            return;
        _stoppingHostPlayer = true;
        HostPlayer = null;
        try
        {
            player.Left -= OnHostPlayerLeft;
            await player.LeaveCommand.ExecuteAsync(null);
        }
        finally
        {
            _stoppingHostPlayer = false;
        }
    }

    /// <summary>The host left the table from their player app: they run the game again.</summary>
    private void OnHostPlayerLeft()
    {
        if (_stoppingHostPlayer)
            return;
        HostPlayer = null;
        if (Table is { } table)
        {
            table.SetRemoteDm(null);
            table.DmHandler = null;
        }
        FollowRemoteDm();
    }

    /// <summary>What the remote DM sees: every line, the hidden ones too, every sheet and what waits for approval.</summary>
    private void PublishDm(LobbyHost table)
    {
        if (table.RemoteDmId is null)
            return;
        var entries = Campaign.Table.TakeLast(LobbySnapshot.MaxEntries).Select(m => new LobbyEntry(
            m.FromDm ? "dm" : m.IsNote ? "system" : "player", m.Text, m.IsNote ? null : m.Speaker, m.Channel, m.WhisperFrom, m.WhisperTo,
            m.Image, Hidden: m.DmOnly ? true : null)).ToList();
        var characters = new Dictionary<string, Characters.Character>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in Party)
            characters[sheet.Name] = sheet.Character;
        table.PublishDm(new LobbyDmView(entries,
            Party.Where(p => !p.IsCompanion).Select(p => p.Name).ToList(),
            characters,
            SheetRequests.Select(r => new LobbyDmRequest(r.Character, r.Title, r.Description)).ToList(),
            LevelUps.Select(l => new LobbyDmRequest(l.Character, l.Title, l.Details)).ToList(),
            table.Participants.Where(p => p.Seat is not null).Select(p => $"{p.Name} ({p.Seat})").ToList()));
    }

    /// <summary>A remote DM's command arrives on the room server's thread: it is done on this table's thread.</summary>
    private Task<LobbyDmResult> HandleDmAsync(LobbyDmCommand command, CancellationToken cancellationToken)
    {
        if (_ui is null || SynchronizationContext.Current == _ui)
            return RunDmAsync(command, cancellationToken);
        var done = new TaskCompletionSource<LobbyDmResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ui.Post(async _ =>
        {
            try
            {
                done.SetResult(await RunDmAsync(command, cancellationToken));
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }, null);
        return done.Task;
    }

    private async Task<LobbyDmResult> RunDmAsync(LobbyDmCommand c, CancellationToken cancellationToken)
    {
        if (Table is not { } table || table.RemoteDmId is null)
            return new("Ya no dirigís esta mesa.");
        var channel = c.Channel is null ? Channels[0] : Channels.FirstOrDefault(ch => !ch.IsWhispers && SameName(ch.Seat, c.Channel));
        if (channel is null)
            return new($"{c.Channel} no está en el grupo.");
        var result = await RunDmCommandAsync(c, channel, cancellationToken);
        Publish();
        return result;
    }

    private async Task<LobbyDmResult> RunDmCommandAsync(LobbyDmCommand c, TableChannelViewModel channel, CancellationToken cancellationToken)
    {
        switch (c.Action)
        {
            case "say":
            {
                var text = (c.Text ?? "").Replace("\r\n", "\n").Trim();
                if (text.Length == 0 && c.Image is null)
                    return new("El mensaje está vacío.");
                Post(new TableMessage
                {
                    Speaker = LobbyHost.DmSpeaker, Text = text.Length > 0 ? text : "🖼", FromDm = true, Channel = channel.Seat, Image = c.Image,
                });
                return new();
            }
            case "roll":
            {
                if (!DiceExpression.TryParse(c.Expression, out var dice))
                    return new("No entiendo esa tirada. Probá con algo como 1d20+3.");
                var label = c.Label?.Trim() is { Length: > 0 } l && !l.Contains('`') ? l : null;
                var roll = _roller.Roll(dice, c.Mode);
                PostDmRoll(roll, label, channel.Seat, c.Hidden);
                return new(Roll: LobbyDiceRoll.From(0, LobbyHost.DmSpeaker, roll, label, c.Hidden));
            }
            case "ask-roll":
            {
                var ask = RollAsk.All.FirstOrDefault(a => a.Kind == c.Kind && a.Name == c.Name);
                if (ask is null)
                    return new("No conozco esa tirada.");
                return new(RequestRollFor(channel.Seat, ask, c.Private));
            }
            case "approve-sheet" or "reject-sheet":
            {
                if (SheetRequests.FirstOrDefault(r => SameName(r.Character, c.Character) && r.Description == c.Details) is not { } request)
                    return new("Ese pedido ya no está.");
                if (c.Action == "approve-sheet")
                    ApproveSheetChange(request);
                else
                    RejectSheetChange(request);
                return new();
            }
            case "approve-level" or "reject-level":
            {
                if (LevelUps.FirstOrDefault(l => SameName(l.Character, c.Character)) is not { } request)
                    return new("Esa subida de nivel ya no está.");
                if (c.Action == "reject-level")
                {
                    RejectLevelUp(request);
                    return new();
                }
                ApproveLevelUp(request);
                if (LevelUps.Contains(request))
                {
                    var problem = LevelUpStatus ?? "No se pudo aprobar.";
                    CloseLevelUp();
                    return new(problem);
                }
                return new();
            }
            case "notebook-read":
                if (c.Section is not { } read || _notebookStore is null)
                    return new("Esta campaña no tiene cuaderno.");
                Notebook.Save();
                return new(Text: _notebookStore.Read(Campaign.Id, read));
            case "notebook-write":
                return WriteNotebookPiece(c);
            case "assist":
                return await AssistRemoteDmAsync(c, channel, cancellationToken);
            default:
                return new("La app de este jugador es de otra versión. Actualicen los dos a la misma.");
        }
    }

    private LobbyDmResult WriteNotebookPiece(LobbyDmCommand c)
    {
        if (c.Section is not { } section || _notebookStore is null)
            return new("Esta campaña no tiene cuaderno.");
        if (c.Offset == 0)
            _notebookDraft = (section, new StringBuilder());
        var piece = (c.Text ?? "").Replace("\r\n", "\n");
        if (_notebookDraft is not { } draft || draft.Section != section || draft.Text.Length != c.Offset
            || c.Total is < 0 or > NotebookStore.MaxSessionsLength || draft.Text.Length + piece.Length > c.Total)
        {
            _notebookDraft = null;
            return new("El cuaderno llegó mal. Probá de nuevo.");
        }
        draft.Text.Append(piece);
        if (draft.Text.Length < c.Total)
            return new();
        _notebookDraft = null;
        var text = draft.Text.ToString();
        // Claude reads the notebook when it helps, so it passes the guard, paragraph by paragraph.
        if (text.Split('\n').Where(t => t.Trim().Length > 0).Select(t => PlayerInputGuard.Check(t.Trim())).FirstOrDefault(v => !v.Allowed) is { } verdict)
            return new(verdict.Notice);
        try
        {
            _notebookStore.Write(Campaign.Id, section, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new($"No pude guardar el cuaderno: {ex.Message}");
        }
        Notebook.Refresh();
        return new(Text: "Guardado.");
    }

    /// <summary>The remote DM asks Claude, on this PC: rules, narration or the session's summary. Only the DM reads the answer.</summary>
    private async Task<LobbyDmResult> AssistRemoteDmAsync(LobbyDmCommand c, TableChannelViewModel channel, CancellationToken cancellationToken)
    {
        if (c.Topic is not ({ } topic and (AssistantTopic.Rules or AssistantTopic.Narrative or AssistantTopic.Summary)))
            return new("Desde tu app podés preguntarle a Claude por reglas, narración o el resumen de la sesión.");
        var question = (c.Text ?? "").Trim();
        if (question.Length == 0 && topic != AssistantTopic.Summary)
            return new("Escribí qué le preguntás a Claude.");
        if (_assistant is null)
            return new("Claude no está listo en la PC del anfitrión.");
        try
        {
            var request = DmAssistantRequest(topic, question, channel);
            AssistantPrompt.EnsureAllowed(request);
            var (text, rules) = RulesBlock.Extract(await _assistant(request, cancellationToken));
            return new(Text: text, Rules: rules);
        }
        catch (DmModelException ex)
        {
            return new(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            return new($"Claude no pudo contestar: {ex.Message}");
        }
    }

    private static bool SameName(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
