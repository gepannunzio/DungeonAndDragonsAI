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

/// <summary>
/// The host's side of a lobby: opens and closes the web server and shows who joined. Everything the lobby raises from the
/// server's threads is brought back to the thread that opened it (the UI thread in the app) before <see cref="Changed"/> fires.
/// </summary>
public sealed partial class LobbyViewModel : ObservableObject
{
    private readonly Func<LobbyHost> _newHost;
    private readonly LobbyServerFactory _servers;
    private readonly int _port;
    private readonly Func<int, IReadOnlyList<string>> _urls;
    private SynchronizationContext? _context;
    private ILobbyServer? _server;
    private CancellationTokenSource? _refresh;
    private readonly LobbyTunnelFactory? _tunnels;
    private ILobbyTunnel? _tunnel;
    private CancellationTokenSource? _goingOnline;

    /// <param name="tunnels">Opens the lobby to the internet; none leaves only the local network.</param>
    public LobbyViewModel(Func<LobbyHost> newHost, LobbyServerFactory? servers = null, int port = LobbyServer.DefaultPort,
        Func<int, IReadOnlyList<string>>? urls = null, LobbyTunnelFactory? tunnels = null)
    {
        _newHost = newHost;
        _tunnels = tunnels;
        _servers = servers ?? ((host, p) => new LobbyServer(host, p));
        _port = port;
        _urls = urls ?? LobbyServer.LocalUrls;
    }

    /// <summary>The open table, or null while the lobby is closed.</summary>
    public LobbyHost? Host { get; private set; }

    /// <summary>Someone joined or left, or a participant queued a message. Raised on the thread that opened the lobby.</summary>
    public event Action? Changed;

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

    /// <summary>Whether this app can give the lobby a public address.</summary>
    public bool CanShareOnline => _tunnels is not null;

    /// <summary>The address for players outside the host's network, with the code in, such as "https://….trycloudflare.com/?c=K7QM2X".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOnline))]
    private string? _onlineLink;

    public bool IsOnline => OnlineLink is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GoOnlineCommand))]
    private bool _isGoingOnline;

    /// <summary>What the link to play from afar is doing: downloading, opening, or why it failed.</summary>
    [ObservableProperty]
    private string? _onlineStatus;

    public ObservableCollection<LobbyParticipantRow> Participants { get; } = [];

    public bool HasParticipants => Participants.Count > 0;

    /// <summary>The header button: "Lobby" when closed, "Lobby · 2" with two people at the table.</summary>
    public string ButtonText => !IsOpen ? "Abrir lobby" : Participants.Count == 0 ? "Lobby abierto" : $"Lobby · {Participants.Count}";

    partial void OnIsOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(ButtonText));
        GoOnlineCommand.NotifyCanExecuteChanged();
    }

    partial void OnOnlineLinkChanged(string? value) => GoOnlineCommand.NotifyCanExecuteChanged();

    private bool CanGoOnline() => _tunnels is not null && IsOpen && !IsOnline && !IsGoingOnline;

    /// <summary>
    /// Gives the open lobby a public link, so friends anywhere can join from their browser. The first time it downloads
    /// cloudflared. The local address keeps working too.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGoOnline))]
    private async Task GoOnlineAsync()
    {
        if (_tunnels is null || _server is not { } server || Host is not { } host)
            return;
        IsGoingOnline = true;
        OnlineStatus = "Preparando el link a distancia...";
        var tunnel = _tunnels();
        var cancel = new CancellationTokenSource();
        _goingOnline = cancel;
        try
        {
            var progress = new Progress<string>(text => { if (IsGoingOnline) OnlineStatus = text; });
            var url = await tunnel.OpenAsync(server.Port, progress, cancel.Token);
            if (cancel.IsCancellationRequested || Host != host)
            {
                await tunnel.DisposeAsync();
                return;
            }
            _tunnel = tunnel;
            tunnel.Dropped += OnTunnelDropped;
            OnlineLink = $"{url}/?c={host.Code}";
            OnlineStatus = "Pasales este link a tus amigos. Funciona mientras tengas el lobby abierto.";
        }
        catch (Exception ex) when (ex is LobbyException or OperationCanceledException)
        {
            await tunnel.DisposeAsync();
            OnlineStatus = ex is LobbyException ? ex.Message : null;
        }
        finally
        {
            if (_goingOnline == cancel)
                _goingOnline = null;
            IsGoingOnline = false;
        }
    }

    /// <summary>Closes the public link; whoever joined through it loses the connection, the local network keeps playing.</summary>
    [RelayCommand]
    private async Task StopOnlineAsync()
    {
        _goingOnline?.Cancel();
        await CloseTunnelAsync();
        OnlineStatus = null;
    }

    private async Task CloseTunnelAsync()
    {
        var tunnel = _tunnel;
        _tunnel = null;
        OnlineLink = null;
        if (tunnel is not null)
        {
            tunnel.Dropped -= OnTunnelDropped;
            await tunnel.DisposeAsync();
        }
    }

    private void OnTunnelDropped()
    {
        void Drop()
        {
            if (_tunnel is null)
                return;
            _ = CloseTunnelAsync();
            OnlineStatus = "El link a distancia se cortó. Tocá \"Crear link\" para abrir uno nuevo y volvé a pasarlo.";
        }
        if (_context is { } context && SynchronizationContext.Current != context)
            context.Post(_ => Drop(), null);
        else
            Drop();
    }

    [RelayCommand]
    private async Task TogglePanelAsync()
    {
        if (IsOpen)
            IsPanelOpen = !IsPanelOpen;
        else if (!IsStarting)
            await OpenAsync();
    }

    [RelayCommand]
    private void ClosePanel() => IsPanelOpen = false;

    private bool CanOpen() => !IsOpen && !IsStarting;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenAsync()
    {
        IsStarting = true;
        Error = null;
        _context = SynchronizationContext.Current;
        var host = _newHost();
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
        Host = host;
        _server = server;
        host.Changed += OnHostChanged;
        var urls = _urls(server.Port);
        Code = host.Code;
        Link = $"{urls[0]}/?c={host.Code}";
        OtherLinks = urls.Skip(1).ToList();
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
        host.Close();
        _goingOnline?.Cancel();
        await CloseTunnelAsync();
        OnlineStatus = null;
        _refresh?.Cancel();
        _refresh = null;
        Host = null;
        var server = _server;
        _server = null;
        IsOpen = false;
        IsPanelOpen = false;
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

    [RelayCommand]
    private void Kick(LobbyParticipantRow? row)
    {
        if (row is not null)
            Host?.Kick(row.Id);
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
                Refresh();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
