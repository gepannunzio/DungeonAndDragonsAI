using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Campaigns;
using DndAi.Core.Characters;
using DndAi.Core.Dice;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Notebook;

namespace DndAi.Core.ViewModels;

/// <summary>Makes the host's own player app for their table (narrator, notes, music as the app has them).</summary>
public delegate RemoteTableViewModel HostPlayerFactory(IRemoteLobby lobby, string token, RemoteState first,
    Func<CancellationToken, Task<IRemoteLobby>> reconnect);

/// <summary>Makes the remote DM's table over the copy of the campaign the host sent (with the app's narrator, notes, zoom...).</summary>
public delegate DmTableViewModel DmMirrorFactory(Campaign campaign, RemoteDmLink link);

/// <summary>
/// Someone else runs the game from their own app while the campaign, the room and Claude stay on this PC. The host gives the
/// DM's role to a player in the room and plays as one more from their own player app over the table. The remote DM runs this
/// same table on a copy of the campaign (<see cref="RemoteDmLink"/>): every line, roll, board, approval and question they make
/// comes here as a <see cref="LobbyDmCommand"/>, is checked, and is kept and published by this PC as the host's own would be;
/// the players' requests (sheet changes, moves, level ups) wait in a queue for the remote DM's app, which approves them.
/// </summary>
public sealed partial class DmTableViewModel
{
    private readonly SynchronizationContext? _ui;
    private readonly HostPlayerFactory? _hostPlayerFactory;
    private bool _stoppingHostPlayer;

    /// <summary>The notebook section the remote DM is sending in pieces.</summary>
    private (NotebookSection Section, StringBuilder Text)? _notebookDraft;

    /// <summary>The host's side: the players' requests waiting for the remote DM's app, numbered.</summary>
    private readonly List<RemoteDmEvent> _dmEvents = [];

    private long _dmSeq;
    private long _dmVersion;

    /// <summary>The campaign's JSON being sent to the remote DM in pieces.</summary>
    private string? _campaignCopy;

    /// <summary>The players in the room the host can give the DM's role to.</summary>
    public ObservableCollection<string> DmCandidates { get; } = [];

    [ObservableProperty]
    private string? _selectedDmCandidate;

    /// <summary>Who runs the game from their own app, or null when the host does.</summary>
    public string? RemoteDm => Table?.RemoteDm;

    public bool HasRemoteDm => RemoteDm is not null;

    public bool CanGiveDmRole => HasPlayers && !HasRemoteDm && DmCandidates.Count > 0 && _remote is null;

    public string RemoteDmText => RemoteDm is { } dm
        ? $"Dirige {dm} desde su PC, con todo lo de esta mesa. Vos jugás como uno más; la campaña, la sala y Claude siguen en esta PC."
        : "";

    /// <summary>The host's own player app over the table, while someone else runs the game.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHostPlayer))]
    private RemoteTableViewModel? _hostPlayer;

    public bool HasHostPlayer => HostPlayer is not null;

    /// <summary>Gives the DM's role to the chosen player (from the room's list): they run the game from their app and the host plays from theirs.</summary>
    /// <param name="hostSeat">The character the host made for themselves for this campaign: their player app sits with it at once.</param>
    public async Task<string?> GiveDmRoleToAsync(string participantId, string? hostSeat = null)
    {
        if (Table is not { } table || _remote is not null)
            return "Abrí la sala online para darle el rol a otro jugador.";
        Notebook.Save();
        table.DmHandler = HandleDmAsync;
        if (table.SetRemoteDm(participantId) is { } refused)
        {
            table.DmHandler = null;
            return refused;
        }
        // What the players asked the host goes to the new DM, who approves it now.
        foreach (var request in SheetRequests)
            QueueForDm(new TableMessage { Speaker = request.By, Text = "", Kind = TableMessageKind.Sheet, Sheet = request.Change, DmOnly = true });
        foreach (var request in LevelUps.Where(l => l.By != LobbyHost.DmSpeaker))
            QueueForDm(new TableMessage { Speaker = request.By, Text = "", Kind = TableMessageKind.LevelUpRequest, Channel = request.Character, LevelUpChoice = request.Choice, DmOnly = true });
        SheetRequests.Clear();
        LevelUps.Clear();
        OnPropertyChanged(nameof(HasSheetRequests));
        OnPropertyChanged(nameof(HasLevelUps));
        Status = null;
        IsAssistantOpen = false;
        IsBoardOpen = false;
        IsNotebookOpen = false;
        IsSheetOpen = false;
        CloseLevelUp();
        _campaignCopy = null;
        Publish();
        await StartHostPlayerAsync(hostSeat);
        FollowRemoteDm();
        return null;
    }

