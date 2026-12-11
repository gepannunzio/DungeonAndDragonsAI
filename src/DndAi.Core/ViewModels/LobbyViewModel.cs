using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Lobby;

namespace DndAi.Core.ViewModels;

/// <summary>Someone at the host's table, as the host's panel lists them.</summary>
public sealed record LobbyParticipantRow(string Id, string Name, string? Seat, bool Connected)
{
    public string Detail => (Seat is null ? "" : $"juega a {Seat} · ") + (Connected ? "conectado" : "sin conexión");
}

/// <summary>Where the others join from: the same network (their browser) or anywhere (their own app, through the room server).</summary>
public enum LobbyMode
{
    Lan,
    Online,
}

/// <summary>
/// The host's side of a lobby: first the host picks how the others join and which character they play themselves, then it opens and closes the web server and shows who joined. Everything the lobby raises from the
/// server's threads is brought back to the thread that opened it (the UI thread in the app) before <see cref="Changed"/> fires.
/// </summary>
public sealed partial class LobbyViewModel : ObservableObject
{
    private readonly Func<string?, LobbyHost> _newHost;
    private readonly LobbyServerFactory _servers;
    private readonly int _port;
    private readonly Func<int, IReadOnlyList<string>> _urls;
    private SynchronizationContext? _context;
    private ILobbyServer? _server;
    private CancellationTokenSource? _refresh;
    private readonly LobbyRelayFactory? _relays;
    private ILobbyRelay? _relay;
    private CancellationTokenSource? _goingOnline;

    /// <param name="newHost">Makes the table, given the character the host plays (null when there is none to pick).</param>
    /// <param name="seats">The characters the host can play; the others can take the rest.</param>
    /// <param name="relays">Puts the table on the room server for players far away; none leaves only the local network.</param>
    public LobbyViewModel(Func<string?, LobbyHost> newHost, LobbyServerFactory? servers = null, int port = LobbyServer.DefaultPort,
        Func<int, IReadOnlyList<string>>? urls = null, LobbyRelayFactory? relays = null, IReadOnlyList<string>? seats = null)
    {
        _newHost = newHost;
        _seats = seats ?? [];
        _hostSeat = Seats.FirstOrDefault();
        _relays = relays;
        _servers = servers ?? ((host, p) => new LobbyServer(host, p));
        _port = port;
        _urls = urls ?? LobbyServer.LocalUrls;
    }

    /// <summary>The open table, or null while the lobby is closed.</summary>
    public LobbyHost? Host { get; private set; }

    /// <summary>Someone joined or left, or a participant queued a message. Raised on the thread that opened the lobby.</summary>
    public event Action? Changed;

