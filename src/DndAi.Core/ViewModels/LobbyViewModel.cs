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

    public LobbyViewModel(Func<LobbyHost> newHost, LobbyServerFactory? servers = null, int port = LobbyServer.DefaultPort,
        Func<int, IReadOnlyList<string>>? urls = null)
    {
        _newHost = newHost;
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

    public ObservableCollection<LobbyParticipantRow> Participants { get; } = [];

    public bool HasParticipants => Participants.Count > 0;

    /// <summary>The header button: "Lobby" when closed, "Lobby · 2" with two people at the table.</summary>
    public string ButtonText => !IsOpen ? "Abrir lobby" : Participants.Count == 0 ? "Lobby abierto" : $"Lobby · {Participants.Count}";

    partial void OnIsOpenChanged(bool value) => OnPropertyChanged(nameof(ButtonText));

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