    private async Task GiveFromRoomAsync(string participantId) => Status = await GiveDmRoleToAsync(participantId);

    /// <summary>Gives the DM's role to the player picked in the header's list.</summary>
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
        Status = await GiveDmRoleToAsync(chosen.Id);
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
        if (table is not null && table.RemoteDm is null && (_dmEvents.Count > 0 || table.DmHandler is not null) && HostPlayer is null)
            StopForwarding(table);
        if (table?.RemoteDm is null && HostPlayer is not null && !_stoppingHostPlayer)
        {
            // The remote DM left, gave the role back or was taken off the table (or the room closed): the host runs it again.
            if (table is not null)
                StopForwarding(table);
            Status = "Quien dirigía dejó de dirigir: volvés a dirigir vos.";
            _ = StopHostPlayerAsync();
        }
        // The room's menu offers the role while this campaign may give it.
        if (Lobby is not null)
            Lobby.DmRoleGiver = Table is not null && table?.RemoteDm is null && _remote is null ? GiveFromRoomAsync : null;
        OnPropertyChanged(nameof(RemoteDm));
        OnPropertyChanged(nameof(HasRemoteDm));
        OnPropertyChanged(nameof(CanGiveDmRole));
        OnPropertyChanged(nameof(RemoteDmText));
    }

    /// <summary>The host runs the game again: what still waited for the remote DM comes back to this table.</summary>
    private void StopForwarding(LobbyHost table)
    {
        table.DmHandler = null;
        var waiting = _dmEvents.ToList();
        _dmEvents.Clear();
        foreach (var e in waiting)
            HandleEvent(e.Message);
    }

    private async Task StartHostPlayerAsync(string? seat = null)
    {
        if (HostPlayer is not null || Table is not { } table || table.JoinAsHostPlayer() is not { } token)
            return;
        if (seat is not null)
            table.ChooseSeat(token, seat);
        var lobby = RelayRemoteLobby.Local(table);
        try
        {
            var first = await lobby.StateAsync(token, null);
            var factory = _hostPlayerFactory ?? ((l, t, s, r) => new RemoteTableViewModel(l, t, s, r));
            var player = factory(lobby, token, first, _ => Task.FromResult(RelayRemoteLobby.Local(table)));
            player.SpellCards.Translator ??= SpellCards.Translator;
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
            StopForwarding(table);
        }
        FollowRemoteDm();
    }

    /// <summary>Tells the remote DM's app there is something new; it asks for it with "sync".</summary>
    private void PublishDm(LobbyHost table)
    {
        if (table.RemoteDmId is null)
            return;
        table.PublishDm(new LobbyDmView(++_dmVersion));
    }

    /// <summary>A player's request, kept for the remote DM's app.</summary>
    private void QueueForDm(TableMessage message)
    {
        _dmEvents.Add(new RemoteDmEvent(++_dmSeq, message));
        // Old ones the remote DM never took are dropped, like the host's own list.
        if (_dmEvents.Count > 100)
            _dmEvents.RemoveAt(0);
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

    /// <summary>Does the remote DM's command on this PC, which keeps the campaign.</summary>
    public async Task<LobbyDmResult> RunDmAsync(LobbyDmCommand c, CancellationToken cancellationToken = default)
    {
        if (Table is not { } table || table.RemoteDmId is null)
            return new("Ya no dirigís esta mesa.");
        if (c.Channel is not null && SheetOf(c.Channel) is null)
            return new($"{c.Channel} no está en el grupo.");
        try
        {
            return await RunDmCommandAsync(c, cancellationToken);
        }
        catch (JsonException)
        {
            return new("Lo que mandaste llegó mal. Actualicen los dos a la misma versión.");
        }
    }

    private async Task<LobbyDmResult> RunDmCommandAsync(LobbyDmCommand c, CancellationToken cancellationToken)
    {
        switch (c.Action)
        {
            case "campaign":
                return CampaignPiece(c.Offset);
            case "sync":
                return Sync(c);
            case "post":
                return PostFromRemote(c.Text);
            case "fly":
            {
                if (JsonSerializer.Deserialize<DiceRoll>(c.Text ?? "null", LobbyRpc.Json) is not { } roll || !IsFair(roll))
                    return new("Esa tirada llegó mal.");
                Table?.RecordHostRoll(roll, c.Label, hideDetail: c.Hidden, toSeat: c.Channel);
                return new();
            }
            case "board":
            {
                var state = c.Text is { } block ? Combat.BoardBlock.Parse(block, null)?.State : null;
                if (c.Text is not null && state is null)
                    return new("El tablero llegó mal.");
                // Its picture must be one of this table's: the remote DM brings it up first.
                if (state?.Background is { } picture && _images.PathOf(picture) is null)
                    state = state with { Background = null };
                BoardEditor.Load(state, !c.Hidden);
                Campaign.Board = Combat.BoardBlock.Write(state);
                Campaign.BoardShown = !c.Hidden;
                Publish();
                _ = SaveAsync();
                return new();
            }
            case "region":
                return TakeRemoteRegion(c.Text);
            case "library":
            {
                if (JsonSerializer.Deserialize<RemoteDmLibrary>(c.Text ?? "null", LobbyRpc.Json) is not { } library
                    || library.Creatures.Count > 500 || library.Maps.Count > DmBoardViewModel.MaxMaps)
                    return new("Tus criaturas y mapas llegaron mal.");
                Campaign.Creatures.Clear();
                Campaign.Creatures.AddRange(library.Creatures);
                Campaign.Maps.Clear();
                Campaign.Maps.AddRange(library.Maps);
                BoardEditor.ReloadLibrary();
                _ = SaveAsync();
                return new();
            }
            case "ask-roll":
            {
                var ask = RollAsk.All.FirstOrDefault(a => a.Kind == c.Kind && a.Name == c.Name);
                if (ask is null)
                    return new("No conozco esa tirada.");
                return new(RequestRollFor(c.Channel is null ? null : SheetOf(c.Channel)!.Name, ask, c.Private));
            }
            case "portrait":
            {
                if (SheetOf(c.Character) is not { } sheet || c.Image is not { } key || !ImageFiles.FileName().IsMatch(key))
                    return new("Ese personaje no está en el grupo.");
                try
                {
                    sheet.Portrait = _images.SetOwnPortrait(sheet.Character.Name, await System.IO.File.ReadAllBytesAsync(System.IO.Path.Combine(_images.Folder, key), cancellationToken));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImageImportException)
                {
                    return new("No pude guardar el retrato en la PC del anfitrión.");
                }
                BoardEditor.Board.RefreshPictures();
                Publish();
                return new();
            }
            case "creature-portrait":
            {
                if (c.Name is not { Length: > 0 and <= 80 } creature || (c.Image is { } upload && !ImageFiles.FileName().IsMatch(upload)))
                    return new("No conozco esa criatura.");
                byte[]? bytes = null;
                if (c.Image is { } key)
                {
                    try
                    {
                        bytes = await System.IO.File.ReadAllBytesAsync(System.IO.Path.Combine(_images.Folder, key), cancellationToken);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        return new("No pude guardar el retrato en la PC del anfitrión.");
                    }
                }
                return KeepCreaturePortrait(creature, bytes) is { } why ? new(why) : new();
            }
            case "notebook-read":
                if (c.Section is not { } read || _notebookStore is null)
                    return new("Esta campaña no tiene cuaderno.");
                Notebook.Save();
                return new(Text: _notebookStore.Read(Campaign.Id, read));
            case "notebook-write":
                return WriteNotebookPiece(c);
            case "assist-raw":
                return await AssistRemoteDmAsync(c, cancellationToken);
            case "draw":
                return await DrawForRemoteDmAsync(c);
            case "release":
                if (Table is { } table)
                    table.SetRemoteDm(null);
                return new();
            default:
                return new("La app de este jugador es de otra versión. Actualicen los dos a la misma.");
        }
    }

    private LobbyDmResult CampaignPiece(int offset)
    {
        if (offset == 0 || _campaignCopy is null)
            _campaignCopy = JsonSerializer.Serialize(Campaign, CampaignCopy.Options);
        var copy = _campaignCopy;
        offset = Math.Clamp(offset, 0, copy.Length);
        var piece = copy.Substring(offset, Math.Min(CampaignCopy.Piece, copy.Length - offset));
        if (offset + piece.Length >= copy.Length)
            _campaignCopy = null;
        return new(Text: piece, Total: copy.Length);
    }

    /// <summary>The most text one sync carries; more lines wait for the next call.</summary>
    public const int SyncChars = 60_000;

    private LobbyDmResult Sync(LobbyDmCommand c)
    {
        _dmEvents.RemoveAll(e => e.Seq <= c.Ack);
        var from = Math.Clamp(c.Offset, 0, Campaign.Table.Count);
        var messages = new List<TableMessage>();
        var size = 0;
        for (var i = from; i < Campaign.Table.Count; i++)
        {
            size += (Campaign.Table[i].Text?.Length ?? 0) + 200 + (Campaign.Table[i].NewSheet is null ? 0 : 6000);
            if (messages.Count > 0 && size > SyncChars)
                break;
            messages.Add(Campaign.Table[i]);
        }
        var portraits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // The characters' own portraits, and the ones the DM brought for the creatures on the board.
        var creatures = BoardEditor.State?.Tokens.Where(t => t.Side != Combat.TokenSide.Party)
            .Select(t => ImageStudio.CreaturePortraitName(ImageStudio.CreatureOf(t))) ?? [];
        foreach (var name in Campaign.Party.Select(p => p.Name).Concat(creatures).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (ImageFiles.FindOwnPortrait(_images.Folder, name) is not { } path)
                continue;
            try
            {
                portraits[name] = $"{System.IO.Path.GetFileName(path)}|{System.IO.File.GetLastWriteTimeUtc(path).Ticks}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        var sync = new RemoteDmSync(from, messages, Campaign.Table.Count, _dmEvents.ToList(),
            Campaign.Party.Skip(Math.Max(0, c.Members)).ToList(), portraits, Players, from + messages.Count < Campaign.Table.Count);
        return new(Text: JsonSerializer.Serialize(sync, LobbyRpc.Json));
    }

    private static bool IsFair(DiceRoll roll) =>
        roll.Expression is { Count: >= 1 and <= 100, Sides: >= 2 and <= 1000 } e
        && Math.Abs(e.Modifier) <= 1000
        && roll.Rolls.Count is >= 1 and <= 200 && roll.Rolls.All(r => r >= 1 && r <= e.Sides)
        && roll.Kept.Count <= roll.Rolls.Count && roll.Kept.All(roll.Rolls.Contains);

    /// <summary>
    /// A line the remote DM's table made: checked as the host's own buttons would make it (who speaks, the channel, the
    /// pictures are this table's, every text passes the guard Claude's later reads need), then kept and published here.
    /// </summary>
    private LobbyDmResult PostFromRemote(string? json)
    {
        if (JsonSerializer.Deserialize<TableMessage>(json ?? "null", LobbyRpc.Json) is not { } m)
            return new("La línea llegó mal.");
        if (CheckRemoteLine(ref m) is { } refused)
            return new(refused);
        Replay(m);
        Post(m);
        if (m.Kind is TableMessageKind.Sheet or TableMessageKind.LevelUp && (m.Sheet?.Name ?? m.NewSheet?.Name) is { } name && SheetOf(name) is { } sheet)
        {
            if (SelectedMember == sheet)
                SheetEditor.Load(sheet.Character);
        }
        return new(Index: Campaign.Table.Count - 1);
    }

    private string? CheckRemoteLine(ref TableMessage m)
    {
        if (m.WhisperFrom is not null || m.WhisperTo is not null)
            return "El DM no susurra: escribile por su canal privado.";
        if (m.Kind is not (TableMessageKind.Say or TableMessageKind.Roll or TableMessageKind.Note or TableMessageKind.Sheet or TableMessageKind.LevelUp))
            return "Esa línea no la puede mandar el DM.";
        if (m.Channel is { } channel)
        {
            if (SheetOf(channel) is not { IsCompanion: false } member)
                return $"{channel} no está en el grupo.";
            m = m with { Channel = member.Name };
        }
        if (m.Kind == TableMessageKind.Say && RemoteLineRefusal(m.Text) is { } typed)
            return typed;
        var dmSpeaks = m.Kind is TableMessageKind.Say or TableMessageKind.Roll or TableMessageKind.LevelUp;
        if (dmSpeaks && (m.Speaker != LobbyHost.DmSpeaker || (m.Kind == TableMessageKind.Say && !m.FromDm)))
            return "Esa línea no es del DM.";
        if (m.Kind == TableMessageKind.Note && m.Speaker.Length > 0)
            return "Esa línea no es del DM.";
        // An approved change says who asked for it: the DM or a player ("Lira (Ana)").
        if (m.Speaker.Length > 80)
            return "Esa línea no es del DM.";
        var texts = new List<string> { m.Text, m.DmDetail ?? "", m.Speaker };
        if (m.Handout is { } handout)
        {
            if (handout.Title.Length > Handout.MaxTitle || handout.Text.Length > Handout.MaxText || (handout.To is not null && SheetOf(handout.To) is null))
                return "Lo que repartís es demasiado largo o es para alguien que no está.";
            if (handout.Image is { } handoutImage && !IsTablePicture(handoutImage))
                return "Esa imagen no está en la mesa.";
            texts.Add(handout.Title);
            texts.Add(handout.Text);
        }
        if (m.Image is { } image && !IsTablePicture(image))
            return "Esa imagen no está en la mesa.";
        if (m.Text.Length > Handout.MaxText + 400 || (m.DmDetail?.Length ?? 0) > LobbyHost.MaxMessageLength)
            return $"El texto es demasiado largo.";
        if (m.Kind == TableMessageKind.Sheet)
        {
            if (m.Sheet is not { } change || SheetOf(change.Name) is null)
                return "Ese personaje no está en el grupo.";
            var sheetTexts = change.Texts().ToList();
            if (sheetTexts.Sum(t => t.Length) > LobbyHost.MaxSheetText)
                return "La hoja trae demasiado texto.";
            texts.AddRange(sheetTexts);
        }
        else if (m.Sheet is not null)
            return "Esa línea llegó mal.";
        if (m.Kind == TableMessageKind.LevelUp)
        {
            if (CheckLevelUp(m) is not { } next)
                return "La subida de nivel no coincide con la hoja.";
            m = m with { NewSheet = next };
        }
        else if (m.NewSheet is not null)
            return "Esa línea llegó mal.";
        foreach (var line in texts.SelectMany(t => t.Replace("\r\n", "\n").Split('\n')))
        {
            if (line.Contains("```", StringComparison.Ordinal))
                return "El texto tiene caracteres que no van.";
            if (line.Trim().Length > 0 && PlayerInputGuard.Check(line.Trim()) is { Allowed: false } verdict)
                return verdict.Notice;
        }
        return null;
    }

    /// <summary>Why a line the remote DM typed cannot go to the table (a roll they did not make, something not of the game), or null.</summary>
    internal static string? RemoteLineRefusal(string text)
    {
        if (text.StartsWith("🎲", StringComparison.Ordinal))
            return "Las tiradas se hacen con los dados de la mesa, no escribiéndolas.";
        if (text.Length > LobbyHost.MaxMessageLength)
            return $"El mensaje es demasiado largo (máximo {LobbyHost.MaxMessageLength} caracteres).";
        if (text.Contains("```", StringComparison.Ordinal))
            return "El texto tiene caracteres que no van.";
        return GuardLines(text);
    }

    private bool IsTablePicture(string key) =>
        ImageFiles.FileName().IsMatch(key) && System.IO.File.Exists(System.IO.Path.Combine(_images.Folder, key));

    /// <summary>The sheet a level up leaves, worked out here from the sheet as it is and what was chosen (and the hit point roll, if any).</summary>
    private Character? CheckLevelUp(TableMessage m)
    {
        if (m is not { NewSheet: { } sent, LevelUpChoice: { } choice } || SheetOf(sent.Name) is not { } sheet
            || LevelUp.Plan(sheet.Character, Campaign.Settings.Edition) is not { } plan || LevelUp.Check(plan, choice) is not null)
            return null;
        var wanted = JsonSerializer.Serialize(sent, LobbyRpc.Json);
        IEnumerable<int?> rolls = choice.HitPoints == HitPointMethod.Roll ? Enumerable.Range(1, plan.HitDie).Select(r => (int?)r) : [null];
        foreach (var rolled in rolls)
        {
            var next = LevelUp.Apply(plan, choice, rolled).Next;
            // Through the same JSON as the line came, so both sides read alike.
            var again = JsonSerializer.Deserialize<Character>(JsonSerializer.Serialize(next, LobbyRpc.Json), LobbyRpc.Json);
            if (JsonSerializer.Serialize(again, LobbyRpc.Json) == wanted)
                return next;
        }
        return null;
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
        if (GuardLines(text) is { } notice)
            return new(notice);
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

    private static string? GuardLines(string text) =>
        text.Replace("\r\n", "\n").Split('\n').Where(t => t.Trim().Length > 0).Select(t => PlayerInputGuard.Check(t.Trim()))
            .FirstOrDefault(v => !v.Allowed)?.Notice;

    /// <summary>
    /// The remote DM asks Claude, on this PC, what the host's table would ask (rules, narration, the summary, a picture's prompt,
    /// an encounter, a creature's Spanish). Every text that goes to Claude passes the guard first; only the DM reads the answer.
    /// </summary>
    private async Task<LobbyDmResult> AssistRemoteDmAsync(LobbyDmCommand c, CancellationToken cancellationToken)
    {
        if (JsonSerializer.Deserialize<AssistantRequest>(c.Text ?? "null", LobbyRpc.Json) is not { } request)
            return new("La pregunta llegó mal.");
        if (request.Topic is AssistantTopic.Roleplay || request.Character is not null || !request.ForDm)
            return new("Eso se lo pregunta un jugador desde su hoja.");
        // The campaign's edition and notebook are the host's own.
        request = request with
        {
            Edition = Campaign.Settings.Edition,
            Notebook = request.Notebook.Length == 0 ? "" : _notebookStore?.Describe(Campaign.Id) ?? "",
        };
        foreach (var text in new[] { request.Question, request.Scene, request.Reference, request.Notebook })
        {
            if (text.Contains("```", StringComparison.Ordinal))
                return new("El texto tiene caracteres que no van.");
            if (GuardLines(text) is { } notice)
                return new(notice);
        }
        if (_assistant is null)
            return new("Claude no está listo en la PC del anfitrión.");
        try
        {
            AssistantPrompt.EnsureAllowed(request);
            return new(Text: await _assistant(request, cancellationToken));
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

    /// <summary>The remote DM's picture is drawn with the image engine on this PC; their app brings it when it is done.</summary>
    private async Task<LobbyDmResult> DrawForRemoteDmAsync(LobbyDmCommand c)
    {
        if (!_images.IsAvailable)
            return new("La PC del anfitrión no tiene las imágenes activadas (Configuración → Imágenes). Mientras, este es el pedido para el motor de imágenes.");
        var prompt = (c.Text ?? "").Trim();
        if (prompt.Length == 0)
            return new("Falta qué dibujar.");
        if (GuardLines(prompt) is { } notice)
            return new(notice);
        var title = (c.Label ?? "").Trim();
        var kind = c.Name switch { "map" => ImageKind.Map, "region" => ImageKind.Region, _ => ImageKind.Scene };
        var image = _images.Create(new ImageRequest(kind, prompt, title.Length > 60 ? title[..60] : title), live: false);
        if (!image.HasImage && image.GenerateCommand.CanExecute(null))
            await image.GenerateCommand.ExecuteAsync(null);
        return image.ImagePath is { } path ? new(Text: System.IO.Path.GetFileName(path)) : new(image.Status ?? "No se pudo dibujar la imagen.");
    }

    private static bool SameName(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