    /// <summary>Someone at the table started or stopped writing (<see cref="LobbyHost.TypingForHost"/>), on the UI thread.</summary>
    public event Action? TypingChanged;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseCommand))]
    private bool _isOpen;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    private bool _isStarting;

    /// <summary>The host's panel with the address, the code and who is at the table.</summary>
    [ObservableProperty]
    private bool _isPanelOpen;

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    private string _code = "";

    /// <summary>Where the others open the lobby, with the code already in, such as "http://192.168.0.12:5180/?c=K7QM".</summary>
    [ObservableProperty]
    private string _link = "";

    /// <summary>Other addresses of this PC, for when the first one is not on the participants' network.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _otherLinks = [];

    /// <summary>Whether this app can put the table on the room server for players far away.</summary>
    public bool CanShareOnline => _relays is not null;

    /// <summary>How the others join, chosen before opening.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLan), nameof(IsOnlineMode), nameof(ShowLan), nameof(ShowOnline))]
    private LobbyMode _mode = LobbyMode.Lan;

    /// <summary>The "misma red" choice, for a radio button.</summary>
    public bool IsLan
    {
        get => Mode == LobbyMode.Lan;
        set
        {
            if (value)
                Mode = LobbyMode.Lan;
        }
    }

    /// <summary>The "a distancia" choice, for a radio button.</summary>
    public bool IsOnlineMode
    {
        get => Mode == LobbyMode.Online;
        set
        {
            if (value)
                Mode = LobbyMode.Online;
        }
    }

    /// <summary>The open table's address on the local network is shown.</summary>
    public bool ShowLan => IsOpen && Mode == LobbyMode.Lan;

    /// <summary>The open table's invite for players far away is shown.</summary>
    public bool ShowOnline => IsOpen && Mode == LobbyMode.Online;

    /// <summary>The characters the host can play at this table. A room gets them from each campaign the host opens in it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSeats), nameof(CanChangeHostSeat), nameof(HostSeatChoices))]
    private IReadOnlyList<string> _seats;

    /// <summary>The characters the host can switch to: their own, and the ones no other player took.</summary>
    public IReadOnlyList<string> HostSeatChoices
    {
        get
        {
            var taken = Host?.TakenSeats ?? [];
            return Seats.Where(s => s == HostSeat || !taken.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
        }
    }

    public bool HasSeats => Seats.Count > 0;

    /// <summary>The character the host plays; the others pick from the rest.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HostSeatChoices))]
    private string? _hostSeat;

    private bool _syncingSeats;

    /// <summary>
    /// The online room the host opens from the main window before picking a campaign. It stays open from campaign to
    /// campaign; only the host's own button closes it.
    /// </summary>
    public static LobbyViewModel Room(LobbyRelayFactory? relays, Func<LobbyHost> newRoom) =>
        new(_ => newRoom(), relays: relays) { IsRoom = true, Mode = LobbyMode.Online };

    /// <summary>Opened before the campaign, from the main window; see <see cref="Room"/>.</summary>
    public bool IsRoom { get; private init; }

    /// <summary>A table opened for a campaign lets the host pick how the others join; a room is always online.</summary>
    public bool ShowModeChoice => !IsRoom;

    public string OpenLabel => IsRoom ? "Abrir sala online" : "Abrir lobby";

    public string CloseLabel => IsRoom ? "Cerrar sala" : "Cerrar lobby";

    public string CloseHint => IsRoom ? "La sala sigue abierta al salir de la campaña; se cierra con este botón." : "El lobby se cierra al salir de la campaña.";

    /// <summary>In an open room the host can switch to another character nobody took.</summary>
    public bool CanChangeHostSeat => IsRoom && IsOpen && HasSeats;

    /// <summary>The "Vos jugás a" line of a table opened for a campaign, where the character is picked before opening.</summary>
    public bool ShowHostSeatLine => !IsRoom && HostSeat is not null;

    /// <summary>The campaign open in the room offers these characters; the host plays <paramref name="hostSeat"/>.</summary>
    public void UseSeats(IReadOnlyList<string> seats, string? hostSeat)
    {
        _syncingSeats = true;
        Seats = seats;
        HostSeat = hostSeat;
        _syncingSeats = false;
    }

    partial void OnHostSeatChanged(string? value)
    {
        OnPropertyChanged(nameof(ShowHostSeatLine));
        if (_syncingSeats || Host is not { IsRoom: true } host || value is null || value == host.HostSeat)
            return;
        // Someone else may have taken it a moment ago.
        if (!host.SetHostSeat(value))
            UseSeats(Seats, host.HostSeat);
    }

    /// <summary>The invite for players outside the host's network, such as "https://dndai-relay.ana.workers.dev/r/K7QM2X".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnline))]
    private string? _onlineLink;

    public bool IsOnline => OnlineLink is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoOnlineCommand))]
    private bool _isGoingOnline;

    /// <summary>What the invite for players far away is doing: connecting, or why it failed.</summary>
    [ObservableProperty]
    private string? _onlineStatus;

    public ObservableCollection<LobbyParticipantRow> Participants { get; } = [];

    public bool HasParticipants => Participants.Count > 0;

    /// <summary>The header button: "Lobby" when closed, "Lobby · 2" with two people at the table.</summary>
    public string ButtonText => IsRoom
        ? !IsOpen ? "Sala cerrada" : Participants.Count == 0 ? "Sala online" : $"Sala · {Participants.Count}"
        : !IsOpen ? "Abrir lobby" : Participants.Count == 0 ? "Lobby abierto" : $"Lobby · {Participants.Count}";

    partial void OnIsOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(ButtonText));
        OnPropertyChanged(nameof(CanChangeHostSeat));
        OnPropertyChanged(nameof(ShowLan));
        OnPropertyChanged(nameof(ShowOnline));
        GoOnlineCommand.NotifyCanExecuteChanged();
    }

    partial void OnOnlineLinkChanged(string? value) => GoOnlineCommand.NotifyCanExecuteChanged();

    private const string MissingRelay = "Falta el servidor de salas. Ponelo en Ajustes, en \"Jugar a distancia\" (se arma una sola vez, gratis).";

    private bool CanGoOnline() => _relays is not null && IsOpen && Mode == LobbyMode.Online && !IsOnline && !IsGoingOnline;

    /// <summary>
    /// Puts the open table on the room server set in Ajustes and gives the invite: friends anywhere open the app, tap
    /// "Unirse a una partida" and paste it. Opening an online table does it; afterwards it reconnects after a drop.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGoOnline))]
    private async Task GoOnlineAsync()
    {
        if (Host is { } host)
            await ConnectRelayAsync(host);
    }

    /// <summary>Whether the table got its invite; when not, <see cref="OnlineStatus"/> says why.</summary>
    private async Task<bool> ConnectRelayAsync(LobbyHost host)
    {
        if (_relays?.Invoke() is not { } relay)
        {
            OnlineStatus = MissingRelay;
            return false;
        }
        IsGoingOnline = true;
        OnlineStatus = "Conectando la mesa con el servidor de salas...";
        var cancel = new CancellationTokenSource();
        _goingOnline = cancel;
        try
        {
            var invite = await relay.OpenAsync(host, cancel.Token);
            if (cancel.IsCancellationRequested || !host.IsOpen)
            {
                await relay.DisposeAsync();
                return false;
            }
            _relay = relay;
            relay.Dropped += OnRelayDropped;
            OnlineLink = invite;
            OnlineStatus = "Pasales esta invitación. Cada uno abre la app, toca \"Unirse a una partida\" y la pega. Funciona mientras tengas el lobby abierto.";
            return true;
        }
        catch (Exception ex) when (ex is LobbyException or OperationCanceledException)
        {
            await relay.DisposeAsync();
            OnlineStatus = ex is LobbyException ? ex.Message : null;
            return false;
        }
        finally
        {
            if (_goingOnline == cancel)
                _goingOnline = null;
            IsGoingOnline = false;
        }
    }

    private async Task CloseRelayAsync()
    {
        var relay = _relay;
        _relay = null;
        OnlineLink = null;
        if (relay is not null)
        {
            relay.Dropped -= OnRelayDropped;
            await relay.DisposeAsync();
        }
    }

    private void OnRelayDropped()
    {
        void Drop()
        {
            if (_relay is null)
                return;
            _ = CloseRelayAsync();
            OnlineStatus = "Se cortó la conexión con el servidor de salas. Tocá \"Reconectar\"; la invitación nueva es distinta, pasásela de nuevo.";
        }
        if (_context is { } context && SynchronizationContext.Current != context)
            context.Post(_ => Drop(), null);
        else
            Drop();
    }

    /// <summary>The header button: shows or hides the panel. While closed, the panel asks how to open the table first.</summary>
    [RelayCommand]
    private void TogglePanel()
    {
        IsPanelOpen = !IsPanelOpen;
        if (IsPanelOpen && !IsOpen)
            Error = null;
    }

    [RelayCommand]
    private void ClosePanel() => IsPanelOpen = false;

    private bool CanOpen() => !IsOpen && !IsStarting;

    /// <summary>Opens the table the way the host chose: a local address for the same network, or an invite for players far away.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        IsStarting = true;
        Error = null;
        OnlineStatus = null;
        _context = SynchronizationContext.Current;
        var host = _newHost(HasSeats ? HostSeat ?? Seats[0] : null);
        if (Mode == LobbyMode.Online)
        {
            if (!await ConnectRelayAsync(host))
            {
                host.Close();
                Error = OnlineStatus is { } why ? $"No pude abrir la mesa a distancia. {why}" : null;
                OnlineStatus = null;
                IsPanelOpen = true;
                IsStarting = false;
                return;
            }
            Started(host);
            return;
        }
        var server = _servers(host, _port);
        try
        {
            await server.StartAsync();
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            await server.DisposeAsync();
            Error = $"No pude abrir el lobby: {ex.Message}";
            IsPanelOpen = true;
            IsStarting = false;
            return;
        }
        _server = server;
        var urls = _urls(server.Port);
        Link = $"{urls[0]}/?c={host.Code}";
        OtherLinks = urls.Skip(1).ToList();
        Started(host);
    }

    private void Started(LobbyHost host)
    {
        Host = host;
        host.Changed += OnHostChanged;
        host.TypingChanged += OnHostTyping;
        Code = host.Code;
        IsStarting = false;
        IsOpen = true;
        IsPanelOpen = true;
        Refresh(always: true);
        if (_context is not null)
        {
            _refresh = new CancellationTokenSource();
            _ = RefreshLoopAsync(_refresh.Token);
        }
    }

    private bool CanClose() => IsOpen;

    /// <summary>Closes the table: the participants' pages say so and the web server stops.</summary>
    [RelayCommand(CanExecute = nameof(CanClose))]
    public async Task CloseAsync()
    {
        if (Host is not { } host)
            return;
        host.Changed -= OnHostChanged;
        host.TypingChanged -= OnHostTyping;
        host.Close();
        _goingOnline?.Cancel();
        await CloseRelayAsync();
        OnlineStatus = null;
        _refresh?.Cancel();
        _refresh = null;
        Host = null;
        var server = _server;
        _server = null;
        IsOpen = false;
        IsPanelOpen = false;
        Link = "";
        OtherLinks = [];
        Participants.Clear();
        OnPropertyChanged(nameof(HasParticipants));
        OnPropertyChanged(nameof(ButtonText));
        Changed?.Invoke();
        if (server is not null)
        {
            try
            {
                await server.DisposeAsync();
            }
            catch (Exception)
            {
                // The table is already closed for everyone; a server that will not stop cleanly changes nothing for the host.
            }
        }
    }

    /// <summary>
    /// Set by the open campaign a person runs while it may give the DM's role to someone in the room (the room's menu on a
    /// participant offers it); null otherwise.
    /// </summary>
    public Func<string, Task>? DmRoleGiver
    {
        get => _dmRoleGiver;
        set
        {
            if (SetProperty(ref _dmRoleGiver, value))
                OnPropertyChanged(nameof(CanGiveDmRole));
        }
    }

    private Func<string, Task>? _dmRoleGiver;

    public bool CanGiveDmRole => DmRoleGiver is not null;

    /// <summary>Gives the DM's role to this participant: they run the open campaign from their app, and the host plays.</summary>
    [RelayCommand]
    private Task GiveDmRoleAsync(LobbyParticipantRow? row) =>
        row is not null && DmRoleGiver is { } give ? give(row.Id) : Task.CompletedTask;

    [RelayCommand]
    private void Kick(LobbyParticipantRow? row)
    {
        if (row is not null)
            Host?.Kick(row.Id);
    }

    private void OnHostTyping()
    {
        if (_context is { } context && SynchronizationContext.Current != context)
            context.Post(_ => TypingChanged?.Invoke(), null);
        else
            TypingChanged?.Invoke();
    }

    private void OnHostChanged()
    {
        if (_context is { } context && SynchronizationContext.Current != context)
            context.Post(_ => Refresh(always: true), null);
        else
            Refresh(always: true);
    }

    /// <param name="always">Tell <see cref="Changed"/> even when the list looks the same: a message may have been queued.</param>
    private void Refresh(bool always = false)
    {
        if (Host is not { } host)
            return;
        var rows = host.Participants.Select(p => new LobbyParticipantRow(p.Id, p.Name, p.Seat, p.Connected)).ToList();
        var changed = !rows.SequenceEqual(Participants);
        if (changed)
        {
            Participants.Clear();
            foreach (var row in rows)
                Participants.Add(row);
            OnPropertyChanged(nameof(HasParticipants));
            OnPropertyChanged(nameof(ButtonText));
            OnPropertyChanged(nameof(HostSeatChoices));
        }
        if (changed || always)
            Changed?.Invoke();
    }

    /// <summary>Nobody tells the host when a page goes quiet, so the "conectado" marks are checked every few seconds.</summary>
    private async Task RefreshLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(10), token);
                // An app that closed mid-word stops showing as writing.
                Host?.ExpireTyping();
                Refresh();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
